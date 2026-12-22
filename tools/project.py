"""Unity project checks that need neither a license nor an Asset Database."""
import argparse
import collections
import hashlib
import json
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / 'Assets'
GRAPH = {
    'Contracts': [],
    'World': ['Contracts', 'Unity.Burst', 'Unity.Collections', 'Unity.Mathematics'],
    'Life': ['Contracts', 'Unity.Entities', 'Unity.Mathematics', 'Unity.Burst', 'Unity.Collections'],
    'Simulation': ['Contracts', 'World', 'Life', 'Unity.Entities', 'Unity.Physics', 'Unity.Transforms',
                   'Unity.Collections', 'Unity.Mathematics', 'Unity.Burst'],
    'Persistence': ['Contracts', 'World', 'Life', 'Simulation'],
    'Session': ['Contracts', 'World', 'Life', 'Simulation', 'Persistence', 'Unity.Entities'],
    'Art': ['Contracts'],
    'Rendering': ['Contracts', 'Art', 'Unity.RenderPipelines.Core.Runtime', 'Unity.RenderPipelines.Universal.Runtime'],
    'Motion': ['Contracts', 'Art', 'Unity.Animation.Rigging'],
    'Audio': ['Contracts'],
    'Player': ['Contracts', 'Session', 'Art', 'Rendering', 'Motion', 'Audio', 'Unity.InputSystem'],
    'Editor': ['Contracts', 'Session', 'Unity.RenderPipelines.Core.Runtime',
               'Unity.RenderPipelines.Universal.Runtime', 'Unity.RenderPipelines.Universal.Editor'],
    'Tests': ['Contracts', 'World', 'Life', 'Simulation', 'Persistence', 'Session', 'Unity.Entities'],
    'PlayTests': ['Contracts', 'Player', 'Session', 'Simulation', 'Art', 'Rendering'],
}
CLIENT = {'Rendering', 'Motion', 'Audio', 'Player', 'Art', 'PlayTests'}
PLAIN = {'Contracts', 'Art'}
IMPORTERS = {
    '.cs': 'MonoImporter', '.asmdef': 'AssemblyDefinitionImporter', '.jslib': 'PluginImporter',
    '.shader': 'ShaderImporter', '.hlsl': 'ShaderIncludeImporter',
    '.md': 'TextScriptImporter', '.bytes': 'TextScriptImporter', '.tss': 'ScriptedImporter',
    '.asset': 'NativeFormatImporter', '.mat': 'NativeFormatImporter',
    '.prefab': 'PrefabImporter', '.unity': 'DefaultImporter',
}
# Unity's built-in ThemeStyleSheetImporter has a separate identity from the theme asset.
THEME_SCRIPT = '  script: {fileID: 12388, guid: 0000000000000000e000000000000000, type: 0}'


def check(ok, detail):
    if not ok:
        raise ValueError(detail)


def definition(name, refs):
    full = 'Labyrinth.' + name
    result = dict(name=full, rootNamespace=full,
                  references=[x if x.startswith('Unity.') else 'Labyrinth.' + x for x in refs],
                  autoReferenced=False, noEngineReferences=name in PLAIN)
    if name in ('Editor', 'Tests'):
        result['includePlatforms'] = ['Editor']
    if name == 'Simulation':
        result['allowUnsafeCode'] = True  # Pin the immediate Unity Physics inputs during the Burst call.
    if name in CLIENT:
        result['defineConstraints'] = ['!UNITY_SERVER']
    if name.endswith('Tests'):
        result['optionalUnityReferences'] = ['TestAssemblies']
    return result


def scaffolding():
    for name, refs in GRAPH.items():
        directory = ASSETS / 'Labyrinth' / name
        directory.mkdir(parents=True, exist_ok=True)
        path = directory / f'Labyrinth.{name}.asmdef'
        if not path.exists():
            path.write_text(json.dumps(definition(name, refs), indent=2) + '\n')


def assets():
    return [p for p in ASSETS.rglob('*') if not p.name.startswith('.')
            and p.relative_to(ASSETS).parts[0] not in ('Generated', 'Generated.meta')]


def importer(path):
    if path.is_dir():
        return 'DefaultImporter'
    check(path.suffix in IMPORTERS, f'unknown Unity importer for {path}')
    return IMPORTERS[path.suffix]


def metadata():
    # Create once. A rename must move the original .meta alongside the asset.
    for path in assets():
        meta = Path(str(path) + '.meta')
        if path.suffix == '.meta' or meta.exists():
            continue
        guid = hashlib.sha256(('labyrinth/' + path.relative_to(ASSETS).as_posix()).encode()).hexdigest()[:32]
        kind = importer(path)
        lines = ['fileFormatVersion: 2', f'guid: {guid}']
        if path.is_dir():
            lines.append('folderAsset: yes')
        lines.append(kind + ':')
        if kind == 'ScriptedImporter':
            lines.extend(['  internalIDToNameTable: []', '  externalObjects: {}', '  serializedVersion: 2',
                          '  userData:', '  assetBundleName:', '  assetBundleVariant:', THEME_SCRIPT,
                          '  disableValidation: 0', '  unsupportedSelectorAction: 0'])
        else:
            lines.append('  externalObjects: {}')
        with meta.open('x') as output:
            output.write('\n'.join(lines) + '\n')


def metadata_guid(meta):
    asset = meta.with_suffix('')
    check(asset.exists(), f'orphan {meta}')
    kind = importer(asset)
    lines = meta.read_text().splitlines()

    # Match the whole field, including its indentation. A malformed second key
    # must not disappear when looking for the one valid declaration.
    def fields(name):
        return [line for line in lines if re.match(rf'\s*{name}\b', line)]

    check(fields('fileFormatVersion') == ['fileFormatVersion: 2'], f'invalid metadata version in {meta}')
    guids = fields('guid')
    check(len(guids) == 1 and re.fullmatch(r'guid: [a-f0-9]{32}', guids[0]), f'invalid GUID in {meta}')
    check(fields('folderAsset') == (['folderAsset: yes'] if asset.is_dir() else []),
          f'invalid folder flag in {meta}')
    roots = [line for line in lines if line and not line[0].isspace()]
    check(fields(r'\w*Importer') == [kind + ':'] and roots[-1] == kind + ':',
          f'expected one {kind} root in {meta}')
    if kind == 'ScriptedImporter':
        check(fields('script') == [THEME_SCRIPT] and lines.index(THEME_SCRIPT) > lines.index(kind + ':'),
              f'invalid theme importer script in {meta}')
    return guids[0].removeprefix('guid: ')


def check_assets():
    paths, guids, definitions = set(), set(), set()
    for path in assets():
        key = str(path).casefold()
        check(key not in paths and not path.is_symlink(), f'collision or symlink at {path}')
        paths.add(key)
        if path.suffix == '.meta':
            guid = metadata_guid(path)
            check(guid not in guids, f'duplicate GUID {path}')
            guids.add(guid)
        else:
            check(Path(str(path) + '.meta').is_file(), f'no metadata for {path}')
        if path.suffix == '.asmdef':
            name = path.parent.name
            check(name not in definitions and name in GRAPH, f'unknown assembly {path}')
            check(json.loads(path.read_text()) == definition(name, GRAPH[name]), f'wrong assembly edges {path}')
            definitions.add(name)
        if path.suffix == '.cs':
            owners = [p for p in path.parents if p.name in GRAPH and p.parent == ASSETS / 'Labyrinth']
            check(len(owners) == 1, f'no assembly for {path}')
            name = owners[0].name
            source = path.read_text()
            if name not in ('Editor', 'Tests'):
                check(not re.search(r'\bUnityEditor\b', source), f'Editor dependency in {path}')
            if name not in CLIENT | {'Editor', 'Tests'}:
                check(not re.search(r'\bLabyrinth\.(Player|Audio|Art|Motion|Rendering|Tests)\b', source),
                      f'client dependency in {path}')
    check(definitions == GRAPH.keys(), 'missing assembly')
    for file in assets():
        if file.suffix in ('.asset', '.unity', '.mat', '.prefab'):
            for guid in re.findall(r'guid: ([a-f0-9]{32})', file.read_text()):
                check(guid in guids or guid.startswith('0000000000000000'), f'broken reference {file}')
    return len(guids)


def check_packages():
    root = ROOT / 'Packages'
    manifest = json.loads((root / 'manifest.json').read_text())['dependencies']
    lock = json.loads((root / 'packages-lock.json').read_text())['dependencies']
    depths = {}
    queue = collections.deque((name, version, 0) for name, version in manifest.items())
    while queue:
        name, version, depth = queue.popleft()
        entry = lock[name]
        check(entry['source'] in ('registry', 'builtin'), f'unapproved package {name}')
        if entry['source'] == 'registry':
            check(entry['url'] == 'https://packages.unity.com', f'unapproved registry {name}')
        check(re.fullmatch(r'\d+\.\d+\.\d+', entry['version']), f'floating or preview version {name}')
        if not depth:
            check(version == entry['version'], f'unlocked package {name}')
        if name in depths:
            continue
        check(depth == entry['depth'], f'wrong depth for {name}')
        depths[name] = depth
        queue.extend((k, v, depth + 1) for k, v in entry['dependencies'].items())
    check(lock.keys() == depths.keys(), 'unreachable package in lock')
    return len(lock)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--add-meta', action='store_true')
    parser.add_argument('--scaffold', action='store_true')
    args = parser.parse_args()
    if args.scaffold:
        scaffolding()
    if args.add_meta:
        metadata()
    print(f'{check_assets()} asset GUIDs, {len(GRAPH)} assemblies, {check_packages()} package locks checked offline')

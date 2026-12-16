"""Compile each engine-independent runtime assembly against .NET Standard 2.1."""

from graphlib import TopologicalSorter
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile


SOURCES = Path(__file__).resolve().parents[2] / 'Assets' / 'Labyrinth'

# The ordinary Linux player path. Invoking csc directly avoids SDK-generated
# framework, implicit using, Debug and host-specific symbols. District uses
# UNITY_5_3_OR_NEWER to exclude its offline geometry overload from players.
SYMBOLS = ('NET_STANDARD_2_1,NET_STANDARD,NETSTANDARD2_1,NETSTANDARD,CSHARP_7_3_OR_NEWER,'
           'UNITY_5_3_OR_NEWER,UNITY_STANDALONE,UNITY_STANDALONE_LINUX,UNITY_64,ENABLE_IL2CPP,ENABLE_INPUT_SYSTEM')


def compiler(env):
    sdks = subprocess.check_output(['dotnet', '--list-sdks'], env=env, text=True)
    installed = re.findall(r'^(\d+\.\d+\.\d+) \[(.+)\]$', sdks, re.M)
    options = [(int(v.split('.')[-1]), Path(folder) / v)
               for v, folder in installed if v.startswith('10.0.')]
    if not options:
        raise ValueError('The .NET 10 SDK is required for assembly checks.')
    sdk = max(options)[1]
    host = sdk.parent.parent / ('dotnet.exe' if os.name == 'nt' else 'dotnet')
    csc = sdk / 'Roslyn' / 'bincore' / 'csc.dll'

    # .NET 10 can use a separately cached Microsoft reference pack. Never
    # substitute the host runtime assemblies or fetch a missing dependency.
    nuget = Path(env.get('NUGET_PACKAGES') or Path.home() / '.nuget/packages').resolve()
    packs = [Path(folder).parent / 'packs/NETStandard.Library.Ref' for _, folder in installed]
    packs.append(nuget / 'netstandard.library.ref')
    for pack in packs:
        folder = pack / '2.1.0/ref/netstandard2.1'
        if (folder / 'netstandard.dll').is_file():
            return [host, csc, '-noconfig', '-nologo', '-nostdlib+', '-langversion:9',
                    '-target:library', '-optimize+', '-parallel-', '-define:' + SYMBOLS,
                    *[f'-r:{dll}' for dll in sorted(folder.glob('*.dll'))]]
    raise ValueError('Microsoft NETStandard.Library.Ref 2.1.0 is missing from SDK packs and the local NuGet cache.')


def assemblies(root):
    owned = {}
    runtime = {}
    for path in sorted(root.rglob('*.asmdef')):
        definition = json.loads(path.read_text(encoding='utf-8-sig'))
        name = definition['name']
        if not re.fullmatch(r'[A-Za-z0-9_.-]+', name) or name in owned.values() or path.parent in owned:
            raise ValueError(f'Invalid or ambiguous assembly name in {path}')
        owned[path.parent] = name
        if ('Editor' in definition.get('includePlatforms', []) or
                'TestAssemblies' in definition.get('optionalUnityReferences', [])):
            continue
        runtime[name] = (definition.get('references', []), [])

    for path in sorted(root.rglob('*.cs')):
        owner = next((folder for folder in path.parents if folder in owned), None)
        if owner is None:
            raise ValueError(f'No assembly owns {path}')
        name = owned[owner]
        if name in runtime and 'Engine' not in path.relative_to(owner).parts:
            runtime[name][1].append(path)
    if not runtime:
        raise ValueError(f'No runtime assemblies in {root}')
    return runtime


def check(root=SOURCES):
    runtime = assemblies(root.resolve())
    edges = {name: [r for r in refs if r in runtime] for name, (refs, _) in runtime.items()}
    with tempfile.TemporaryDirectory(prefix='labyrinth-assemblies-') as folder:
        env = dict(os.environ, DOTNET_CLI_HOME=folder, DOTNET_CLI_TELEMETRY_OPTOUT='1',
                   DOTNET_NOLOGO='1', DOTNET_PROCESSOR_COUNT='1', TMPDIR=folder, TEMP=folder, TMP=folder)
        command = compiler(env)
        for name in TopologicalSorter(edges).static_order():
            _, sources = runtime[name]
            if not sources:
                raise ValueError(f'No engine-independent sources in {name}')
            args = [*command, f'-out:{name}.dll', *[f'-r:{ref}.dll' for ref in edges[name]], *sources]
            result = subprocess.run(args, cwd=folder, env=env, text=True,
                                    stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
            if result.returncode:
                raise ValueError(f'{name} failed to compile\n{result.stdout.rstrip()}')
            if result.stdout:
                print(result.stdout, end='', file=sys.stderr)
    return len(runtime), sum(len(files) for _, files in runtime.values())


if __name__ == '__main__':
    try:
        count, files = check()
    except (OSError, ValueError, KeyError, subprocess.CalledProcessError) as error:
        sys.exit(str(error))
    print(f'{count} runtime assemblies, {files} source files checked with C# 9 and .NET Standard 2.1')

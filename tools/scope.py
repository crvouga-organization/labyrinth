"""Say who owns some paths, what else they reach and which other branches changed them.

Reads files and Git only. Never fetches, locks, writes or decides. Other
branches are as recent as this repository's last fetch.
"""
import argparse
from collections import defaultdict
from concurrent.futures import ThreadPoolExecutor
import os
from pathlib import Path
import re
import subprocess
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
import project

ROOT = Path(__file__).resolve().parents[1]
LINK = re.compile(r'\[([^]]+)\]\(([^)#]+)[^)]*\)')
LIMIT = 8
# The shared changes named in docs/owners.md, as the paths that carry them.
SHARED = {
    'Assets/Labyrinth/Contracts': 'public types and protocol that most assemblies compile against',
    'Assets/Labyrinth/Persistence': 'the format of saves and installed islands',
    'Assets/Labyrinth/Simulation/Checkpoint.cs': 'the format of saves',
    'Assets/Labyrinth/Session': 'room protocol and storage',
    'Packages': 'package pins',
    'ProjectSettings': 'project settings',
    'tools/project.py': 'the assembly graph',
    'tools/headless/identity.py': 'build identity',
    '.github': 'workflows',
    'tools/catalogue/islands.sha256': 'the pinned island collection',
    'content/islands': 'compiled islands, pinned by hash. Change their generator, never the pages',
}


class Failed(Exception):
    pass


def git(*args, cwd=None, ok=(0,), given=''):
    literal = [] if args[0] == 'check-ignore' else ['--literal-pathspecs']  # which it refuses
    result = subprocess.run(['git', '--no-optional-locks', *literal, *args], cwd=cwd or ROOT,
                            input=os.fsencode(given), capture_output=True)
    if result.returncode not in ok:
        raise Failed(os.fsdecode(result.stderr).strip() or f'git {args[0]} failed')
    return os.fsdecode(result.stdout)


def within(path, parent):
    return path == parent or path.startswith(parent + '/')


def relative(text):
    path = Path(os.path.normpath(ROOT / text))
    if path == ROOT or not path.is_relative_to(ROOT):
        raise Failed(f'{text} is not a path inside this checkout')
    return path.relative_to(ROOT).as_posix()


def rows():
    """Each table row of the ownership map, with the paths it links before its description."""
    page = ROOT / 'docs/owners.md'
    for line in page.read_text(encoding='utf-8').splitlines():
        cells = [cell.strip() for cell in line.strip().strip('|').split('|')]
        named = next((i for i, cell in enumerate(cells) if LINK.search(cell)), None)
        if not line.startswith('|') or named is None:
            continue
        paths = []
        for _, target in LINK.findall(cells[named]):
            path = Path(os.path.normpath(page.parent / target))
            if path.is_relative_to(ROOT):
                paths.append((path.parent if path.name == 'README.md' else path).relative_to(ROOT).as_posix())
        yield paths, ' | '.join(LINK.sub(r'\1', cell) for cell in cells)


def owner(path, table):
    """The rows with the closest listed ancestor of a path."""
    found = [(len(parent), text) for paths, text in table for parent in paths if within(path, parent)]
    return [text for size, text in found if size == max(found)[0]]


def guide(path):
    """The nearest directory README. The one at the root describes everything."""
    folder = ROOT / path
    for parent in (folder, *folder.parents):
        if parent == ROOT:
            return None
        if (parent / 'README.md').is_file():
            return (parent / 'README.md').relative_to(ROOT).as_posix()


def consumers(path):
    parts = path.split('/')
    if parts[:2] == ['Assets', 'Labyrinth'] and len(parts) > 2:
        return [name for name, refs in project.GRAPH.items() if parts[2] in refs]
    return []


def sidecars(paths):
    """An asset and its .meta travel together."""
    result = list(paths)
    for path in paths:
        if within(path, 'Assets'):
            result.append(path.removesuffix('.meta') if path.endswith('.meta') else path + '.meta')
    return list(dict.fromkeys(result))


def mine(base):
    """Paths this checkout changed since it left the base, committed or not."""
    start = git('merge-base', base, 'HEAD').strip()
    changed = git('diff', '--name-only', '--no-renames', '-z', start).split('\0')
    added = git('ls-files', '--others', '--exclude-standard', '-z').split('\0')
    return sorted(set(filter(None, changed + added)))


def branches(base):
    """Unmerged tips that this checkout does not already contain, one name for each, newest first."""
    current = git('symbolic-ref', '--quiet', '--short', 'HEAD', ok=(0, 1)).strip()
    tips = {}
    for line in git('for-each-ref', '--sort=-committerdate', '--no-merged', base, '--no-merged', 'HEAD',
                    '--format=%(objectname) %(refname)', 'refs/heads', 'refs/remotes').splitlines():
        tip, ref = line.split(' ', 1)
        kind, name = ref.removeprefix('refs/').split('/', 1)
        short = name if kind == 'heads' else name.partition('/')[2]
        if short not in (current, 'HEAD'):
            tips.setdefault(tip, name)
    return tips


def versions(base, tip, paths):
    """What a branch did to these paths since it left the base. None when it shares no history."""
    try:
        text = git('diff', '--raw', '--no-abbrev', '--no-renames', '-z', f'{base}...{tip}', '--', *paths)
    except Failed as error:
        if 'no merge base' in str(error):
            return None
        raise
    fields = text.split('\0')
    return [(path, meta.split()[3]) for meta, path in zip(fields[::2], fields[1::2])]


def worktrees(paths):
    """Uncommitted changes to these paths in the other worktrees of this repository."""
    found, missing = [], 0
    here = git('rev-parse', '--show-toplevel').rstrip('\n')
    for block in git('worktree', 'list', '--porcelain', '-z').split('\0\0'):
        facts = dict(line.partition(' ')[::2] for line in block.split('\0') if line)
        folder = facts.get('worktree')
        if not folder or folder == here or 'bare' in facts:
            continue
        name = facts.get('branch', '').removeprefix('refs/heads/') or 'a detached worktree'
        try:
            changed = git('diff', '--name-only', '--no-renames', '-z', 'HEAD', '--', *paths, cwd=folder)
            changed += git('ls-files', '--others', '--exclude-standard', '-z', '--', *paths, cwd=folder)
        except (Failed, OSError):
            missing += 1
            continue
        found += [(path, name) for path in filter(None, changed.split('\0'))]
    return found, missing


def overlaps(base, paths):
    """Lines about other work on these paths, the most contested first, and what went unread."""
    tips = branches(base)
    with ThreadPoolExecutor(4) as pool:
        results = list(pool.map(lambda tip: versions(base, tip, paths), tips))
    seen = defaultdict(lambda: defaultdict(list))
    for name, changes in zip(tips.values(), results):
        for path, blob in changes or ():
            seen[path][blob].append(name)
    have = {}
    if seen:
        for line in filter(None, git('ls-tree', '-r', '-z', 'HEAD', '--', *seen).split('\0')):
            meta, path = line.split('\t', 1)
            have[path] = meta.split()[2]
    dirty, missing = worktrees(paths)
    lines = defaultdict(list)
    for path, blobs in seen.items():
        blobs.pop(have.get(path, '0' * 40), None)
        if blobs:
            # The oldest tip with a version is the likeliest place the others took it from.
            named = [group[-1] + (f' (+{len(group) - 1})' if len(group) > 1 else '') for group in blobs.values()]
            more = f' and {len(named) - 3} more' if len(named) > 3 else ''
            lines[path].append((len(blobs), f'{len(blobs)} other version{"s" * (len(blobs) > 1)}, '
                                            f'{", ".join(named[:3])}{more}'))
    for path, name in dirty:
        lines[path].append((1, f'uncommitted in {name}'))
    ordered = sorted(lines.items(), key=lambda item: (-sum(size for size, _ in item[1]), item[0]))
    unread = []
    if results.count(None):
        unread.append(f'branches without shared history ({results.count(None)})')
    if missing:
        unread.append(f'unreadable worktrees ({missing})')
    return [f'{path}: {", ".join(text for _, text in found)}' for path, found in ordered], unread


def report(paths, base, everything=False):
    """The lines to print. Paths with the same answer share one block."""
    table = list(rows())
    ignored = set(git('check-ignore', '--stdin', '-z', ok=(0, 1), given='\0'.join(paths)).split('\0'))
    blocks = defaultdict(list)
    for path in paths:
        facts = [f'owner    {text}' for text in owner(path, table)]
        readme = guide(path)
        if readme:
            facts.append(f'read     {readme}')
        if not facts:
            facts.append('owner    none listed in docs/owners.md')
        used = consumers(path)
        if used:
            facts.append(f'used by  {", ".join(used)}')
        facts += [f'shared   {why}. Coordinate before changing it' for parent, why in SHARED.items()
                  if within(path, parent)]
        if path.endswith('.asmdef'):
            facts.append('shared   generated from tools/project.py. Change the graph there')
        if path in ignored:
            facts.append('ignored  local or generated output. Change its source')
        blocks[tuple(facts)].append(path)
    lines = []
    for facts, group in blocks.items():
        shown = group if everything else group[:LIMIT]
        lines.append(' '.join(shown) + (f' and {len(group) - len(shown)} more' if len(group) > len(shown) else ''))
        lines += ['  ' + fact for fact in facts]
    found, unread = overlaps(base, sidecars(paths))
    lines.append(f'Changed elsewhere since {base}, as of the last fetch' if found else
                 f'No other branch or worktree changed these since {base}, as of the last fetch')
    shown = found if everything else found[:LIMIT]
    lines += ['  ' + line for line in shown]
    if len(found) > len(shown):
        lines.append(f'  {len(found) - len(shown)} more paths. Name a narrower path or add --all')
    if found:
        lines.append(f'  Compare with git diff {base}...BRANCH -- PATH')
    if unread:
        lines.append('  Not compared: ' + ', '.join(unread))
    return lines


def main(argv):
    parser = argparse.ArgumentParser(prog='./lab scope', allow_abbrev=False, description=__doc__.splitlines()[0])
    parser.add_argument('paths', nargs='*', help='files or directories, planned ones too. Default: what you changed')
    parser.add_argument('--base', default='origin/main', help='where work starts and lands (origin/main)')
    parser.add_argument('--all', action='store_true', help='list every path')
    options = parser.parse_args(argv)
    try:
        if not git('rev-parse', '--verify', '--quiet', options.base + '^{commit}', ok=(0, 1)):
            raise Failed(f'No commit {options.base} here. Fetch it or name another with --base')
        paths = [relative(path) for path in options.paths] or mine(options.base)
        print('\n'.join(report(list(dict.fromkeys(paths)), options.base, options.all) if paths else
                        [f'Nothing changed since {options.base}. Name the paths you plan to change.']))
    except (Failed, OSError) as error:
        print(f'scope: {error}', file=sys.stderr)
        return 2
    return 0


if __name__ == '__main__':
    raise SystemExit(main(sys.argv[1:]))

"""Reconstruct the frozen inventory from Git objects independently of the checkout."""
import argparse
import hashlib
import json
import re
import subprocess
from pathlib import Path

BASE = '4df38544ff5f5e661dcd310b4c503804f9bf8c7c'
TREE = '3b203c15e4e049b051b72b7c78e7c356d95ff2e5'
PATHS = '7b5f639308537defb8d2068372d8316acfefdc55693714e698c67bf7cfe45730'
ROOT = Path(__file__).resolve().parents[1]

# Full matches. Exclude exceptions from the broader rule to expose overlaps.
# Owner, source, destination, acceptance test ID, condition for retirement.
RULES = (
    ('contracts', r'wire/(?:Cargo.toml|src/(?!chart\.rs$).+)', 'Contracts + Persistence',
     'save.read', 'read existing records and round-trip IDs, units and versions'),
    ('survey', r'(?:cartography|wire/generators|wire/examples|content)/.+|wire/src/chart\.rs', 'World',
     'world.repeat', 'rebuild all banks, preserve saved charts and validate unseen seeds'),
    ('residents', r'domain/.+', 'Life', 'life.day', 'replay a full day with and without a blocked errand'),
    ('voyage', r'(?:physics|sim)/.+', 'Simulation', 'voyage.return',
     'bank once on both islands across reloads and handoffs'),
    ('rooms', r'(?:server|net)/.+', 'Session', 'room.rejoin', 'recover four seats and reject a fifth'),
    ('art', r'client/(?:(?:assets|generators|geometry)/.+|look.json)', 'Art + Rendering',
     'art.import', 'match geometry, budgets, provenance and native review'),
    ('player', r'client/(?:src/.+|Cargo.toml)', 'Player + Motion + Audio',
     'player.voyage', 'review installed controls, motion, mix and Metal frame times'),
    ('delivery', r'desktop/.+|tools/(?:test_)?desktop[^/]*', 'Player + updater', 'ota.transition',
     'prove signed starter transition and interrupted activation recovery'),
    ('hosting', r'client/web/.+|platform/.+|tools/(?:test_)?(?:infra|github_env|lobby)\.py',
     'Retain lobby, Worker and infrastructure', 'host.compat', 'retain after room and delivery rehearsal'),
    ('verification', r'scenario/.+|tools/(?!(?:test_)?(?:desktop|(?:infra|github_env|lobby)\.py$)).+|'
     r'\.github/.+|\.cargo/.+|Cargo\.(?:toml|lock)|rust-toolchain.toml|\.gitignore',
     'Tests + build automation', 'clean.build', 'pass clean builds and retire obsolete dependencies'),
    ('guidance', r'docs/.+|(?:client/)?AGENTS.md|README.md', 'Retain current guidance and evidence',
     'review.clean', 'repeat launch and edits from updated instructions'),
)


def git(*args):
    return subprocess.check_output(['git', *args], cwd=ROOT)


def require(condition, detail):
    if not condition:
        raise ValueError(detail)


def inventory():
    require(git('rev-parse', BASE + '^{tree}').decode().strip() == TREE, 'wrong base tree')
    names = git('ls-tree', '-r', '--name-only', BASE)
    require(hashlib.sha256(names).hexdigest() == PATHS, 'changed path list')
    files = {}
    for path in names.decode().splitlines():
        matches = [rule for rule in RULES if re.fullmatch(rule[1], path)]
        require(len(matches) == 1, f'{path} has {len(matches)} owners')
        owner, _, destination, test, retirement = matches[0]
        files[path] = dict(owner=owner, destination=destination, test=test, retirement=retirement)

    def blob(path):
        return git('cat-file', 'blob', BASE + ':' + path)

    spatial = dict(re.findall(r'\("([a-z]+)", b"(.{8})"\)', blob('wire/src/chart.rs').decode()))
    banks = {}
    for path in files:
        if not path.startswith('content/current/') or not path.endswith('.pack'):
            continue
        name = Path(path).stem
        receipt = json.loads(blob(path[:-5] + '.json'))
        payload = blob(path)
        require(receipt['domain'] == name and receipt['bytes'] == len(payload)
                and receipt['sha256'] == hashlib.sha256(payload).hexdigest()
                and receipt['format'].encode() == payload[:8]
                and spatial.get(name, receipt['format']) == receipt['format'], path)
        banks[name] = dict(receipt, kind='spatial' if name in spatial else 'reusable')
    require(len(files) == 753 and len(banks) == 34 and len(spatial) == 24
            and spatial.keys() <= banks.keys(), 'incomplete baseline')
    return dict(commit=BASE, tree=TREE, paths_sha256=PATHS, files=files, banks=banks)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--json', action='store_true', help='emit every mapping and content digest')
    args = parser.parse_args()
    report = inventory()
    if args.json:
        print(json.dumps(report, indent=2, sort_keys=True))
    else:
        print(BASE, '753 paths mapped once, 24 spatial and 10 reusable payloads verified')

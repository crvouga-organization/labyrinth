"""Measure the lab check build loop with a private, minimal game source tree."""

import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import time
from typing import NamedTuple


ROOT = Path(__file__).resolve().parents[2]
CHECKS = Path('tools/checks')
# Csc invocations, maximum files written, maximum logical bytes written.
BUDGETS = {'cold': (1, 26, 2 << 20), 'warm': (0, 0, 0), 'edit': (1, 7, 2 << 20)}


class Output(NamedTuple):
    inode: int
    changed_ns: int
    modified_ns: int
    size: int
    digest: bytes


def stage(root):
    project = root / CHECKS
    for path in ('lab', 'global.json', CHECKS / 'Checks.csproj', CHECKS / 'NuGet.Config',
                 CHECKS / 'Presentation/surfaces.txt'):
        target = root / path
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(ROOT / path, target)
    shutil.copytree(ROOT / CHECKS / 'Fixtures', project / 'Fixtures')
    (root / 'Directory.Build.rsp').write_text(
        '-flp:logfile=build.log;verbosity=quiet;performancesummary;append\n')
    source = root / 'Assets/Labyrinth/Probe.cs'
    source.parent.mkdir(parents=True)
    source.write_text('class Probe { public static int Value => 1; }\n')
    # The checks embed the figure everybody is dressed from. Nothing here reads it.
    figure = root / 'Assets/Labyrinth/Motion/Resources/LabyrinthFigure.bytes'
    figure.parent.mkdir(parents=True)
    figure.write_bytes(b'')
    (project / 'Main.cs').write_text(
        'class Program { static void Main(string[] args) => '
        'System.Console.WriteLine(args[0] + "=" + Probe.Value); }\n')
    return source


def snapshot(project):
    files = {}
    for folder in ('bin', 'obj'):
        for path in (project / folder).rglob('*'):
            if path.is_file():
                stat = path.stat()
                files[str(path.relative_to(project))] = Output(
                    stat.st_ino, stat.st_ctime_ns, stat.st_mtime_ns, stat.st_size,
                    hashlib.sha256(path.read_bytes()).digest())
    return files


def measure(root, expected):
    log = root / 'build.log'
    log.unlink(missing_ok=True)
    before = snapshot(root / CHECKS)
    env = dict(os.environ, DOTNET_CLI_UI_LANGUAGE='en-US', DOTNET_PROCESSOR_COUNT='1',
               NUGET_PACKAGES=str(root / 'packages'), TMPDIR=str(root))
    peak = None
    with tempfile.TemporaryFile(dir=root) as output:
        start = time.monotonic()
        with subprocess.Popen([sys.executable, 'lab', 'check', 'contracts'], cwd=root,
                              env=env, stdout=output, stderr=subprocess.STDOUT) as child:
            # Reap this invocation alone. RUSAGE_CHILDREN would retain the cold peak.
            if sys.platform in ('linux', 'darwin'):
                _, status, usage = os.wait4(child.pid, 0)
                child.returncode = os.waitstatus_to_exitcode(status)
                peak = usage.ru_maxrss * (1024 if sys.platform == 'linux' else 1)
            else:
                child.wait()
        elapsed = time.monotonic() - start
        output.seek(0)
        transcript = output.read().decode(errors='replace')
    if child.returncode or transcript.splitlines().count(f'contracts={expected}') != 1:
        raise RuntimeError(f'Expected contracts={expected}, exit {child.returncode}\n{transcript}')

    summary = log.read_text(encoding='utf-8-sig')
    if summary.count('Task Performance Summary:') != 1:
        raise ValueError('Expected one MSBuild task summary')
    tasks = {name: int(count) for name, count in re.findall(r' ms +([\w.]+) +(\d+) calls', summary)}
    after = snapshot(root / CHECKS)
    written = sorted(path for path in after if before.get(path) != after[path])
    return dict(csc=tasks.get('Csc', 0), fixture_checks=tasks.get('GetFileHash', 0),
                writes=len(written), bytes_written=sum(after[path].size for path in written),
                rewritten_identically=[path for path in written if path in before
                                       and before[path].digest == after[path].digest],
                written=written, removed=sorted(before.keys() - after.keys()),
                elapsed_ms=round(elapsed * 1000), peak_rss_bytes=peak)


def benchmark(touch_control=False):
    with tempfile.TemporaryDirectory(prefix='lab-development-') as folder:
        root = Path(folder)
        source = stage(root)
        cold = measure(root, 1)
        if touch_control:
            source.touch()
        warm = measure(root, 1)
        source.write_text(source.read_text().replace('=> 1', '=> 2'))
        return dict(cold=cold, warm=warm, edit=measure(root, 2))


def violations(results):
    for phase, (compiles, writes, size) in BUDGETS.items():
        row = results[phase]
        if (row['csc'] != compiles or row['fixture_checks'] != 1 or row['removed']
                or row['writes'] > writes or row['bytes_written'] > size):
            yield f'{phase} expected {compiles} Csc, one fixture check, no removals, at most {writes} writes / {size} bytes'


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--touch-control', action='store_true',
                        help='trigger a redundant warm compile to exercise the failure budget')
    results = benchmark(parser.parse_args().touch_control)
    print(json.dumps(results, indent=2))
    if failures := list(violations(results)):
        sys.exit('\n'.join(failures))

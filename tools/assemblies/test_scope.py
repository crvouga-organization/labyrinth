"""Path lookups against the real ownership map, and overlaps in small private repositories."""

from contextlib import redirect_stderr, redirect_stdout
import io
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import project
import scope

OWNERS = '''# Owners

| Path | Responsibility | First check |
|---|---|---|
| [Contracts](../Assets/Labyrinth/Contracts/) | Units | `check contracts` |
| [Run](../Assets/Labyrinth/Contracts/Run/) | One run | `check run` |
| [Audio](../Assets/Labyrinth/Audio/) | Sound | `check sound` |
| Waves | [Sea](../Assets/Labyrinth/Rendering/Sea.cs) | Drawn by `Sea` |
'''


class Ownership(unittest.TestCase):
    """The map in this checkout stays usable for lookups."""

    def test_every_assembly_has_an_owner(self):
        table = list(scope.rows())
        for name in project.GRAPH:
            self.assertTrue(scope.owner(f'Assets/Labyrinth/{name}/New.cs', table), name)

    def test_listed_paths_exist(self):
        listed = [path for paths, _ in scope.rows() for path in paths]
        for path in [*listed, *scope.SHARED]:
            self.assertTrue((scope.ROOT / path).exists(), path)


class Repository(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.temp = Path(temp.name).resolve()
        self.root = self.temp / 'main'
        self.root.mkdir()
        clean = {key: value for key, value in os.environ.items() if not key.startswith('GIT_')}
        clean.update(HOME=str(self.temp), GIT_CONFIG_NOSYSTEM='1')
        for role in ('AUTHOR', 'COMMITTER'):
            clean.update({f'GIT_{role}_NAME': 'Test', f'GIT_{role}_EMAIL': 'test@example.invalid'})
        self.enterContext(patch.dict(os.environ, clean, clear=True))
        self.enterContext(patch.object(scope, 'ROOT', self.root))
        self.git('init', '-q', '-b', 'main')
        self.write('docs/owners.md', OWNERS)
        self.write('.gitignore', '/Assets/Generated/\n')
        for name in ('Contracts/Units.cs', 'Contracts/Run/Plan.cs', 'Audio/Mix.cs', 'Rendering/Sea.cs'):
            self.write('Assets/Labyrinth/' + name, 'base\n')
        self.commit()

    def git(self, *args, cwd=None):
        return subprocess.run(['git', *args], cwd=cwd or self.root, check=True, capture_output=True, text=True).stdout

    def write(self, name, text, root=None):
        path = (root or self.root) / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text)

    def commit(self):
        self.git('add', '-A')
        self.git('commit', '-qm', 'change')

    def branch(self, name, path, text, start='main'):
        self.git('switch', '-qc', name, start)
        self.write(path, text)
        self.commit()
        self.git('switch', '-q', 'main')

    def scope(self, *args, code=0):
        out, err = io.StringIO(), io.StringIO()
        with redirect_stdout(out), redirect_stderr(err):
            self.assertEqual(scope.main(['--base', 'main', *args]), code, err.getvalue())
        return out.getvalue() + err.getvalue()

    def test_closest_owner_and_consumers(self):
        text = self.scope('Assets/Labyrinth/Contracts/Run/Planned.cs')
        self.assertIn('check run', text)
        self.assertNotIn('check contracts', text)
        self.assertIn('used by  World, Life', text)
        self.assertIn('public types', text)
        self.assertIn('Drawn by', self.scope('Assets/Labyrinth/Rendering/Sea.cs'))
        self.assertIn('none listed', self.scope('elsewhere.txt'))
        self.assertIn('Change its source', self.scope('Assets/Generated/Port.unity'))

    def test_independent_work_is_quiet(self):
        self.branch('sound', 'Assets/Labyrinth/Audio/Mix.cs', 'louder\n')
        self.assertIn('No other branch', self.scope('Assets/Labyrinth/Contracts'))

    def test_same_file_and_stacked_copies(self):
        path = 'Assets/Labyrinth/Audio/Mix.cs'
        self.branch('sound', path, 'louder\n')
        self.branch('stacked', 'notes.txt', 'more\n', 'sound')
        self.branch('quiet', path, 'softer\n')
        text = self.scope(path)
        self.assertIn('2 other versions', text)
        self.assertIn('(+1)', text)
        self.assertIn('quiet', text)
        self.git('merge', '-q', 'stacked')
        self.git('switch', '-qc', 'mine', 'quiet')
        self.assertIn('No other branch', self.scope(path), 'merged work and my own are no overlap')

    def test_asset_and_metadata_overlap(self):
        self.branch('port', 'Assets/Port.prefab.meta', 'guid: 1\n')
        self.assertIn('Assets/Port.prefab.meta: 1 other version, port', self.scope('Assets/Port.prefab'))
        self.branch('port-asset', 'Assets/Port.prefab', 'port\n')
        self.assertIn('Assets/Port.prefab: 1 other version, port-asset', self.scope('Assets/Port.prefab.meta'))

    def test_deletion_counts_as_a_version(self):
        self.git('switch', '-qc', 'removal')
        (self.root / 'Assets/Labyrinth/Audio/Mix.cs').unlink()
        self.commit()
        self.git('switch', '-q', 'main')
        self.assertIn('1 other version, removal', self.scope('Assets/Labyrinth/Audio/Mix.cs'))

    def test_uncommitted_work_elsewhere_and_own_changes(self):
        other = self.temp / 'other tree'
        self.git('worktree', 'add', '-qb', 'busy', str(other))
        self.write('Assets/Labyrinth/Audio/Mix.cs', 'draft\n', other)
        self.write('Assets/New [1] é.cs', 'draft\n', other)
        self.write('Assets/New [1] é.cs', 'mine\n')
        self.write('Assets/Labyrinth/Audio/Mix.cs', 'mine\n')
        text = self.scope()
        self.assertIn('Mix.cs: uncommitted in busy', text)
        self.assertIn('New [1] é.cs: uncommitted in busy', text)
        self.assertNotIn(str(self.temp), text)
        (other / '.git').unlink()
        self.assertIn('unreadable worktrees (1)', self.scope())

    def test_no_changes_and_unrelated_history(self):
        self.assertIn('Nothing changed', self.scope())
        self.git('switch', '-q', '--orphan', 'pictures')
        self.write('Assets/Labyrinth/Audio/Mix.cs', 'unrelated\n')
        self.commit()
        self.git('switch', '-q', 'main')
        text = self.scope('Assets/Labyrinth/Audio')
        self.assertIn('No other branch', text)
        self.assertIn('without shared history (1)', text)

    def test_mistakes_fail_plainly(self):
        self.assertIn('not a path inside', self.scope('../secret', code=2))
        self.assertIn('No commit absent', self.scope('--base', 'absent', 'lab', code=2))
        (self.root / 'docs/owners.md').unlink()
        self.assertIn('owners.md', self.scope('lab', code=2))

    def test_long_answers_stop_and_reading_changes_nothing(self):
        self.git('switch', '-qc', 'many')
        for i in range(scope.LIMIT + 3):
            self.write(f'Assets/Labyrinth/Audio/{i:02}.cs', 'new\n')
        self.commit()
        self.git('switch', '-q', 'main')

        def files():
            return {path: path.read_bytes() for path in self.root.rglob('*') if path.is_file()}
        before = files()
        self.assertIn('3 more paths', self.scope('Assets/Labyrinth/Audio'))
        self.assertNotIn('more paths', self.scope('Assets/Labyrinth/Audio', '--all'))
        self.assertEqual(files(), before)


if __name__ == '__main__':
    unittest.main()

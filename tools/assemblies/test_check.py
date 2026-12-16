import json
from pathlib import Path
import tempfile
import unittest

from check import check


class AssemblyTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name) / 'Project with spaces'

    def add(self, name, code, *refs):
        folder = self.root / name
        folder.mkdir(parents=True)
        definition = {'name': name, 'references': refs}
        (folder / f'{name}.asmdef').write_text(json.dumps(definition))
        (folder / 'Source.cs').write_text(code)

    def test_transitive_reference_cannot_replace_a_direct_edge(self):
        self.add('Charts', 'public class Chart {}')
        self.add('Port', 'public class Dock { public Chart Map; }', 'Charts')
        self.add('Crew', 'public class Sailor { public Chart Map; }', 'Port')
        with self.assertRaisesRegex(ValueError, r'(?s)^Crew failed.*CS0246.*Chart'):
            check(self.root)

    def test_internal_types_stay_private_to_their_assembly(self):
        self.add('Charts', 'internal class Chart {}')
        self.add('Port', 'public class Dock { internal Chart Map; }', 'Charts')
        with self.assertRaisesRegex(ValueError, r'(?s)^Port failed.*CS0122.*Chart'):
            check(self.root)

    def test_runtime_profile_and_declared_edge(self):
        self.add('Charts', 'public class Chart {}')
        self.add('Port', '''
#if !NET_STANDARD_2_1 || !UNITY_STANDALONE_LINUX || !ENABLE_IL2CPP
#error Missing player symbols
#endif
#if NET10_0_OR_GREATER || UNITY_EDITOR || UNITY_SERVER || UNITY_INCLUDE_TESTS || LABYRINTH_VALIDATION
#error Wrong build configuration
#endif
public class Dock { public Chart Map; }
''', 'Charts')
        self.assertEqual(check(self.root), (2, 2))


if __name__ == '__main__':
    unittest.main()

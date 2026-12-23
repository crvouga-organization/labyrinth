import json
import unittest

from development import benchmark, violations


class DevelopmentTests(unittest.TestCase):
    def test_check_build_budget(self):
        results = benchmark()
        self.assertEqual(list(violations(results)), [], json.dumps(results, indent=2))

        warm = results['warm']
        for metric, value in (('csc', 1), ('writes', 1), ('bytes_written', 1),
                              ('fixture_checks', 0), ('removed', ['Checks.dll'])):
            with self.subTest(metric=metric):
                changed = dict(results, warm={**warm, metric: value})
                self.assertTrue(list(violations(changed)))

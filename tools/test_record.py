"""A capture reaches home only when the authoritative state says so."""
import unittest

from record import voyage_result


class VoyageEvidence(unittest.TestCase):
    def test_new_coast_does_not_require_a_hardcoded_latitude(self):
        for latitude in (-478, -22.5, 152):
            report = (
                f"walk tick=12000 x=-140.00 z={latitude} y=0.15 yaw=0.5\n"
                "voyage players=4 secured=true aboard=true\n"
                "frames=14400 ms p50=10 tick=12001 won=true found=true\n"
            )
            self.assertEqual(voyage_result(report, 4), 12001)
            self.assertIsNone(voyage_result(report, 1))

    def test_victory_requires_the_boat_and_treasure(self):
        report = (
            "voyage players=1 secured=true aboard=true\n"
            "frames=13000 ms p50=9.5 tick=17500 won=true found=true\n"
        )
        for field in ["secured", "aboard", "found", "won"]:
            with self.subTest(field=field):
                log = report.replace(field + "=true", field + "=false")
                self.assertIsNone(voyage_result(log, 1))
        self.assertIsNone(voyage_result("walk tick=5 won=true\n", 1))
        self.assertIsNone(voyage_result(report.splitlines()[1], 1))


if __name__ == "__main__":
    unittest.main()

"""Read frame evidence independently of Cargo or a GPU."""
import unittest

import desktop_bench


class FrameEvidence(unittest.TestCase):
    def test_rolling_interval_spans_two_report_windows(self):
        windows = [{"start_s": 0, "end_s": 5, "fps": 75},
                   {"start_s": 5, "end_s": 10, "fps": 75},
                   {"start_s": 10, "end_s": 11, "fps": 30}]
        total = {"end_s": 11, "rolling_fps": 50}
        self.assertEqual(desktop_bench.slowest(windows, total, 13), 50)
        with self.assertRaisesRegex(SystemExit, "ended early"):
            desktop_bench.slowest(windows, total, 306)
        # Older installations only report consecutive windows.
        self.assertEqual(desktop_bench.slowest(windows, {"end_s": 11}, 13), 75)

    def test_earned_return_and_adapter_are_distinct_from_join(self):
        output = ('AdapterInfo { name: "Apple M5", vendor: 0, backend: Metal }\n'
                  'lab_quality hdr=false prepass=true samples=1 fxaa=High/High\n'
                  'joined at tick=0\nlab_first_render after_join_ms=131.27\n')
        start = desktop_bench.evidence(output)
        self.assertEqual((start["adapter"], start["backend"]), ("Apple M5", "Metal"))
        self.assertEqual(start["first_render_after_join_ms"], 131.27)
        self.assertEqual(start["quality"]["prepass"], "true")
        self.assertEqual(start["quality"]["fxaa"], "High/High")
        self.assertIsNone(start["won"])
        end = desktop_bench.evidence(output + "frames=20000 ms p50=11 tick=9180 won=true found=true\n")
        self.assertTrue(end["won"])
        self.assertEqual(end["last_tick"], 9180)
        self.assertFalse(end["shader_error"])
        self.assertTrue(desktop_bench.evidence("ERROR Shader compilation failed")["shader_error"])

    def test_longest_hitch_keeps_its_location_for_reproduction(self):
        output = ("slow tick=99 x=0.12 z=-301.21 ms=71.64\n"
                  "slow tick=5194 x=2.62 z=21.51 ms=126.73\n"
                  "slow tick=8150 x=-0.04 z=-315.12 ms=57.80\n")
        self.assertEqual(desktop_bench.evidence(output)["worst_hitch"],
                         dict(tick=5194, x=2.62, z=21.51, ms=126.73))
        self.assertIsNone(desktop_bench.evidence("")["worst_hitch"])

    def test_revisits_keep_their_own_upload_and_cache_costs(self):
        data = ("stream tick=12 center=8,-1 ready_ms=53.82 uploaded_bytes=7800 cache_hits=0\n"
                "stream tick=840 center=8,-1 ready_ms=1.23 uploaded_bytes=0 cache_hits=12\n")
        first, again = desktop_bench.evidence(data)["crossings"]
        self.assertEqual(first["center"], [8, -1])
        self.assertEqual(again["center"], first["center"])
        self.assertEqual((again["ready_ms"], again["cache_hits"]), (1.23, 12))

    def test_comparison_rejects_mixed_devices_quality_and_unfinished_trips(self):
        total = dict(width=1280, height=720, players=4, offscreen=1, resized=0, fps=75, n=16000, missed=40)
        result = dict(hardware={"model": "Air"}, adapter="M5", backend="Metal", quality={"samples": "1"},
                      seed=7, route="walk-fruit-crew-film", seconds=306, warmup_seconds=2, total=total,
                      won=True, lowest_window_fps=62)
        summary = desktop_bench.compare(result, result)
        self.assertIn("offscreen proxy", summary)
        self.assertIn("unavailable", summary)
        waits = dict(result, total=dict(total, queue_wait_n=15500, queue_wait_p95=2.345))
        summary = desktop_bench.compare(waits, waits)
        self.assertIn("2.345", next(line for line in summary.splitlines() if "CPU queue wait p95" in line))
        self.assertIn("unavailable", next(line for line in summary.splitlines() if "Camera GPU p95" in line))
        for change in ({"adapter": "other"}, {"quality": None}, {"won": False}, {"seed": 8},
                       {"total": dict(total, offscreen=0)}, {"total": dict(total, resized=1)}):
            with self.subTest(change=change), self.assertRaises(ValueError):
                desktop_bench.compare(result, dict(result, **change))


if __name__ == "__main__":
    unittest.main()

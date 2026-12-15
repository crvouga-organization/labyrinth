"""Read frame evidence independently of Cargo or a GPU."""
import json
import os
import unittest

import desktop_bench


class FrameEvidence(unittest.TestCase):
    def test_misses_follow_the_render_clock_across_delayed_and_duplicate_ticks(self):
        output = (
            "lab_render frame=1 tick=0 graph_at_ms=508 after_join_ms=528 interval_ms=NaN resident=0\n"
            "lab_miss tick=74 clock_ms=527.999 ms=20 measured=0\n"
            "lab_miss tick=105 clock_ms=3499.999 ms=1035.23 measured=1\n"
            "lab_render frame=2 tick=74 graph_at_ms=3480 after_join_ms=3500 interval_ms=1035.23 "
            "resident=0 pipeline_window_ms=1000 prior_poll_ms=0.8 poll_ms=20\n"
            'lab_pipeline frame=2 id=3 label="A shader" shader=Some("private/path/wind.wgsl") '
            'fragment=Some("leaf.wgsl") masked=1 uv=0 prepass=1\n'
            "lab_render frame=3 tick=105 graph_at_ms=3551 after_join_ms=3555 resident=1\n"
            "lab_miss tick=105 clock_ms=3554.9 ms=55 measured=1\n"
            "lab_miss tick=107 clock_ms=3600 ms=45 measured=1\n"
        )
        trace = desktop_bench.evidence(output)["stalls"]
        self.assertEqual(trace["first_submission_ms"], 528)
        self.assertEqual(trace["first_resident_submission_ms"], 3555)
        startup, slow, second, unmatched = trace["misses"]
        self.assertEqual(startup["measured"], 0)
        self.assertIsNone(startup["render"]["interval_ms"])
        draw = slow["render"]
        self.assertEqual((draw["frame"], draw["tick"], second["render"]["frame"]), (2, 74, 3))
        self.assertEqual((draw["pipeline_window_ms"], draw["prior_poll_ms"]), (1000, 0.8))
        self.assertEqual(draw["new_pipelines"][0]["label"], "A shader")
        self.assertEqual(draw["new_pipelines"][0]["shaders"], ["leaf.wgsl", "wind.wgsl"])
        self.assertNotIn("render", unmatched)
        self.assertNotIn("private", json.dumps(trace, allow_nan=False))
        run = dict(seconds=15, stalls=trace, total=dict(width=1280, height=720, offscreen=1, resized=0, missed=3))
        self.assertIsNone(desktop_bench.trial_error(run))
        run["total"]["missed"] = 2
        self.assertIn("stalls disagree", desktop_bench.trial_error(run))

    def test_missing_or_legacy_render_clock_never_infers_a_stage(self):
        self.assertIsNone(desktop_bench.stalls("slow tick=105 x=73.53 z=-449.98 ms=1035.23\n"))
        output = ("lab_miss tick=105 clock_ms=3500 ms=30 measured=1\n"
                  "lab_render frame=3 tick=105 graph_at_ms=3501 after_join_ms=3505 resident=0\n")
        self.assertNotIn("render", desktop_bench.stalls(output)["misses"][0])

    def test_silent_mix_discards_pcm_and_never_opens_a_device(self):
        env = {"LAB_AUDIO": "old-output", "LAB_AUDIO_CLOCK": "1"}
        self.assertEqual(desktop_bench.audio_mode(env, False, True), "silent-mix")
        self.assertEqual(env, {"LAB_AUDIO": os.devnull, "LAB_CAPTURE_ONLY": "1"})
        self.assertEqual(desktop_bench.audio_mode(env, False, False), "off")
        self.assertEqual(env, {"LAB_CAPTURE_ONLY": "1"})
        with self.assertRaisesRegex(SystemExit, "offscreen"):
            desktop_bench.audio_mode({}, True, True)
        ok = "lab_mix rate=48000 channels=2 frames=1600\n"
        run = dict(seconds=15, audio_mode="silent-mix", total=dict(width=1280, height=720, offscreen=1, resized=0))
        self.assertIsNone(desktop_bench.trial_error(dict(run, **desktop_bench.evidence(ok))))
        for output in ("", "audio capture unavailable: failure\n", ok + "audio capture stopped: failure\n"):
            self.assertIn("silent mix", desktop_bench.trial_error(dict(run, **desktop_bench.evidence(output))))
        with self.assertRaisesRegex(ValueError, "audio"):
            desktop_bench.compare(run, dict(run, audio_mode="off"))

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

    def test_occlusion_must_be_active_for_the_entire_requested_sample(self):
        total = dict(width=1280, height=720, offscreen=1, resized=0, n=800, occlusion_n=800)
        run = dict(quality=dict(prepass="true", occlusion="true"), requested_depth="cull",
                   seconds=15, total=total, windows=[dict(n=400, occlusion_n=400)] * 2)
        self.assertIsNone(desktop_bench.trial_error(run))
        for change in (dict(total=dict(total, occlusion_n=712)),
                       dict(windows=[dict(n=400, occlusion_n=0)]),
                       dict(requested_depth="prepass"),
                       dict(quality=dict(prepass="false", occlusion="true"))):
            with self.subTest(change=change):
                self.assertIsNotNone(desktop_bench.trial_error(dict(run, **change)))
        plain = dict(run, quality=dict(prepass="true", occlusion="false"),
                     windows=[dict(n=800, occlusion_n=0)], total=dict(total, occlusion_n=0))
        self.assertIn("requested mode", desktop_bench.trial_error(plain))
        self.assertIsNone(desktop_bench.trial_error(dict(plain, requested_depth="prepass")))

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


class VoyageTests(unittest.TestCase):
    def test_crew_return_requires_final_game_state(self):
        output = (
            "walk tick=10230 x=15 z=-25 won=false load=62 caught=true shortcut=1 carrying=true\n"
            "walk tick=13440 x=0 z=-378 won=true load=62 caught=true shortcut=1 carrying=false\n"
            "voyage players=4 secured=true aboard=true\n"
            "frames=30000 elapsed=510 tick=15300 won=true\n"
        )
        report = dict(desktop_bench.evidence(output), route="walk-fruit-crew-film")
        self.assertTrue(desktop_bench.complete_voyage(report))
        self.assertEqual((report["first_carry_tick"], report["first_win_tick"]), (10230, 13440))
        for field, value in (
            ("players", 3), ("won", False), ("secured", False), ("aboard", False),
            ("route", "walk-fruit-film"),
        ):
            with self.subTest(field=field):
                self.assertFalse(desktop_bench.complete_voyage({**report, field: value}))

    def test_old_log_retains_win_without_crew_proof(self):
        output = "frames=18000 elapsed=306 tick=9180 won=true\n"
        report = dict(desktop_bench.evidence(output), route="walk-fruit-crew-film")
        self.assertTrue(report["won"])
        self.assertIsNone(report["players"])
        self.assertFalse(desktop_bench.complete_voyage(report))

    def test_full_comparison_checks_motion_and_the_whole_warmed_run(self):
        windows = [
            dict(start_s=s, end_s=min(s + 5, 508), fps=75, n=min(5, 508 - s) * 75,
                 missed=0, x=min(s, 100), z=0)
            for s in range(0, 508, 5)
        ]
        total = dict(width=1280, height=720, players=4, offscreen=1, resized=0, fps=75,
                     end_s=508, n=508 * 75, missed=0, rolling_fps=67)
        run = dict(hardware={"arch": "aarch64"}, adapter="test", backend="Vulkan",
                   quality={"samples": "1"}, seed=7, route="walk-fruit-crew-film",
                   seconds=510, warmup_seconds=2, full_requested=True, requested_offscreen=True,
                   requested_retina=False, first_carry_tick=10230, first_win_tick=13440,
                   last_tick=15300, players=4, won=True, secured=True, aboard=True,
                   windows=windows, total=total, lowest_window_fps=67)
        self.assertIn("full voyage (510 s)", desktop_bench.compare(run, run))
        for change in (
            dict(full_requested=False), dict(secured=False), dict(first_carry_tick=None),
            dict(first_win_tick=300), dict(requested_retina=True), dict(requested_offscreen=False),
            dict(windows=windows[:-1]), dict(windows=[dict(w, x=0) for w in windows]),
            dict(total=dict(total, n=50)), dict(total=dict(total, rolling_fps=47)),
            dict(total=dict(total, missed=1)), dict(total=dict(total, end_s=180)),
            dict(windows=[dict(windows[0], x=None)] + windows[1:]),
            dict(windows=[dict(windows[0], end_s=4)] + windows[1:]),
        ):
            with self.subTest(field=next(iter(change))), self.assertRaises(ValueError):
                desktop_bench.compare(run, dict(run, **change))

    def test_concatenated_logs_cannot_mix_wins_and_frame_totals(self):
        run = "lab_frame start_s=0 end_s=5 fps=75\nlab_frame_total n=375 end_s=5\n"
        with self.assertRaisesRegex(ValueError, "Multiple frame timelines"):
            desktop_bench.metrics(run + run)


if __name__ == "__main__":
    unittest.main()

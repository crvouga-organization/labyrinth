"""Negative controls and arithmetic checks. These tests never produce player evidence."""

from pathlib import Path
import tempfile
import unittest

from .actions import COMMAND, header, read_actions, request, rows
from .command import parse
from .evidence import (FRAME, INPUT, distribution, pace, records, trace_frames,
                      trace_inputs, validate_observation, write_recording)
from .media import check_stereo


class EvidenceTests(unittest.TestCase):
    def setUp(self):
        temporary = tempfile.TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.root = Path(temporary.name).resolve()

    def test_actions_are_bounded_and_ordered_per_seat(self):
        path = self.root / "actions.csv"
        valid = "0,0,0.6,0.8,1,0,Use,0,0\n0,3,0,0,0,-1,Call,3,255\n12,0,0,-1,2,0,None,1,0\n"
        path.write_text(header("7", 4) + valid)
        raw = read_actions(path, "7", 4)
        self.assertEqual([(tick, seat) for tick, seat, _ in rows(raw, "7", 4)], [(0, 0), (0, 3), (12, 0)])
        for seed, crew in (("8", 4), ("7", 2)):
            with self.assertRaises(ValueError):
                read_actions(path, seed, crew)
        for invalid in ("", valid + valid, valid + "10,1,0,0,0,0,None,0,0\n",
                        "108000,0,0,0,0,0,None,0,0", "0,4,0,0,0,0,None,0,0",
                        "0,0,NaN,0,0,0,None,0,0", "0,0,1,1,0,0,None,0,0",
                        "0,0,0,0,0,0,Warp,0,0", "0,0,0,0,0,0,None,4,0",
                        "0,0,0,0,0,0,None,0,256", "0,0,0,0,0,2,Use,1,0"):
            path.write_text(header("7", 4) + invalid)
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                read_actions(path, "7", 4)

    def test_seat_capture_and_request_match(self):
        options = parse(["review", "--crew", "4", "--clip", "25:7"])
        primary = request(options, 0, None, "one", "package")
        peer = request(options, 2, None, "one", "package")
        self.assertTrue(primary["movie"] and primary["stereo"])
        self.assertFalse(peer["movie"] or peer["stereo"])
        with self.assertRaises(ValueError):
            validate_observation(self.root, primary, "absent", None, None)

    def test_nearest_rank_and_sustained_window_include_stalls(self):
        observed = distribution(list(range(100, 0, -1)))
        self.assertEqual([observed[key] for key in ("p50", "p95", "p99")], [50, 95, 99])
        self.assertIsNone(distribution([]))
        short = pace([0, 50000, 66666, 83333, 133333], 50000)
        self.assertEqual(short["intervalsOverBudget"], 1)
        steady = pace([n * 1_000_000 // 60 for n in range(601)], 0)
        self.assertEqual(steady["intervalsOverBudget"], 0)
        self.assertEqual(steady["worstFiveSeconds"]["frames"], 300)
        self.assertEqual(short["intervalsAtLeast50Ms"], 1)
        self.assertIsNone(short["worstFiveSeconds"])
        long = pace([0, 10000, 20000, 5100000, 5120000], 0)
        self.assertEqual(long["worstFiveSeconds"], {"fromUs": 20000, "frames": 0, "fps": 0})
        with self.assertRaises(ValueError):
            pace([0, 10000, 12000], 12000)

    def test_input_trace_round_trip_detects_swapped_or_unexpected_commands(self):
        requested = (header("7", 2) + "0,0,0,1,0,0,Use,0,0\n1,1,0,0,1,0,Call,1,30\n").encode()
        walk = INPUT.pack(0, 3, 1, 0, 1, 0, 0, 1, 0, 0)
        idle = INPUT.pack(0, 3, 1, 0, 0, 0, 0, 0, 0, 0)
        call = INPUT.pack(0, 4, 2, 0, 0, 1, 0, 3, 1, 30)
        for seat, data in enumerate((walk, idle + call)):
            path = self.root / f"seat-{seat}/output"
            path.mkdir(parents=True)
            (path / "inputs.bin").write_bytes(data)
            plan = {"seat": seat, "seed": "7", "crew": 2, "lengthUs": 0}
            trace_inputs(path, plan, {"inputs": seat + 1}, {"run": 0, "tick": 3}, requested)
        write_recording(self.root, "7", [1, 2])
        output = list(rows((self.root / "actions.csv").read_bytes(), "7", 2))
        self.assertEqual(len(output), 3)
        self.assertEqual(output[-1], (1, 1, COMMAND.pack(0, 0, 1, 0, 3, 1, 30)))
        for seat, command in ((1, walk), (0, idle)):
            path = self.root / f"invalid-{seat}"
            path.mkdir()
            (path / "inputs.bin").write_bytes(command)
            plan["seat"] = seat
            with self.assertRaisesRegex(ValueError, "command differs|Unexpected active"):
                trace_inputs(path, plan, {"inputs": 1}, {"run": 0, "tick": 3}, requested)

    def test_partial_trace_never_proves_a_voyage(self):
        def frame(n, us, tick):
            return FRAME.pack(n, us, 0, tick, 100, 0, 0, 0, 0, False, 0, 0, 1.6, 0, 0, 0, 0,
                              1280, 720, 0, 0, 0, 0, -1, -1, -1, False)

        plan = {"startUs": 0, "lengthUs": 0, "movie": False}
        first = frame(1, 0, 1)
        for n, tail in enumerate((frame(2, 50000, 2), frame(2, 50000, 0), frame(1, 50000, 2), b"")):
            path = self.root / str(n)
            path.mkdir()
            (path / "frames.bin").write_bytes(first + tail)
            with self.assertRaisesRegex(ValueError, "Incomplete|backwards|truncated"):
                trace_frames(path, {"frames": 2, "pictures": 0}, {"frame": 1, "run": 0, "tick": 0}, plan, 0)
        with self.assertRaises(ValueError):
            list(records(self.root / "missing", INPUT, 1))

    def test_silent_study_cannot_claim_audio(self):
        metadata = {"sampleRate": 0, "sampleFrames": 0, "audioStartUs": 0}
        self.assertEqual(check_stereo(self.root, metadata, 0, 0, False), [])
        with self.assertRaises(ValueError):
            check_stereo(self.root, metadata, 0, 0, True)
        (self.root / "stereo.f32le").touch()
        with self.assertRaises(ValueError):
            check_stereo(self.root, metadata, 0, 0, False)


if __name__ == "__main__":
    unittest.main()

# Play Labyrinth in this checkout

Use the packaged Unity validation player for the selected commit. The launcher
stays offline. It never searches Applications, runs a bootstrap, installs tools
or contacts a public room.

```sh
./lab play --seed 7
./lab play --seed 7 --watch
./lab play --seed 7 --recover
./lab play --profile <local-profile-id>
```

The first launch creates a history for the exact unsigned 64-bit seed. Later
launches of that seed continue the same crew, even after they sail to another
island. `--profile` selects that history by its opaque ID. Each session starts
with a copy of its saved profiles and settings. Photographs and logs stay with
the session that made them. A rendered seat, clean process exit, checkpoint,
chart and return record are required before the history pointer changes.
The player owns decoding, compatibility checks and progress. The launcher
also checks the saved file digests and the schema, generator and protocol.
A damaged copy never starts a fresh voyage. `--recover` explicitly opens the
preceding clean copy, retaining the damaged one for diagnosis.

One launch at a time owns `.local/player/active.lock`. Session data, logs,
temporary directories and Unity preferences are private to this worktree.
Look in `.local/player/play/<session>/` and `.local/player/history/`. Keep
these directories private. They include save data and seat records.

## Prepare a build

Run `./lab build linux` or `./lab build mac` for the exact commit on an
authorized Headless Editor runner with a floating license. Linux crew review
also needs `./lab build server`. The game machine needs only the resulting
validation packages and receipts in this checkout.

| Host or role | Package directory | Receipt |
| --- | --- | --- |
| Linux x86-64 player | `Builds/Linux` | `.local/headless/linux.json` |
| Apple Silicon validation player | `Builds/Mac` | `.local/headless/mac.json` |
| Linux x86-64 authority | `Builds/Server` | `.local/headless/server.json` |

Download the private validation artifact for the matching machine and commit.
Extract the outer Actions ZIP to a new directory containing only
`player.tar.gz` and `receipt.json`. Leave the inner archive intact. Copy
the two SHA-256 values from the authenticated builder log for that job.

```sh
./lab import-build "$ARTIFACT" --archive-sha256 "$ARCHIVE_SHA" --receipt-sha256 "$RECEIPT_SHA"
```

Repeat with the separate server artifact and its own digests for a Linux
crew review. The import checks the current inputs, content, platform,
executable and complete package before replacing the worktree build. It
never launches a process from the archive. After an interruption, rerun
the same verified command to resolve the pending change.

Commit the project, content, catalogue and ingredient recipes, build and
player tools, and launch script before building. The launcher checks the Git
revision and input trees, package lock, Unity build report, native executable,
runtime, every packaged file and the staged copy. Both the island catalogue
and ingredient index must match their SHA-256 digests in the receipt. The
catalogue must contain precisely the 38 indexed pages, each with its recorded
length and SHA-256. Each of the eleven ingredient files must match the digest
in its name. Every target reports a sorted list of Burst library names.
The importer compares those names with the package and checks the native
headers. An empty list is valid only when no generated library is present.
This check cannot establish whether native Burst code runs. The receipt and
package must come from the trusted runner.
A local SHA-256 digest detects changes and does not establish publisher identity.
The executable starts from a frozen private copy. Publish a new verified
package and then its receipt atomically. With `--watch`, a compatible package
change, including baked art changes, requests a normal quit and reopens the
saved profile. Failed verification leaves the active session running. Source
edits alone never start a build, download, or license operation on the game
machine.

Interactive play requires an active Mac desktop or a local X11 or XWayland
desktop on Linux. The Linux display check uses `xrandr` or `xdpyinfo`.
`--silent` disables player audio. `--offscreen` implies silence, uses
`-batchmode -noaudio`, renders to a texture and still requires graphics support.
Offscreen play exits after the first seated render. It is a launch check.

## Review a voyage

```sh
./lab review --seed 7 --crew 4
./lab check journey --seed 7 --crew 4 --actions --replay
./lab review --seed 7 --crew 4 --actions .local/review/journey-7-crew4-v1.csv
./lab review --seed 7 --crew 4 --actions .local/review/journey-7-crew4-v1.csv --timings-only
./lab review --seed 7 --crew 1 --offscreen --clip 0:20
```

The generated four-seat commands put two crew on deck watch and send two
ashore. For two seats, generate with `--actions --replay` and use
`journey-7-crew2-v1.csv`. Player review is limited to one island. Use the
full pair in the [portable checks](../checks/README.md) for both voyages.
Expect contact differences between the survey fixtures and the native solver.

Each run starts fresh under `.local/player/review/<session>/`. A solo player
owns the local session. For two to four seats a separate authority binds
`127.0.0.1:0`, publishes its assigned port and receives a private stop file.
On Apple Silicon it is a second instance of the same package with `--serve`.
The authority runs with `-batchmode -nographics -noaudio`. Each seat uses a
different data root. Only seat zero can have a window, live controls or sound.
Other seats are independent silent offscreen players. Their rendering and
simulation costs contribute to the load on this one machine.

Without an action file, play the primary seat yourself. The other seats remain
neutral. Offscreen review needs a recording or a bounded clip. The launcher
waits for every rendered seat. A complete run must observe the crossing,
moving gate, carrying with the shortcut open, return, secured cargo and at
least six further seconds. These observations do not prove a particular route
through the shortcut. `--clip START:DURATION` records an excerpt in real
seconds from the start of observation. The game still plays through the
preceding interval. The minimum clip is one second and the limit is one hour.
A clip makes no completion claim.

### Input recordings

Use UTF-8 CSV with decimal seed digits and the requested crew count.
For example, this two-seat recording contains a step and a call.

```csv
Labyrinth,1,7,2
tick,seat,x,z,yaw,pitch,verb,slot,loud
0,0,0,1,0,0,None,0,0
0,1,0,0,0,0,Call,0,0
```

Order unique rows by tick then seat. Tick zero is the first 30 Hz input
opportunity after the crew is visible to that player. Each seat counts its
own opportunities. Authority ticks and command sequences are recorded
separately. The last tick is 107999. Seat and slot start at zero. Movement
is a world-space unit vector or shorter, yaw and pitch are radians, and
loudness is a byte. Verbs are `None`, `Use`, `Drop`, `Call`, `ResetWeight`,
`Sleep` and `New`. Missing rows hold gaze and slot with neutral movement,
action and voice. The player retains the real sequence. The authority decides
the outcome. Network timing and live contacts can change that outcome.

### Evidence

The primary camera records JPEG frames at up to 30 samples per second, plus
the ending frame. The listener tap writes unmodified interleaved stereo float
samples on little-endian hosts. A bounded buffer keeps file I/O off the DSP
thread. The first callback timestamps align sound and pictures. Hardware
output latency is unknown. Local FFmpeg with libx264 and ffprobe are required
for a movie. Encoding uses measured frame times and runs after play. A silent
run omits the audio stream. `--timings-only` omits image and audio capture
while leaving the ordinary sound mix active unless silenced.

Open `report.json` only after a successful exit. It binds the package, embedded
build identity, per-seat request digest, input source, modes, timing summary
and artifact digests. `actions.csv` records the commands actually submitted.
Under each `seat-N/output`, `frames.csv` links the clock, gate, cargo and
camera pose to individual pictures. `inputs.csv` includes sequence numbers
and the prior observed authority tick. `contacts.csv` lists confirmed causes.
The primary movie is `seat-0/output/voyage.mp4`. Missing frames, changed build
identity, incomplete or mismatched inputs, a lost seat and audio clock drift
above 200 ms prevent publication. Failed runs retain raw files locally.

Startup measures process launch to readiness file detection, polled every
50 ms. Pace uses monotonic time between seated render callbacks, including
stalls. These are CPU-side callback intervals. There is no measurement of
display presentation. Warm-up defaults to five seconds for a voyage and zero
for a clip. `--warmup SECONDS` changes the exclusion at the start of the
measured interval. The summary reports nearest-rank p50, p95 and p99,
intervals over 16.67 ms, 50 ms stalls and the worst full five-second
window. Delayed Unity CPU and GPU work samples have their own timestamps.
They overlap. Unsupported counters and incomplete windows are null. The
GC marker covers recorded collection work only. Trace collection itself has
a cost. Capture runs also include GPU readback and JPEG compression. Repeat
without recording. Offscreen runs and validation builds cannot establish
release performance or artistic approval.

## Focused checks

```sh
python3 -m unittest discover -s tools/player -t tools
dotnet run --project tools/player/checks -c Release
dotnet run --project tools/player/checks -c Release -- /path/to/commands.csv 7 2
```

The Python checks launch only a command observer in a temporary directory.
The C# checks exercise the same input reader as the player. Both are offline.
Neither runs Unity or establishes that a voyage has been completed.

## Unity references

- The [Player build GUID](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityeditor/build/reporting/buildsummary/guid)
  links the running app to its build report.
- [FrameTiming](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/frametiming)
  defines the CPU and GPU spans. [Profiler counters](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/profiler/counters-reference)
  describe platform and build availability.
- [End-of-frame capture](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/screencapture/capturescreenshotintorendertexture)
  and [thread-safe JPEG encoding](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/imageconversion/encodearraytojpg)
  inform the camera queue. [OnAudioFilterRead](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/monobehaviour/onaudiofilterread)
  supplies the live interleaved mix on the audio thread.

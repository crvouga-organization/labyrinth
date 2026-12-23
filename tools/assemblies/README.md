# Runtime assembly checks

Run from the repository root.

```sh
python3 -B tools/assemblies/check.py
python3 -B -m unittest discover -s tools/assemblies
```

The checker uses the installed .NET 10 SDK's C# compiler directly. It reads
Microsoft's `NETStandard.Library.Ref` 2.1.0 from an installed SDK pack or the
local NuGet package cache (`NUGET_PACKAGES` or `~/.nuget/packages`). A machine
with only the .NET 10 SDK might lack this reference pack. Missing prerequisites
fail the check. It performs no restore and never runs the compiled game code.
Compiler output lives in a temporary directory removed after each run.

Each runtime assembly under `Assets/Labyrinth` compiles separately in dependency
order. Only its direct project references from the nearest `.asmdef` are passed
to Roslyn. This catches accidental access to another assembly's internal types
and missing direct dependencies. The tests exercise both failures.

The check uses C# 9, .NET Standard 2.1 and the native Linux player symbols
listed in [check.py](check.py). Editor, test, server and validation symbols stay
off. Files in `Engine/` and Editor and test assemblies are excluded. Source
files behind inactive preprocessor branches contribute no executable code.

Only a real Unity import and target build can verify package resolution,
engine callbacks, generated systems, all platform symbols and assembly
constraints, Burst, stripping, native compilation and player startup.
This check supplies no Unity assemblies and emulates no Unity APIs.

## Measure a development build

Run `python3 -IB tools/assemblies/development.py` for JSON with the pinned
.NET SDK. The existing PR assembly test discovery runs the same budget.
Each invocation copies the launcher, SDK selection, checks project, offline
NuGet configuration and embedded fixtures into a fresh temporary directory.
Two tiny C# files exercise the real game source glob and the Release build
in `./lab check contracts`. The probe prints the command and compiled value.
It must print 1 twice and then 2 after a one-digit implementation edit.
The separate contracts suite still checks the actual game.

| Build | Required Csc calls | Maximum output paths written | Maximum logical bytes |
|---|---:|---:|---:|
| Empty project cache | 1 | 26 | 2 MiB |
| Same inputs | 0 | 0 | 0 |
| Implementation edit | 1 | 7 | 2 MiB |

Every phase must still hash the fixtures once and remove no output.
The Linux SDK baseline has 23 cold paths. The edit updates two copies
each of the assembly, symbols and apphost plus the intermediate reference
assembly. Review extra work on SDK or fixture changes before adjusting
the limits. To exercise the failure case, run
`python3 -IB tools/assemblies/development.py --touch-control`. Changing
only the source timestamp before the warm run should fail the budget
and list the redundant outputs under `rewritten_identically`.

- [MSBuild performance summaries](https://learn.microsoft.com/visualstudio/msbuild/msbuild-command-line-reference)
  count compiler and hash tasks. File snapshots count each new or changed
  path under checks `bin` and `obj` once at its final size. Metadata changes
  count even with equal content. Transient files, repeated writes within
  one build, SDK caches and physical disk traffic are outside this measure.
- Elapsed milliseconds include launcher, restore, build and probe. The OS
  page cache stays warm. [wait4](https://docs.python.org/3/library/os.html#os.wait4)
  supplies per-invocation maximum RSS on Linux and macOS, null elsewhere.
  This is a single-process high-water mark. Concurrent memory can be higher.
  Neither timing nor memory gates CI.
- This fixture never launches Unity. For real builds use the separate
  [authorized runner](../headless/README.md) when idle and retain its
  measurements separately. Fixture times cannot predict import or player builds.

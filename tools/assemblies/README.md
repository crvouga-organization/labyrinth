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

The check uses C# 9, .NET Standard 2.1 and the desktop Linux player symbols
listed in [check.py](check.py). Editor, test, server and validation symbols stay
off. Files in `Engine/` and Editor and test assemblies are excluded. Source
files behind inactive preprocessor branches contribute no executable code.

Only a real Unity import and target build can verify package resolution,
engine callbacks, generated systems, all platform symbols and assembly
constraints, Burst, stripping, native compilation and player startup.
This check supplies no Unity assemblies and emulates no Unity APIs.

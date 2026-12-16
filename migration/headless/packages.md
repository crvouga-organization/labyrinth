# Unity package audit

The target is [6000.7.0f1](https://unity.com/releases/editor/whats-new/6000.7.0f1)
at changeset `ea2b73bb28cf`. The [manifest](../../Unity/Packages/manifest.json)
and [candidate lock](../../Unity/Packages/packages-lock.json) are review inputs.
The first clean import by this exact Headless Editor must still establish
the complete dependency graph. Local .NET and Python checks do not run UPM.

## How to reproduce

`./lab doctor --policy` checks the version pins and the local dependency graph.
`./lab doctor --packages` separately compares 11 public package changelogs
and three registry metadata records. It downloads no package archives.
The live documentation can advance within a series. Treat a change as a
reason to review the version against the pinned Editor.

Unity's [6.7 core index](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/packages-all/pack-core)
links to a specific documentation series for each core package. The changelog's
`thisPackageMetaData` field gives its full version. The registry's latest
release can differ from the version included in the Editor.

| Package | Version observed | Version source |
| --- | --- | --- |
| Animation Rigging | 6.7.0 | [Changelog](https://docs.unity3d.com/Packages/com.unity.animation.rigging@6.7/changelog/CHANGELOG.html) |
| Collections | 6.7.0 | [Changelog](https://docs.unity3d.com/Packages/com.unity.collections@6.7/changelog/CHANGELOG.html) and [engine module forwarding](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/packages-all/pack-core/com-unity-collections) |
| Entities | 6.7.0 | [Changelog](https://docs.unity3d.com/Packages/com.unity.entities@6.7/changelog/CHANGELOG.html) |
| Input System | 6.7.0 | [Changelog](https://docs.unity3d.com/Packages/com.unity.inputsystem@6.7/changelog/CHANGELOG.html) |
| Unity Physics | 6.7.0 | [Changelog](https://docs.unity3d.com/Packages/com.unity.physics@6.7/changelog/CHANGELOG.html) |
| Performance testing API | 6.7.0 | [Changelog](https://docs.unity3d.com/Packages/com.unity.test-framework.performance@6.7/changelog/CHANGELOG.html) |
| Test Framework | 1.9.1 | [Changelog](https://docs.unity3d.com/Packages/com.unity.test-framework@1.9/changelog/CHANGELOG.html) |
| Profiling Core | 1.0.3 | [Changelog](https://docs.unity3d.com/Packages/com.unity.profiling.core@1.0/changelog/CHANGELOG.html) |
| SRP Core, URP, URP Config, Shader Graph | 17.7.0 | Unity's 6000.7 staging manifests for [Core](https://raw.githubusercontent.com/Unity-Technologies/Graphics/6000.7/staging/Packages/com.unity.render-pipelines.core/package.json), [Universal](https://raw.githubusercontent.com/Unity-Technologies/Graphics/6000.7/staging/Packages/com.unity.render-pipelines.universal/package.json), [Universal Config](https://raw.githubusercontent.com/Unity-Technologies/Graphics/6000.7/staging/Packages/com.unity.render-pipelines.universal-config/package.json) and [Shader Graph](https://raw.githubusercontent.com/Unity-Technologies/Graphics/6000.7/staging/Packages/com.unity.shadergraph/package.json) |
| Mono Cecil, Scriptable Build Pipeline, Searcher | 1.11.6, 1.23.1, 4.9.5 | Unity [Mono Cecil](https://packages.unity.com/com.unity.nuget.mono-cecil), [build pipeline](https://packages.unity.com/com.unity.scriptablebuildpipeline) and [Searcher](https://packages.unity.com/com.unity.searcher) registry records |

## Inferences to check against the installed package manifests

- The [6.7 built-in module list](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/packages-all/pack-build)
  includes Hierarchy and Hierarchy Core. It omits the old Analytics module.
  Check the exact module dependencies of UI Toolkit and Entities during import.
- The [Mathematics move into the engine](https://docs.unity.com/en-us/engine/6000.7/manual/whats-new/unity65)
  and [Burst documentation](https://docs.unity.com/en-us/engine/6000.7/manual/programming-environment/script-compilation/burst/building-projects)
  explain the forwarding packages. A [6.6 project lock](https://git.xfe.studio/XFEstudio/AshfallFrontier/Blob?branch=dev&path=Packages%2Fpackages-lock.json)
  supplies provisional versions for Mathematics 1.4.0, Burst 2.0.0 and
  NUnit 2.1.0, plus the UI Toolkit edges. Shader Graph requests Graph
  Authoring 1.0.0. Confirm its bundled version and any dependencies.
- The [Collections 6.7 record](https://versionalert.com/unity/package-releases/com.unity.collections/6.7.0)
  and older [Entities](https://versionalert.com/unity/package-releases/com.unity.entities/6.5.0)
  and [Physics](https://versionalert.com/unity/package-releases/com.unity.physics/6.5.0)
  records inform the provisional minimum dependencies. The hidden
  Serialization package is assumed to advance with Entities to 6.7.0.
  Its version and edges, the Test Framework patch actually included on
  December 8, and other built-in edges need verification on first import.

The runner rejects any change to a tracked lock and any untracked Unity source.
Review a mismatch in the private job directory, correct the pins in a separate
source edit, then repeat in a clean checkout. Never bless a generated lock or
a changed dependency automatically.

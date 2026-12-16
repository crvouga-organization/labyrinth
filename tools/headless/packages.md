# Unity package audit

The Linux x64 Headless Editor [6000.7.0f1](https://unity.com/releases/editor/whats-new/6000.7.0f1)
at changeset `ea2b73bb28cf` produced the [lock](../../Packages/packages-lock.json)
during a Server import. Its 38 packages include 31 built-ins and seven packages
from Unity's registry. The [manifest](../../Packages/manifest.json) follows the
Editor’s ordering and requests the exact 18 direct versions. The one correction
to the emitted manifest requests Test Framework 1.9.0, matching the built-in
version Unity resolved when asked for 1.9.1.

The lock's SHA-256 is
`b50228cd8bf36ea3d7340c759221aeb1e3b237e67c3232cfab09e70532f4c8af`.
It identifies the resolved graph. A successful import alone says nothing
about compilation, licensing on another host or the resulting player.

## What the Editor resolved

- The [core packages](https://docs.unity.com/en-us/engine/6000.7/manual/packages-list/packages-all/pack-core)
  include Animation Rigging, Collections, Entities, Input System, Physics
  and Performance Testing at 6.7.0. The render pipeline packages and Shader
  Graph resolve to 17.7.0.
- The Editor supplies Burst 2.0.0, Mathematics 1.4.0, Graph Authoring 1.0.0,
  Profiling Core 1.0.3 and NUnit 2.1.1. Test Framework requests a minimum
  NUnit version of 2.1.0. Its public [1.9 changelog](https://docs.unity3d.com/Packages/com.unity.test-framework@1.9/changelog/CHANGELOG.html)
  advertised Test Framework 1.9.1 at review time.
- UI Toolkit depends on Accessibility. Entities pulls in Hierarchy and the
  Unity Analytics module. The lock lists the exact 15 engine modules.
  No separate Serialization package was resolved.
- Entities requests Scriptable Build Pipeline 1.23.1. UPM resolved 4.0.3.
  Both Linux SDKs and the x86_64 Linux toolchain are direct dependencies.
  They share one transitive sysroot. Including both SDKs follows the Server
  import and does not by itself enable another target.

| Unity registry package | Resolved version | Depth |
| --- | --- | --- |
| [Linux ARM64 SDK](https://packages.unity.com/com.unity.sdk.linux-arm64) | 1.1.1 | 0 |
| [Linux x86_64 SDK](https://packages.unity.com/com.unity.sdk.linux-x86_64) | 1.1.1 | 0 |
| [Linux toolchain](https://packages.unity.com/com.unity.toolchain.linux-x86_64-linux) | 1.1.1 | 0 |
| [Sysroot](https://packages.unity.com/com.unity.sysroot.base) | 1.1.1 | 1 |
| [Mono Cecil](https://packages.unity.com/com.unity.nuget.mono-cecil) | 1.11.6 | 1 |
| [Scriptable Build Pipeline](https://packages.unity.com/com.unity.scriptablebuildpipeline) | 4.0.3 | 1 |
| [Searcher](https://packages.unity.com/com.unity.searcher) | 4.9.5 | 2 |

## Checks

Run `./lab doctor --policy` offline. It checks package membership, versions,
sources, registry URL, dependency minima, reachability and depths. Run
`python3 -B -m unittest discover -s tools/headless -p test_packages.py` for
the isolated checks, including rejection of a changed SDK source or sysroot.

The optional `./lab doctor --packages` additionally reads 11 public
changelogs and seven registry metadata records. It downloads no package
archives. Documentation can advance within a series. Review changes against
the Editor and keep the documentation observations separate from UPM pins.

For each target use an authorized, clean Headless Editor build. The runner
rejects source and package changes. If Unity rewrites a package file, review
the private diff, update the reviewed inputs together and repeat the clean
import. Never update a lock automatically in a build job.

## URP files generated during import

Two disposable Linux Server imports produced the same empty
`DefaultVolumeProfile` and the same `UniversalRenderPipelineGlobalSettings`
in the root of `Assets`. They differed only in the two asset GUIDs, the
profile link and 47 managed reference IDs repeated in two lists.
`run.check_import` verifies the pair of native asset sidecars and replaces
the matching profile GUID with `<profile>` for comparison. It numbers the
managed IDs from zero in order of first occurrence. SHA-256 then covers
both documents, including their exact Unity script GUIDs and class names.
The [runner](run.py) holds the two fingerprints. Review any other change
in the private project before updating them.

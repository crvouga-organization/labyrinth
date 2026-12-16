# Offline desktop update rehearsal

From the repository root run `python3 migration/ota/test.py`. The integration
command is `./lab ota-test`. The script takes no parameters. It uses an
installed .NET 10 SDK, an empty package source list, one MSBuild worker,
at most two logical .NET processors and no build servers. Build output,
CLI home, caches, synthetic channel, room, players and
profiles stay isolated. The temporary tree is deleted on exit. No Unity
installation, personal account, network connection or desktop session is
needed. Run on Linux or macOS. Windows file publication remains unverified.

## What runs

- [Fixtures](Fixtures.cs) build two ZIPs from the test player, bootstrap and
  deterministic content. Both carry the same common bank. B changes content
  and advances the synthetic profile schema. The rehearsal uses the existing
  numeric pointer and file names `channel-<id>-<platform>.json` and
  `game-<id>-<platform>.zip`. Chunks are authenticated ranges into that
  immutable ZIP. They need no additional release asset per chunk. Production
  range handling and [release limits](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases)
  still need live delivery evidence.
- A disposable P-256 key independently signs the SHA-256 digests of the
  exact UTF-8 manifest and complete archive in the harness only.
  [.NET ECDsa.VerifyHash](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.ecdsa.verifyhash?view=net-10.0)
  verifies each using the ephemeral public key. The signing key stays in
  memory. The public test key is passed to the test worker only in its
  temporary private fixture directory. Issuer, protected workflow
  and log verification are simulated verifier outputs. The negative cases
  change one at a time. The installed entry refuses the fixture. This proves
  no GitHub OIDC identity, Sigstore inclusion, Apple signature or notarization.
- [Channel checks](ChannelChecks.cs) pin the production verifier arguments,
  refuse absent inclusion proofs, substitute an archive signature and
  run the read-only release check with the fixture signer. The two required
  verifier files are inert layout entries. No release verifier or certificate
  is downloaded, generated or invoked. A scripted HTTP handler has no socket
  implementation. It changes redirects, byte ranges and response headers
  while keeping the signed release unchanged.
- The unpublished format-2 fixture adds generator, schema, minimum OS,
  executable modes and SHA-256 per 1 MiB range to the manifest. Authentication
  precedes interpretation. The original complete proof, archive, expanded
  size and file-count ceilings still apply. The pin covers the full envelope.
  Cache reuse requires matching length and digest, including a resumed prefix.
  Verify the whole reconstructed ZIP, exact regular files, paths, modes and
  installed signature policy before selecting an app.
- [The probe](Probe/Program.cs) is a framework-dependent .NET child. It
  receives the [Unity pipe contract](../../Bootstrap/README.md), opens
  the copied profile, runs a second process for the authority exchange and
  writes a small software frame. Two independent clients use distinct
  synthetic seats. The shared room file remains unchanged across a release
  and one local rollback. Two seed directories retain chart bytes, positions
  in millimetres, cargo, private solo tickets and a banked trophy. The test
  records and schema change are synthetic. No real save or account is read.
- [Session checks](SessionChecks.cs) deliver raw OS document frames to that
  child, separate from the activation channel. Invalid framing, unexpected
  origins and private fields in public URLs are refused. Hold a download
  open while a different saved profile is selected. Its GUID must survive
  staging and activation. Try stale messages, a missing or conflicting
  first-run marker, ambiguous saves, an unavailable source and a stale
  join. Check the periodic monitor with a short test interval. A service
  failure leaves the independent solo process and its lease intact. A
  successful retry command stages the blocked release while the original
  session keeps playing.
- [Restart tests](Restart.cs) cut the supervising process before publication,
  before player launch, after readiness and after activation. A separate
  start passes an official public link and a local path through the
  supervisor's stdin to the signed helper and the verified test player,
  then checks an independent status request. A separate child uses a
  64 KiB [file size limit](https://man7.org/linux/man-pages/man2/getrlimit.2.html)
  to force a failed write. A second check refuses a space request larger
  than the available volume. These are storage pressure proxies. No disk
  is filled. File flush, rename, directory sync, child leases and restarts
  are real. Hardware power loss remains untested.
- [Helper checks](HelperChecks.cs) start the same supervisor and worker
  code with a test-only apphost in each signed ZIP. The regular executable
  refuses these packages. Terminate the outer process immediately before
  starting the replacement and again after the new helper has authenticated
  itself. Check PID, nonce, release and profile ownership. Change the
  channel between handoff and hosted launch. On a separate attempt, break
  the rollback player after it writes to its copy. Require an unchanged
  active pair, byte-identical preserved generation and successful clean
  recovery on the next explicit request.
- [Integrity](Integrity.cs) and [recovery](Recovery.cs) reject bad signatures,
  untrusted identity, missing transparency, malformed metadata, mismatched
  platform, oversized archives, paths, links, changed files and chunks,
  stale releases and conflicting IDs. They try a failed conversion, blocked
  retry, missing or stale authority, wrong session, frame, profile and digest,
  lost commit pipe, damaged previous app and abnormal exit after acknowledging
  a rollback. A failed candidate keeps A runnable offline. A stale client
  cannot join the simulated room. Transfer counters exclude manifest and
  pointer bytes. The reported timings include local fixture I/O only.

## Starter and release gates

The [observed starter contract](../delivery/README.md) at
`4df38544ff5f5e661dcd310b4c503804f9bf8c7c` requires three executable roles
and a nonempty material file. It can invoke the server for seed creation
before trial and delegates only after activation. Neither new payload is
a starter package. The fixture refuses direct replacement and leaves
unsupported state untouched. Nothing publishes or modifies the pointer.

Delegation from the installed starter, dormant versions, authorized one-time conversion
receipts, actual seeded saves and private ticket bindings remain blocked
pending a signed compatible handoff and tests of the installed bytes.
The rehearsal does not authenticate a public release or exercise a Unity
player, real room, Mac quarantine, self-contained signed package, Gatekeeper
or Metal. Helper replacement is tested only with the framework-dependent
fixture worker. Each version has its own helper. The original launcher is
never overwritten. Production activation remains disabled.

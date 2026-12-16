# Labyrinth desktop bootstrap

Unity owns the title screen, progress, invitations, controls and gameplay. The
bootstrap owns the installed application, profile selection and child lifetime.
Keep it outside the Unity assembly graph. Publish it as a [self-contained
.NET 10 executable](https://learn.microsoft.com/en-us/dotnet/core/deploying/)
for the target runtime. It has no NuGet dependencies.

**Installed activation is disabled.** Independent of the build inputs below,
the entry point refuses to open an installation. `--policy` prints the pinned
channel and trust requirements and returns nonzero. No runtime option selects
an installation directory, download URL, trust root, key or verifier.

## Release verification

The public hint stays at `https://labyrinth.chrisvouga.dev/desktop/current.json`.
Its only field is a positive integer `id`. The [channel](Channel.cs) reads
`channel-<id>-<platform>.json` and `game-<id>-<platform>.zip` from the fixed
GitHub desktop release. The [reader](DesktopChannel.cs) allows a single
HTTPS release asset redirect to GitHub's asset hosts. A byte range must
return 206 with the requested endpoints and the signed archive length.
No redirects for the service, cookies, credentials or URL overrides.

An envelope has three fields. `manifest` is a string preserving the exact
UTF-8 JSON text. `bundle` and `archiveBundle` are independent Sigstore v0.3
JSON blob bundles for those bytes and the complete final ZIP respectively.
Use `cosign sign-blob` for each after all platform signing and stapling.
The [verifier](Verification.cs) binds both signatures to this repository,
the protected main deployment workflow, GitHub OIDC issuer and the same
40-digit source revision. It requires a signed checkpoint and inclusion
proof for every transparency entry. A signature promise alone fails.
The archive signature uses the signed SHA-256 digest, then the entire ZIP
and every range are hashed again before any entry is opened.

The camelCase format-2 [manifest](Channel.cs) names one platform. Build IDs
and generator numbers must also fit the signed player fields. Sign a SHA-256
per contiguous 1 MiB range, including a possibly shorter final range. ZIPs
contain regular files only with Unix modes 0100755 or 0100700 for executable
files and 0100644 or 0100600 otherwise. The installed copy is private.
Limits are 2 MiB per proof, 768 MiB per archive, 2 GiB expanded and 4096
files. Reusing an ID with a different proof fails. Keep the service pointer
unchanged until all installed populations have an authorized path forward.

The distributor must authenticate [Cosign v3.1.6](https://github.com/sigstore/cosign/releases/tag/v3.1.6)
independently using the [upstream procedure](https://docs.sigstore.dev/cosign/system_config/installation/)
and obtain an authenticated [public Sigstore trusted root](https://docs.sigstore.dev/cosign/system_config/custom_components/)
before packaging. Include the [Apache 2.0 license](https://github.com/sigstore/cosign/blob/v3.1.6/LICENSE),
required notices and dependency provenance. Cosign delegates certificate,
artifact and transparency verification to
[sigstore-go v1.4.1](https://github.com/sigstore/sigstore-go/tree/v1.4.1/pkg/verify).
The [blob command](https://github.com/sigstore/cosign/blob/v3.1.6/cmd/cosign/cli/verify/verify_blob.go)
accepts the SHA-256 digest of the entire object, allowing bounded memory
without keeping a second ZIP in the profile. A private working
directory prevents that argument from resolving to a file. Both the
bundle and pinned root are supplied locally. The verifier runs with a
cleared environment and no inherited trust options.

| Mandatory file | Linux package root | Mac relative to `Labyrinth.app/Contents` |
|---|---|---|
| Unity player | `Labyrinth` | `MacOS/Labyrinth` |
| Supervisor | `Labyrinth.Bootstrap` | `Helpers/Labyrinth.Bootstrap` |
| Cosign | `cosign` | `Helpers/cosign` |
| Offline trust | `trusted_root.json` | `Resources/trusted_root.json` |
| Launch Services | — | `MacOS/Launcher` |

Build the supervisor with MSBuild properties `LabyrinthCosignSha256` and
`LabyrinthSigstoreRootSha256` set to the lowercase SHA-256 values of the
final files, after signing Cosign on Mac. The protected build must record
the approved upstream artifacts and their digests before any re-signing.
On Mac also compile in the ten-character `LabyrinthAppleTeam`. The
[Developer ID requirement](https://developer.apple.com/documentation/technotes/tn3127-inside-code-signing-requirements/)
is checked with strict code verification, hardened executable checks
and a Gatekeeper assessment of the notarized app. Packaging must separately
validate stapling on the final app before signing the archive. A clean,
quarantined offline Mac run remains required.

`Labyrinth.Bootstrap --verify-channel PROOF ZIP` is read-only. It writes
the authenticated build identity as JSON only on success. This check covers
both signatures, archive bytes, chunks, modes, paths and file hashes. It
does not launch the app, apply an update or certify Apple distribution.
There are no approved binary or root pins in a source checkout.

## Play and recovery

1. The [installed supervisor](Installed.cs) owns the private directory
   `~/.local/share/labyrinth` on Linux or
   `~/Library/Application Support/dev.chrisvouga.labyrinth` on Mac. Only
   the outer launcher initializes a new installation. A missing or damaged
   state file in any pre-existing directory requires recovery. The working
   directory, executable, payload and mutable installation must be outside
   development checkouts.
2. Check the desktop channel on startup, every 15 minutes during play and
   before a room join. `Install.Stage` runs off the UI thread. Report its steps
   and transferred bytes to Unity. The numeric pointer is only a hint. Pin
   the highest authenticated build and proof digest before fetching chunks.
   The verifier must authenticate the exact manifest with the protected
   main deployment workflow, GitHub issuer and [Sigstore transparency
   evidence](https://docs.sigstore.dev/cosign/verifying/verify/). Mac also
   requires Developer ID, hardened runtime, the correct bundle identifier,
   [notarization and stapling](https://developer.apple.com/documentation/security/customizing-the-notarization-workflow)
   and Gatekeeper acceptance of the complete app.
3. A single downloader stages a complete version beside the running one. Verify
   each chunk, the assembled archive and every installed file before launch.
   An interrupted range may resume from a private partial file. Only verified
   chunks become reusable. The application, helper and channel receipt are
   separate from mutable profiles, charts, tickets and caches. Keep the
   profile writer available during transfer. Read the latest selected
   profile again when recording the completed stage.
4. A new install needs the signed channel. Later local play can start from
   a verified pair offline. An update or rollback gets an independent copy
   of its matching profile before launch. On failed startup the active pair
   stays available and automatic trials stop. Use the player's retry command.
   If the very first install never committed, `--install` gives one explicit
   retry. An initial `--join labyrinth://join/<room>` requires a fresh channel
   check in both the outer launcher and the selected helper. A failed hosted
   start cannot silently become a local session. A local rollback never
   restores a room.
5. `state.json` selects app and profile together. The system flushes the file,
   [renames it atomically](https://man7.org/linux/man-pages/man2/rename.2.html)
   and [syncs the containing directory](https://man7.org/linux/man-pages/man2/fsync.2.html).
   The player cannot enter play until this publication succeeds. On restart
   an uncommitted trial is blocked. The previous successful app retains its
   own compatible profile. No profile is pruned by the bootstrap.

### Closed-process handoff

The [handoff](Handoff.cs) replaces a helper by choosing a complete,
verified version directory. Keep the signed launcher intact. It holds the
supervisor lock for the session and records a single pending handoff. The
selection, app directory ID, build ID, proof digest, active generation,
parent process ID, scope and fresh 32-byte nonce are bound together.
The private inherited pipes carry the child process ID and public invitation.
The worker must match the recorded intent, actual parent, working directory,
executable and verified payload. The launcher checks the worker's nonce,
identity and process ID before granting launch permission.

The worker holds a separate helper lock through exit. The verified player
holds the profile lease. No next launch can recover a pending handoff until
both have closed. Interruption while replacing the helper or running an
update trial blocks that candidate. A clean previous-build request also
requires a matching final reply and the actual closed worker process.
A rollback gets a new generation containing the preserved profile bytes.
The original stays on disk even if the rollback trial writes and fails.

## Unity player contract

In an installed session, the bootstrap starts the verified native player with
two inherited [anonymous pipes](https://learn.microsoft.com/en-us/dotnet/standard/io/how-to-use-anonymous-pipes-for-local-interprocess-communication).
Use `AnonymousPipeClientStream` with `PipeDirection.In` and the handle from
`LABYRINTH_BOOTSTRAP_IN`, and `PipeDirection.Out` with
`LABYRINTH_BOOTSTRAP_OUT`. Keep both streams for the session. Clear the two
environment variables before spawning any child. Leave stdout for player
logs. No pipes means no installed recovery controls.

Every message has a four-byte little-endian length from 1 through 8192,
followed by exactly that many UTF-8 JSON bytes. Flush each message.
The [contract](Handshake.cs) uses case-sensitive camelCase properties, forbids
unknown and repeated properties and requires all non-optional fields. Keep pipe I/O
off the main thread.

| Direction | Record | Meaning |
|---|---|---|
| In | `Challenge` | `build`, `nonce`, `profile`, `data`, `lease`, `hosted` |
| Out | `Ready` | `nonce`, `profile`, `running`, `authority`, `hosted`, `frame`, `progress` |
| In | `true` | Published and ready for play |
| Out | `Request` | `{"command":"previous","nonce":"<session nonce>"}` |
| In | `Acknowledgement` | `{"command":"previous","nonce":"<session nonce>","accepted":true}` |

Open `lease` with `FileMode.Open`, `FileAccess.Write`, `FileShare.None`
before touching progress and hold it through process exit. Use `data` as
the session root. The selected directory is `data/<profile>` with a
hyphenated lowercase GUID in D format. The GUID stays fixed across private
copies. Keep the lease and hosted return ticket outside this tree.

For a new installation only, the bootstrap writes a private file
`data/<profile>/fresh` containing exactly that 36-byte ASCII GUID. A fresh
challenge can use the player's in-memory readiness world. The launcher
never interprets missing progress as an invitation to create a new save.
After a real local voyage publishes `room.save`, send the profile command
below. The launcher syncs the published directory entries and binds the
selected GUID to this generation atomically before removing the unused
fresh marker. A single first publication can
be recovered if the player stopped before sending its selection. Refuse
ambiguous first publications. Existing selections require an actual
checkpoint and successful player validation. Rollback retains the choice
made in the corresponding generation.

Use the nonce from the challenge, a fresh 64-character lowercase hex string.
The three build records have the same shape. They contain `id` (unsigned
64-bit number), `revision` (40 hex digits), `protocol` (unsigned 16-bit),
`content` (64 hex digits), `generator` (unsigned 32-bit) and `schema`
(unsigned 16-bit). Report the player's own build and the build observed
in a valid authority exchange. Never echo the challenge as evidence.

After decoding progress, joining the selected authority and presenting a
seated frame, send a positive frame counter and the digest of the quiescent
profile tree. In ordinal order of slash-separated paths relative to `data`,
append the UTF-8 name including the profile prefix, one zero byte and the raw
32-byte SHA-256 of each regular file. Report SHA-256 of the concatenation
as lowercase hex. Keep the tree still until the commit reply. A missing
response, invalid record or timeout aborts the trial. A review receipt
cannot authorize activation.

## Session commands

Wait for the commit reply before sending commands. Keep at most one request
in flight. Every request carries `command` and `nonce`. Replies echo both
fields and include `accepted`. On a timeout, EOF, framing error or mismatch
stop using the command stream. Existing solo play can continue.

| Command | Action | Player timeout |
|---|---|---|
| `join` | Require a fresh check before each later online admission, including one from a document. The active proof must match the signed high-water mark. A stale, busy or offline player cannot join. | 30 s |
| `previous` | Request a verified local rollback from the title screen. | 30 s |
| `retry` | Queue an explicit background retry. A positive reply promises only that the job was queued. | 5 s |
| `profile` | Include `"profile":"<lowercase D GUID>"` for a published local save within this player's generation. | 5 s |
| `status` | Poll no more than once every two seconds. | 5 s |

Status replies add `state` (`checking`, `current`, `downloading`, `staged`,
`blocked`, `offline`, `failed`), `id` (highest authenticated build),
`downloaded` (verified range bytes including reuse) and `total` (ZIP bytes).
Unknown byte counts are zero. No request carries a ticket or file contents.
An initial hosted challenge is separately gated before the player starts.

When the player requests the previous build, [session control](SessionControl.cs)
checks the current session and verifies the previous app and profile.
Only an exact positive acknowledgement permits a clean player exit.
Stay open on refusal, timeout, EOF or mismatched nonce. The supervisor
requires a clean exit, reacquires the leases and rechecks the previous
pair before launching it locally. The request cannot select an arbitrary
path or build.

### Document opens

With `--open-stream` the supervisor receives OS document events on standard
input. The verified child gets `LABYRINTH_BOOTSTRAP_OPEN=1` and a separate
standard input pipe only in this mode. Clear that variable along with the
two pipe variables. Each notification is one four-byte little-endian length
from 1 through 8192 followed by that many strict UTF-8 bytes. Accept only a
public invitation or an absolute local `.labyrinth` path. Normalize
`https://labyrinth.chrisvouga.dev/#<room>` to `labyrinth://join/<room>`
before forwarding. The child receives only the custom scheme or an absolute
path, as raw text without JSON. Forward only after commit. Unity owns the file import, the
decision to open it and the online admission check. A damaged document
stream cannot open a session, request a rollback or end play.

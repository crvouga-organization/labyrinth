# Labyrinth desktop bootstrap

Unity owns the title screen, progress, invitations, controls and gameplay. The
bootstrap owns the installed application, profile selection and child lifetime.
Keep it outside the Unity assembly graph. Publish it as a [self-contained
.NET 10 executable](https://learn.microsoft.com/en-us/dotnet/core/deploying/)
for the target runtime. It has no NuGet dependencies.

**Installed activation is disabled.** The entry point refuses to open an
installation until production verification is available. `--policy` prints
the pinned channel and trust requirements and returns nonzero. No command
accepts a replacement key, directory, download URL or unverified package.

## Play and recovery

1. The installed supervisor opens its private local directory. A fresh,
   empty directory requires explicit initialization. A missing or damaged
   state file in an existing directory requires recovery. Never start the
   installed updater from a development checkout.
2. Check the desktop channel at startup, periodically during play and before
   a room join. `Install.Stage` runs off the UI thread. Report its steps
   and transferred bytes to Unity. The numeric pointer is only a hint. Pin
   the highest authenticated build and proof digest before fetching chunks.
   The verifier must authenticate the exact manifest with the protected
   main deployment workflow, GitHub issuer and [Sigstore transparency
   evidence](https://docs.sigstore.dev/cosign/verifying/verify/). Mac also
   requires Developer ID, hardened runtime, the correct bundle identifier,
   [notarization and stapling](https://developer.apple.com/documentation/security/customizing-the-notarization-workflow)
   and Gatekeeper acceptance of the complete app.
3. A single writer stages a complete version beside the running one. Verify
   each chunk, the assembled archive and every installed file before launch.
   An interrupted range may resume from a private partial file. Only verified
   chunks become reusable. The application, helper and channel receipt are
   separate from mutable profiles, charts, tickets and caches.
4. `Install.PlayLocal()` handles offline play. A candidate gets an independent
   profile generation before launch. On failed startup the active pair stays
   available and automatic trials stop. Retry with `Stage(source, retry: true)`
   only after an explicit player request. `Launch(selection, source, invitation)`
   requires a fresh channel check for hosted play. Pass one nonsecret
   `--join labyrinth://join/<room>` invitation. The local authority and room
   service own their respective saves. A local rollback never restores a room.
5. `state.json` selects app and profile together. The system flushes the file,
   [renames it atomically](https://man7.org/linux/man-pages/man2/rename.2.html)
   and [syncs the containing directory](https://man7.org/linux/man-pages/man2/fsync.2.html).
   The player cannot enter play until this publication succeeds. On restart
   an uncommitted trial is blocked. The previous successful app retains its
   own compatible profile. No profile is pruned by the bootstrap.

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
unknown and repeated properties and requires all fields. Keep pipe I/O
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
hyphenated GUID in D format. The GUID stays fixed across private copies.
Keep the lease and hosted return ticket outside this tree.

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

When the player requests the previous build, `Install.HandleRequest`
checks the current session and verifies the previous app and profile.
Only an exact positive acknowledgement permits a clean player exit.
Stay open on refusal, timeout, EOF or mismatched nonce. The supervisor
requires a clean exit, reacquires the leases and rechecks the previous
pair before launching it locally. The request cannot select an arbitrary
path or build.

# Room integration and checks

The portable command entry is `["room"] = RoomChecks` in `Program.Commands`.
Run `dotnet run --project migration/Portable -c Release -- room` from the root.
The test uses OS-assigned loopback ports, private scratch directories, synthetic
chart and frame bytes, and the contract crew's actual command admission.
`node --test migration/delivery/worker.test.mjs` separately exercises the
Worker code with local storage bindings.

## Owner boundaries

- Open one `RoomAuthority` per room or solo profile. An explicit `ulong` seed
  allows creation only if no chart and no checkpoint exist. Supply
  `createChart(seed)`, `verifyChart(seed, bytes)` and
  `mount(chart, checkpoint)`. A null checkpoint means fresh state.
  The mounted `IRoomGame` owns gameplay, participation, input acknowledgements,
  the full snapshot codec and the opaque simulation checkpoint.
- A Worker room created without a seed cannot publish to `/chart`.
  Supply `bundled(null)` to select installed bytes on first open, and
  `bundled(savedSeed)` to recover that exact chart. A changed digest fails.
- Use `FileRoomStore(directory, leasePath)` in the private profile area.
  Use one stable lease per room, outside the profile when hashing it during
  play. `WorkerRoomStore.FromEnvironment(out seed)` uses the Container's
  private callback. The Worker binds the room and fences the writer.
- Supply only an authenticated build receipt as `build` on `Open`.
  `RoomClient.Authority` reports it. A default build has ID zero.
  `RoomGuest.verifyAuthority` can reject it before any ticket or chart is
  accepted. Set the same 32-byte shared content ID at both ends to enforce
  content compatibility in addition to protocol, generator and schema.
- `RoomGuest(verifyChart, readSnapshot, ...)` calls the chart decoder before
  reserving a seat, even on cache hits. `readSnapshot(RoomFrame)` receives
  the welcome and every full update. Decode `frame.Bytes` and retain the
  resolved chart with the view. A wiped crew can receive repeated ticks.
  Run, tick within a run, and acknowledgement cannot move backwards.
- Give the guest a profile name and paired private load and atomic save
  callbacks. The key binds the profile to the hosted endpoint or local
  history. Keep records private and serialize joins for that profile.
  A staged record survives loss of the welcome. Without both callbacks the
  guest is transient. Use `UseReturnTicket(room, decimalTicket)` only for
  the two separate fields of a private desktop import.
- Solo calls `RoomClient.ConnectLocal(room, guest)` and
  `client.ExchangeLocal(command)` once per 30 Hz tick. The latter drives
  the authority synchronously. Hosted play starts `RoomServer.Start` on
  port 8080 after `Open`, then calls `room.Advance()` at 30 Hz.
  Empty rooms pause. The Worker owns idle shutdown. `IdleExpired` reports
  60 seconds without a connection, including pending handshakes.
- Remote play calls `RoomClient.ConnectAsync(invitation, guest, token)` and
  `await client.StreamAsync(next, accepted, token)`. The asynchronous
  `next(CancellationToken)` dequeues one command and must respect its token.
  The synchronous `accepted(RoomFrame)` callback sees the new `client.Frame`
  after the guest decoder and before the next decoder call. Hand off each
  result to the main thread for presentation. Cancellation, disposal or an
  error ends the session. Use `ExchangeAsync` for a single request and reply
  outside the stream. `PayloadBytes` counts command and update bytes,
  excluding admission, WebSocket framing and media. Voice is a level.
- Dispose clients and server, then the authority for the final checkpoint,
  then the mounted game and store. The caller owns both game and store,
  including on open failure. Storage calls are synchronous on the authority.
  A failed checkpoint or fenced writer stops that authority. Reopen only
  through the owning store. Pending trophy deliveries are part of the saved
  generation and retain the winner's ticket after seat replacement.

## Evidence boundaries

[Service metadata](../../../delivery/baseline-v1.json) fixes the host,
versions and bounds. The [Worker](../../../../platform/cloudflare/worker.ts)
owns reservations, deletion and ledger deduplication. The room uses the
[WebSocket opening handshake](https://www.rfc-editor.org/rfc/rfc6455#section-4)
and delegates framing to
[WebSocket.CreateFromStream](https://learn.microsoft.com/en-us/dotnet/api/system.net.websockets.websocket.createfromstream?view=netstandard-2.1).
The [DEFLATE final block](https://www.rfc-editor.org/rfc/rfc1951#section-3.2.3)
must consume the transfer exactly. Storage uses 512 KiB parts. The relay
receives 32 KiB chunks with a 32-chunk window.

Remote updates use a [delivered snapshot baseline](https://gafferongames.com/post/snapshot_compression/)
and [byte masks](https://capnproto.org/encoding.html#packing). Each socket
keeps its last successfully delivered bytes. Clients on the same pair share
one patch. The encoder aligns an insertion or deletion and transmits every
other changed byte. A new voyage or a patch larger than the full frame uses
the full frame. A fingerprint mismatch requests one full copy of the exact
reply without submitting the action again. At most 16 commands may be
in flight. During repair the client pauses sends and buffers later replies
in place. The server retains this many immutable snapshots, so even a
repeated tick and acknowledgement can be recovered by its delivery order.
The client always receives complete decoded bytes. The fingerprints detect loss of synchronization.
Chart and checkpoint integrity use SHA-256 separately.

The fixture changes delivered acknowledgements while holding the winning
tickets and saved run fixed. It also holds chart bytes fixed across two
rooms while changing only one history. A local HTTP listener substitutes
for the private callback and records idempotent ledger keys. The accelerated
test clock cannot establish real tick timing, game bandwidth, stripped
player support, hosted service behavior or a gameplay outcome.

## Network measurements

Use `room --frames FILE [clients]` with a public snapshot trace and one
to four connections (default four). Each snapshot is prefixed by its
positive little-endian 32-bit length. Begin with the welcome and include
at least 30 consecutive updates. Keep the raw trace outside source control.
The command prints its SHA-256. `room --measure` supplies a repeatable
synthetic stream with 170 changed offsets per tick and occasional insertions.

The codec pass times a shared encoder, separate seat envelopes and full
decoding with a byte comparison. The loopback pass replays those same
public bytes through the real WebSocket transport and a synthetic authority.
It checks every acknowledgement and every decoded byte. The 16 KiB budget
applies to the busiest 30 consecutive exchanges per client after admission.
It includes binary commands and replies. It excludes WebSocket framing,
TLS, media and chart transfer. Process CPU and allocation include the test
driver, server and all clients. Gameplay, snapshot creation, rendering and
the hosted network are outside this measurement.

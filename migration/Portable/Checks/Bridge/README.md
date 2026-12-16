# Session integration checks

Run the portable suite from the repository root with the .NET SDK.

```sh
dotnet run -c Release --project migration/Portable -- bridge
dotnet run -c Release --project migration/Portable -- bridge --voyage --frames /tmp/crew
dotnet run -c Release --project migration/Portable -- bridge --sweep
```

Use `--seed` with an unsigned decimal ID to repeat a survey. The quick check creates two independent histories for that seed, continues a copied profile, interrupts creation and admission, damages each file separately and checks the original chart and private seat. It rejects a mismatched installed build ID or revision before receiving a chart or seat. It then connects four guests over loopback, queues simultaneous controls, closes the listener, reopens the saved room and repairs a damaged guest cache from the authority.

`--voyage` sends the shared journey’s commands through two local room clients. The second passenger queues first. The captain’s local exchange advances one tick for the entire crew. At motion checkpoints the test restores a separate expedition and compares the confirmed positions, cargo, lifts, clock, trophy display and crew. At the ship it also closes and reopens the room on either side of departure and after the second bank. A socket departure can drop cargo. Restoring the solver alone preserves the current grip. `--sweep` adds a second generated pair and the wrap from the maximum ID to zero.

`--archive FILE --seed ID` checks a preserved room chart and its adjacent `islands.index` and decimal `.island` files. It verifies both settlements in voyage order, rejects altered bytes and incorrect IDs, restarts an unseeded room from the installed collection and exercises network admission with the original bytes. The test pins the supplied fixture index and repeats admission with a different digest. A first-install trial runs past a checkpoint and starts fresh without ever creating its user directory. None of these operations surveys a replacement. In a packaged game the digest comes from the baked `Labyrinth/Islands` resource.

## Public snapshots

`--frames PREFIX` creates new files named `PREFIX-1.frames` and `PREFIX-4.frames`. Each record is a little-endian uint32 length followed by a public snapshot. With `--voyage` the recorder also exports three 20-second windows.

- `PREFIX-walk.frames` contains the most expensive walk with the captain moving for at least half the window.
- `PREFIX-peak.frames` includes the busiest second of the whole voyage.
- `PREFIX-transfer.frames` covers the last ten seconds of the first voyage and the first ten seconds of the next one.

Supply `--window RUN TICK` to save a matching 20-second segment to `PREFIX-matched.frames`. The streams contain no checkpoint, credentials, account identifiers or private documents. Use a new prefix for each run.

```sh
dotnet run -c Release --project migration/Portable -- room --frames /tmp/crew-walk.frames
dotnet run -c Release --project migration/Portable -- room --frames /tmp/crew-transfer.frames
```

The bridge measures raw view length, changed byte positions and the actual lossless room delta plus one command per tick. It measures the busiest 30 consecutive updates and forces a corrupt baseline immediately before and after island transfer. Both cases must recover the exact snapshot with its original run, tick and acknowledgement. The transfer itself must decode independently. A second branch reopens the banked room over a loopback WebSocket using the captain’s return ticket. The guest loses its baseline on both sides of departure and checks both crew accounts after two real repairs. The room probe adds socket scheduling and measures bidirectional application payload. Both exclude handshake, media and transport framing.

The simulation always resolves a full 30 Hz tick. Remote village motion beyond 6 m from every online sailor is sampled by stable actor ID at 10 Hz. Clients interpolate between confirmed samples over two intervening ticks. The distant coordinates use 1/512 m increments. Angular and phase increments are 1/4096 radian and 1/4096 cycle. Wing phase, the cargo carrier, gameplay animals, crew and interactions stay at 30 Hz. Nearby poses and contacts retain full precision. A village footfall is omitted only outside 48 m of all sailors, where the mix's unobstructed gain drops below 0.005. The solo view keeps every sample.

The chest lid's first moving tick exposes the physical cargo pose to the renderer. Solid lid and rim geometry determine visibility. Until the lid reaches its full travel the expedition keeps the grip free and the village receives no cargo observation. The route checks intermediate frames and restores while the lid is moving.

## Unity boundary

The production entry point loads the baked identity on the game thread. The dedicated process and the explicitly requested headless validation server use the same fixed-step room and Unity contact world. See Unity's [runtime initialization order](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/RuntimeInitializeOnLoadMethodAttribute.html) and [assembly linker guidance](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/scripting/alwayslinkassemblyattribute).

A validation server takes `--serve --listen 127.0.0.1:0 --data-root DIR --seed ID --ready-output READY --stop-file STOP -batchmode -nographics -noaudio`. Supply fresh launcher-owned signal paths outside the data directory. The ready file contains the resolved loopback endpoint. Creating the stop file requests listener shutdown and a final checkpoint before exit. A hosted process uses its private worker configuration.

Portable tests use the survey contact adapter and real C# production modules. They do not verify Unity Physics, player startup, Metal frame times or hosted infrastructure.

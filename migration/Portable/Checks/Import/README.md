# Saved expeditions on the verified chart

Run the portable acceptance check from the repository root.

```sh
dotnet run --project migration/Portable -c Release -- import
dotnet run --project migration/Portable -c Release -- import --v7-survey
```

The second command additionally checks four exact Git blobs in the local
version-seven history. It disables lazy object downloads. Both commands
work on copies of synthetic authority fixtures and use the real production
checkpoint writers, readers and village. The portable contact fixture can
exercise an ownership transition and reservation drift. It cannot establish
Unity Physics clearance, impulse fidelity or frame rate.

The check stages 18 of the 20 inventory cases. Two remain isolated with
their full typed records. The four-seat pre-ship checkpoint predates this
voyage. The last version-seven candidate in local history,
`4dcf0758defbcfd04a8a9e0d5fb3ed42b56c4993`, matches all six perimeter
anchors and all four seat elevations within 0.0011 m of the old half-metre
slope. Its start lies 78 m west and 63 m north of the current landing.
The current seed would bury all three district actors by at least 17.137 m.
No actor is relocated. The other case has a previous seal, victory and
individual honor, with no physical trophy ledger. That historical award
requires separate account evidence. See [the offline handoff](../../Conversion/Import/README.md).

## One more landfall

The separate `third-v1.bin.gz` fixture contains **only** the synthetic
simulation payload. It holds no envelope, real account, return ticket or
installation data. Reproduce from the isolated reference build. Supply the
private directory printed by the first command as `CAPTURE`.

```sh
python3 migration/reference/capture.py voyage
dotnet run --project migration/Portable -c Release -- import --voyage "$CAPTURE"
python3 migration/Portable/Checks/Import/replay.py "$CAPTURE"
```

The optional voyage check reads 27 unmodified checkpoints, including
the moving catch, loaded shortcut, opened coffer, stowing, banking,
disconnect and transfer on the two original landfalls. Two separate
captures gave the same input receipt. It hashes each ordinally sorted
moment name in ASCII with a zero terminator, the four-byte little-endian
length and the SHA-256 of that payload. The full concatenation must hash
to `d7da107ef13eae1d4e9e7690b8f2262781321bee3c74dc65fb3275e950120265`.

The witness reuses the pinned optimized simulation libraries from the
capture. It restores the second paid checkpoint of the [recorded
voyage](../../../reference/voyage-v1.json), issues a legal New with seat
zero's next sequence 27544 and saved yaw, reloads and compares every byte.
The third start has run 2, tick 0, seed 0, two prior displays in order
[7, 12], an empty cradle and no new win. The two receipts are from the
same uninterrupted single-account exercise. Its lifetime tally is supplied
independently. The test first rejects an attempt to infer it from one bit.

The same observer independently restores the original first exit and
replays the public return commands through sequence 12852. It saves once,
then repeats from those identical bytes with just one input changed on
12853. An idle crew member keeps the Tideglass. Dropping it at the market
lets resident 8 claim it on tick 13184 and carry 16 kg on tick 13185.
Neither crew receives a payment. Seed, run, clock and hold stay fixed
across the comparison. The observer verifies the original save and reload,
then pipes the 185523-byte fixture to the portable `import --resident`
check. The production reader restores the same owner and load. Two
independent portable continuations keep that owner through 30 further
ticks. The observer removes its private temporary files after the check.

| Evidence | Pinned identity |
| --- | --- |
| Original source | `4df38544ff5f5e661dcd310b4c503804f9bf8c7c` |
| Second banked payload, 152263 bytes, SHA-256 | `b510cd638539f3eecae742025ef1db763ffa2829d53a15bc8458e247efacfc6f` |
| Third start, 101328 bytes, SHA-256 | `7722da9ac7287ef1df6e6554d795b7be44761570aad78f09128ce24f05d92579` |
| Third start, simulator BLAKE3 | `a183b559637d976d2b1aae032a0ab1115c7b3d4264d277fdf549665284cb6c37` |
| Changed return, simulation SHA-256 | `baff9704298213d1a5dc4a9e4db27c1dfd3e1ee821b2f40136299e5de20846c6` |
| Room with pages 0 and 32, SHA-256 | `205cceaadf8679be19758b3cf4b3103a88c9e69746d1a08f03a6afbe007e2b2f` |

## Room lifecycle

A collection room's LBC1 bytes include its complete LABIDX02 index and
two geometry pages. The room digest binds all 38 IDs, each page size and
SHA-256, settlement data, voyage order and both mounted geometries.
`IslandCatalogue.Contains` checks the two actual pages or the first
page's authenticated directory. A guest needs no local catalogue. Standalone
surveys and individual page reads cannot vouch for a third ID. LABPR001
carries a two-entry index and has only those two members.

The historical draw uses the last seed and the completed run number.
`Next(7, 0)` gives 12 and `Next(12, 1)` gives 0. The first two geometry
pages alone cannot render that third destination. This check imports a
real save **after** the transfer, then verifies the host and guest display
in the newly mounted room. It does not implement a rotating live chart.

For an ordinary collection room the authority should prepare the upcoming
geometry from the same authenticated directory before it accepts New.
Select with the actual completed run and current island. Check the exact
size and SHA-256, retain the survey revision and directory identity and
validate the new ordered pair at the next run's parity. While the current
rule chooses its second page with a fixed run zero, later pairs need a
versioned chart that includes the run and both ordered page IDs. Existing
seeded two-page rooms continue alternating.

Commit the next generation's chart digest, checkpoint, seat reservations,
outstanding claims and displays together. Expose it to guests only after
validation. A guest receives the authority's exact chart and resets the
snapshot baseline before resuming. A missing page, incompatible digest or
interrupted commit leaves the previous complete generation usable.
No fallback draw, local guest lookup or payout belongs on this path.

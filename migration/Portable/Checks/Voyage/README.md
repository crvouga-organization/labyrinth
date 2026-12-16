# Voyage rules and checks

## Mounting a room

Use one `Labyrinth.Simulation.Expedition` for either local play or a hosted room. Supply the ordered islands of the verified chart, its 32-byte SHA-256 digest and fresh adapters on construction or restore. The second island can have a smaller seed than the first. Run zero uses the first island. Each admitted New after a win or wipe advances the run and alternates the island.

```csharp
var contacts = new UnityContacts(world => life.Village.Attach(world));
using var game = saved == null
    ? new Expedition(first, second, contacts, life, chartDigest: digest)
    : Expedition.Restore(saved, first, second, contacts, life, chartDigest: digest);
```

The host supplies `life` and its current `Village`. Construct, query, step, checkpoint and dispose the expedition on Unity's main thread. Keep network and disk work outside it. `UnityContacts()` also works when no village lease is needed. The expedition owns its adapters. The private ECS world stays outside the PlayerLoop. The attachment callback runs after `IVoyageLife.Bind` and returns the lease that the expedition releases before replacing or disposing the world. Restore rebuilds the query world without advancing time. Use a fresh pair of adapters for a replacement and keep the existing session alive until restore succeeds.

- `Join(seat)` starts or reconnects a seat. `Leave` releases held items and platform pressure, preserving participation, inventory and the rider's place on the launch. `Forget` is for an account actually leaving its slot. A dropped connection uses `Leave`.
- At each 30 Hz deadline call `Step(ReadOnlySpan<Command>)` with at most four entries indexed by seat. Missing entries are idle. A room with no connected seats pauses. A wiped party can still request New. Poses and fresh intents enter together. The authority records offers, then rechecks them in seat order. Losing a race cannot silently retarget a command.
- For use prompts call `Hint(seat, out OfferStatus status)`. Opening, Lowering, Packed, SoldOut and TooDear are information without a key binding. `CanDrop`, `CanSleep`, `CanResetWeight` and `CanBuy` query the corresponding rules. The use key and its prompt share the same contact, occlusion and priority decisions.
- `Snapshot()` is a value copy. `Carrier` is the Tideglass holder. Interpret that ID according to `Grip`. `Holder` identifies the sailor pulling the barrel. `Hold` presents up to five seeds oldest first, including the current prize when won. The ship can show the four most recent earlier trophies separately from the cradle.
- Copy `Events` after each operation before calling another mutating operation. Use room, run, tick and sequence as the event identity. `CommandSequence` records the corresponding seat input where available. A New event belongs to tick zero of the new run. One-shot events expire at restore. Store `Checkpoint()` alongside the immutable chart. `PaidMask` records eligible seats at the sole bank edge. The session maps these seats to accounts and persists the checkpoint and claims together, deduplicated by room, run and account. Seat trophies alone do not provide durable account settlement.

## Village and weather

Use the same adapter for these interfaces. `IVoyageLife.Bind` receives null on fresh landfall or the exact village save bytes on restore. Village owns stock, debits and all resident decisions. `IVoyageCounter.AtCounter(buyer, out status)` maps the local village offer. Return false for no offer, true with status None for Buy, or true with the matching exclusion status. Physics adds a sight query. `TryBuy` rechecks the transaction once per admitted use.

`IVoyageCargoObserver` receives a physical observation before village Step. Supply a default observation when the body is inactive. For an active body the visible centre is at `cargo.Y + Harbor.CargoHalfHeight`. After Step the optional `IVoyageResidents` supplies a proposed claimant and the current foot pose of a carrier. The expedition checks actual local reach and sight. An inaccessible grip releases the same body. `IVoyageWeather.At` supplies day length in hours and normalized rain and wind. Include any mutable weather state in the village save so the result at the saved tick is reproducible.

## Measured causes

| Input | Live rule | Check |
| --- | --- | --- |
| Survey heights, trees, house doors, walls, bridge top, hull stations and portal axes | One collision world supplies body motion, reach, bearing and impact. Terrain uses half-metre samples in 12 m tiles. Trunk radius is estimated from height. | A barrier removes use and handoff. The alternate court rotates the sluice, lid pivot and opening by a quarter turn. |
| Upward normal above 0.85 with positive impulse | Deduplicate supporting patches per body and platform. The next step uses the supported kilograms. Both sensing surfaces are fixed, with zero visible depression. | Side brushes and zero reactions contribute zero. Partial and combined loads have different lift. Withdrawing a load lets the gate settle on an obstruction. |
| 90 kg leaf and 18 kg counterweight, 60 kg preload, 12 kg/m spring | The line contributes the sum to inertia and the difference to gravity. A 4 m catch releases the shortcut. | One 72 kg sailor settles near 1 m. A second sailor or a 42 kg stone reaches the catch. The raised shortcut survives unloading and dawn. |
| 36 kg balance and 0.125 m pawl teeth | Food and alarm affect a grazer's motion. A supported animal, a barrel or a far-side lever can raise the 3.5 m sluice. | Neither 20 nor 24 kg works alone. Their combination raises the gate. A call interrupts feeding. A lever stroke retains partial clearance. |
| Measured chest, 16 kg upright Tideglass and ship socket | The player requests a bounded hand target. Contact resolves displacement. A valid stowing grip requires the ship alongside, a cradle reaction, less than 0.14 m horizontal error and less than 0.025 m vertical error. | A held item can be dropped, passed, lost on disconnect, taken locally or recovered from the current. Removing just the socket impulse withholds the entire payout. |
| Local light, sight, sound, travel and contact | Clock warnings precede night and dawn. The hunter must reach a sailor. A downed sailor can be rescued before bleeding out. | A blocked entrance stalls. A missing survivor prevents a false wipe. A dead or absent participant still receives the prize. |

The Unity path uses the [Entities system state](https://docs.unity3d.com/Packages/com.unity.entities@6.7/api/Unity.Entities.SystemBase.CheckedStateRef.html), [immediate world builder](https://docs.unity3d.com/Packages/com.unity.physics@6.7/api/Unity.Physics.Systems.PhysicsWorldBuilder.html), [physics joints](https://docs.unity3d.com/Packages/com.unity.physics@6.7/api/Unity.Physics.PhysicsJoint.html), [simulation context](https://docs.unity3d.com/Packages/com.unity.physics@6.7/api/Unity.Physics.SimulationContext.html), [immediate step](https://docs.unity3d.com/Packages/com.unity.physics@6.7/api/Unity.Physics.Simulation.html) and [collision event normals and details](https://docs.unity3d.com/Packages/com.unity.physics@6.7/api/Unity.Physics.CollisionEvent.html). Each fixed solve has two substeps and twelve solver iterations. All body positions refer to the foot or bottom in metres. Yaw is in radians from +Z toward +X.

## Focused reproduction

Run `dotnet run --project migration/Portable -c Release -- voyage` from the repository root through the shared command registry. The entry point is `Labyrinth.Checks.Program.VoyageChecks`. All steering comes from bounded inputs. The test-only yard supplies measured contact results and a local counter. Its flat bearings, rectangular barriers, clipped free speeds and fixed supply stock omit native friction, rolling, solver error, complex terrain and a running village.

- [Landing](../../../reference/landing-v1.json) drives 551 commands through the expedition. Compare launch phase, boat, tick, clock, look and acknowledgements. On the level test deck the limits are 0.45 m cumulative planar drift and 25 mm vertical error. The recorded sailor's foot is 37.6 mm above the flat test pier at tick 534. Track it separately with a 40 mm bound.
- [Recorded inputs](../../../reference/inputs-v1.ndjson.gz) exercise crew admission and the 27 acknowledgement checkpoints in [voyage observations](../../../reference/voyage-v1.json). The two complete walks use new legal commands on the measured yard. Compare the observed prize state and ordered trophy display on the 7 and 12 pair, then exercise the unsigned maximum and zero in order.
- Flood the yard backwards at 0.25 m with both ways closed and diagonal moves permitted. Count conservative square metres accessible through the main gate alone with grade at most 0.61 m/m. Require 64 bays of 8 m by 8 m. Compare loaded return times from one checkpoint through separate openings and check both body crossings in both directions.
- Corrupt bounds, chart identity, ownership, support and trailing data independently of the checksum. An invalid restore must dispose its own world and preserve the source bytes. The 1 MiB cap includes village data. A checksum detects damage. Trust in the chart and storage belongs to the session.

The command excludes `Simulation/Engine`. Unity compilation, native contact tolerances, distribution of generated sites, real village integration, audio playback, service persistence and device performance require separate runs. In Unity, repeat the contact and timing checks with the generated chart and both adapters attached, including reload while the catch is moving, a rider disconnect and the last step of lowering. Inspect pinned joints and support impulses at the busiest crossing and verify native resource disposal across repeated island changes.

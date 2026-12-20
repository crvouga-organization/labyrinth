# Passing the bridge rail

## What to measure

On the port bridge a person can put a shoulder against the top rail.
A vessel in their hands can strike an end post before either foot reaches
the boards. The banks, deck and crossing date come from the settlement.
Measure in metres along and across that deck, with height above its top.
Use the [existing timber section](../../Assets/Labyrinth/Art/Village.cs)
and the [square beam construction](../../Assets/Labyrinth/Art/District.cs).
The ancient spans elsewhere on the island have their own masonry.

Each edge carries six bays. Post axes sit 84 mm inboard, including at
both ends of the deck. A post is 155 mm square and rises 1.088 m.
Its 184 mm square metal cap runs from 1.06 to 1.14 m. The 130 mm
handrail is centred 986 mm up. Each 81 mm diagonal climbs from 182 to
861 mm over one bay. On a 3.8 m deck the caps leave 3.448 m clear.
Measure the visible faces, including the 92 mm projection past each end.
A ray above a cap or through the opening below the handrail should pass.

A [sailor](../../Assets/Labyrinth/Simulation/Mechanics.cs) has a 310 mm
radius. The [16 kg load](../../Assets/Labyrinth/Contracts/Harbor.cs) has a
300 mm radius and stands 660 mm high. The [hands](../../Assets/Labyrinth/Simulation/Cargo.cs)
aim 890 mm forward and 190 mm to the right. A turn in place can therefore
require 1.211 m from the carrier axis, before allowing for actual movement
and lag. Measure both bodies through the entire step. For clearance expand
the obstacle by the moving section as in [LaValle, section 4.3.2](https://lavalle.pl/planning/node161.html).
Intersect the parameter ranges for all three axes as in
[Pharr, Jakob and Humphreys, section 6.1.2](https://www.pbr-book.org/4ed/Shapes/Basic_Shape_Interface#RayBoundsIntersections).
These are methods. All dimensions above come from the game.

## Ownership and controls

Resolve the timbers from the stored bridge at mount. Share their extents
with the mesh, contacts, sight, sound, reach and walking clearance.
The authority owns the moving bodies, support and grip. A saved overlap
must survive a bind in place. Wait for the affected timber to clear, keep
the rest of the crossing usable and restore contact on the return step.
Use [the quay precedent](quay.md) for transient state and check another
reload after walking out. Preserve the chart, traffic history, deck
height, bank and award rule. Keep the walking proof outside the world.

On the field audit at `300fae7`, seed 0 reached within 1 mm of a post
axis after 32 steps at 1.7025 m/s, still supported on the deck. Turn the
same input along the deck and check uninterrupted travel. On 4 the ordinary
return drove the load 232 mm into the end post at (−180.6762, −377.1932).
Replay the return and check the actual carried vessel, including the turn,
then check the second island and bank. Keep any change to a historical
journey separate from these live checks.

This is rigid joinery. There is no flex, fracture or detailed fastener
contact. A portable survey and offline rendering can check fit. Engine
contact, the live mix and sustained four-player browser performance on
the M5 Air require separate measurements.

## Clearance at the bank

[BridgeRails](../../Assets/Labyrinth/Contracts/BridgeRails.cs) gives each
side seven posts and caps, six handrail lengths and six pitched braces.
Splitting the continuous rail at each post keeps an old overlap local.
Sight and reach use the actual pitched faces. A direct sound path screened
by one or more of those pieces loses 16 percent of the remaining clear
path, the same estimate as a narrow pier timber. There is no extra loss
for a ray hitting both post and cap.

[BridgeContacts](../../Assets/Labyrinth/Simulation/BridgeContacts.cs)
uses the existing deferred solids list at bind and after a reload.
A returning sailor, including an absent seat, or a loose or held glass
can finish leaving the occupied pieces. The next step after clearance
installs them. No pose, ownership or save field changes to admit a post.
Check the rounded foot and the bevel on the 24-sided vessel against the
engine boxes with half a millimetre of contact tolerance. The portable
solver uses upright cylinders. It conservatively bounds the rounded
corners of the pitched members and clips upward travel under a rail.
Residents may step out of an old overlap while their distance from every
touched face increases.

On a new survey, [Travel](../../Assets/Labyrinth/World/Travel.cs)
reserves 1.30 m for freight through each straight and turn. A street
retains its 540 mm bank allowance and checks a 315 mm walking radius
against the wood. Test the final connection and any reduced segment too.
When the closest 1 or 2 m grid row cuts the caps, put that short length
of the row on the surveyed centreline. Measure the new edges, slope
and distance to existing obstacles there. Keep the positions of the
bridge, fields and buildings fixed for that fit. On an issued chart the
[journey check](../../Assets/Labyrinth/Tests/Journey/Shared/Walking.cs)
can leave the old line between two clear waypoints and walk a local
detour with the glass. The historical road and its wear remain in place.

## Checks

Run `./lab check world --epochs --seed 0 --count 20` for the
[contact checks](../../tools/checks/World/BridgeRailChecks.cs), the
21 usable deck lanes in both directions and the two blocked outside
lanes. Keep the bank and terrain checks over the full board width.
Run `./lab check journey --seed 4 --crew 4 --actions --replay --room --overnight`
for two returns. Use `./lab verify --contracts` and
`python3 -B tools/assemblies/check.py` to check ownership.

Against the survey at `82988cc`, 31 islands in 26 pairs retained the
same bare bank and every encoded atlas byte before the town grid.
Ten roads changed. Nine kept the same landing. On 34 the 2 m grid
admitted an earlier fit at the same scale, lengthening the road by
143.49 m. Rejected fits totalled 557 against 558. Independently measured
distances from the route to the nearest timber reached a minimum of
1.304 m for freight and 0.434 m for occupied home-to-work paths.

The offline pose study counted vertices over 1 mm inside the timber.
On the original charts the 32-step press at tick 1121 put 214 of 4,684
sailor vertices inside, the ordinary turn at tick 1140 put 148 inside,
and the return at tick 12027 put 1,083 of 13,392 glass vertices inside.
The same views after contact had zero in all three cases. An earlier
frame before contact was pixel-identical.

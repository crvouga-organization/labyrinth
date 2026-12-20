# Meeting a rooted guardian

On the original hillside return a sailor could put the 16 kg Tideglass
through Orro's temple. On foot the same straight walk took the eye into
the head. The [encounter](guardians.md) already measures the home, fits
a visitor 1.25 m away and preserves an older road. The [skin](guardian-art.md)
already has a root. Earlier drives ignored it.

## What can touch

Keep the fitted site, ground Y, forward, visitor, offer and voice.
On issued island 5 the old road comes within 0.960 m of Orro.
The returning load comes within 0.772 m, with a measured 47 mm to spare
at the closest face. The full 0.64 m reservation would block the load
if made rigid all the way up.

Expand the occupied section by the moving radius, as in
[LaValle on translational obstacles](https://lavalle.pl/planning/node161.html).
Sweep the entire step, including a sideways turn of the glass. At contact
keep the tangential movement as in the
[Box2D character mover](https://box2d.org/documentation/md_character.html).
Use the [actual body drives](../../Assets/Labyrinth/Simulation/Motion.cs)
and the [load](../../Assets/Labyrinth/Simulation/Cargo.cs), including its
lag. The sailor has a 310 mm radius and stands 1.76 m. The load has a
300 mm radius and stands 660 mm. The authority resolves both at 30 Hz.
The home supplies no upward force. Leave the moving shell, feelers,
fingers and fronds expressive, and leave direct hearing, attention,
hands and eye contact available. No joint from a rendered frame drives
physics. These are method references only. All work is local and original.

## The contact at walking height

[GuardianContacts](../../Assets/Labyrinth/Simulation/GuardianContacts.cs)
uses the fitted home and its vertical span. The measured values below
come from 128 near poses each at rest, watching, trading and at the
limits of the rig. The last two columns give the minimum distance
between centres on a level approach, including the moving body.

| Resident | Measured spread | Sailor | Carried glass |
| --- | --- | --- | --- |
| Vey | Root 386 mm, raised mantle 461 mm, hand 483 mm | 850 mm | 790 mm |
| Orro | Rooted haunch 551 mm, head 457 mm, hand 455 mm | 920 mm | 760 mm |

Allow 50 mm beyond the sailor capsule for the moving rig. For Orro
reserve the wider 560 mm base for the glass too when its bottom is
less than 480 mm above his footing. Above this, reserve 460 mm for
the rooted bulk. The sway of the soft upper panels can extend beyond
it. The outermost chest vertex reached 530 mm. Check the actual
turned skin and the vessel, including its narrow shoulders. The
Tideglass mesh reaches 298.2 mm at its widest.

The first inward crossing removes the remaining inward speed. A walker
looks four ticks ahead to settle the leading boot and the hands. The
actual load sweeps one tick at a time, including turns and release.
The ordinary solver supplies ground, vertical speed and support. Check
its resolved horizontal chord too, allowing a quarter millimetre for
rounding. A saved overlap keeps its pose. The next step can increase
the separation or move sideways. Nothing pushes a player out on load.

A new apple placement checks the space between the sailor and the
resting fruit. Taking back an older apple still works. The barrel,
wildlife and village remain under their own rules. The walking test
uses the existing reservation to approach either visitor. The separate
flood through the stone still ignores the occupants.

## Controls

Run `./lab check world --epochs --guardians --seed 0 --count 20` for the
[visits](../../tools/checks/Journey/GuardianWalk.cs) and
[turns](../../tools/checks/Journey/GuardianContactChecks.cs). Use
`./lab check presentation --guardian-survey 0 20` for the posed skins.
The [Editor case](../../Assets/Labyrinth/Tests/Journey/GuardianVisitTests.cs)
uses the same approaches with Unity contacts.

On the archived `0d37dcf` pair 11 and 12, walk from the two prompts at
pitch −0.34 radians. Use yaw 0.141894 on the hill and −1.570796 in the
gallery. Keep the glass in hand on the return. Replay the original
inputs and reloads. Pair the near guardian, sailor, sleeves and vessel
triangles at the tick and halfway between ticks. With the contact rule
disabled the four direct walks gave 91 intersections in 844 crew
poses and 352 in 424 vessel poses. With the rule in place both counts
were zero. Six full circuits and four rear approaches, including backing
against the gallery wall, also cleared. The narrowest observed vessel
gap in the circuits was 36.8 mm.

These are offline measurements. Keep the loose glass separate in the
review. On Orro's slope, using it from too far uphill asks a question
on both revisions. Stepping round the downhill handle allows a lift.
The portable solver can still let a shin enter the loose glass if the
sailor walks straight into it.

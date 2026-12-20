# Reading the waterworks from the floor

The first clue should be a physical one. From the back of the ballast a sailor
can see the length of its shoes, where their polish stops, the breadth left on
the bearing for another load and where the lifting lines take the weight. A
second sailor can stand in that space. At the next bearing a loose cask or a
grazing animal changes the load. A cable going back down is useful information.
Keep both the failure and the view through the grille.

## Principles

* [USACE, Mechanical and Electrical Design for Civil Works Structures,
  chapter 9](https://www.publications.usace.army.mil/Portals/76/Publications/EngineerManuals/EM%201110-2-2610_FINAL_18Mar2025.pdf#page=256)
  describes overhead hoists, two lifting points, reeving and counterbalance.
  A hanging shutter needs a path from the bottom tie through the hoist into
  **both** banks. Locate each bearing on its surviving jamb. Clear the full
  moving section, even at the upper stop. A running rope must meet the sheave
  tangentially. The free lengths and the wound length must sum to a constant.
* [Zhang, Finger and Behrens, Introduction to Mechanisms, §8.1](https://www.cs.cmu.edu/~rapidproto/mechanisms/chpt8.html)
  distinguishes a driving pawl on a lever from the catch that prevents retreat.
  The handle can return while the gate stays up. One pump need not lift one
  tooth. Expedition resolves the impulse, obstruction and one-way stop.
* [Bureau of Reclamation, Water Measurement Manual, §9.14](https://www.usbr.gov/tsc/techreferences/mands/wmm/chap09_14.html)
  relates flow to a real opening and the water levels on either side. A dry
  opening beside a cistern supplies no evidence of a jet. Keep a measured
  pool separate from the shutter. [Dorsey, Pedersen and Hanrahan](https://graphics.stanford.edu/papers/flow/)
  trace washes and stains to water transport. Use the local ground and
  moisture for damp feet and the actual swept surfaces for rub marks.
* [Van den Doel, Kry and Pai, FoleyAutomatic](https://www.cs.ubc.ca/labs/lci/papers/docs2001/van-foleyautomatic.pdf#page=3)
  ties sliding sounds to relative speed and impacts to discrete contact.
  Separate movement, changes of support and the return stroke. Preserve
  screening, stereo position and travel to the listener through the game mix.

These sources inform the methods. All geometry and sounds use original game
recipes. No external models, recordings, drawings or code enter the player.

## Ownership and controls

Start from `3cbafb3`. The chart supplies `Works`, each portal's floor in
metres, outward direction and half span, fitted walls and the sampled ground
and water. `GateSize` supplies the section. `Foundations` owns the runner,
pan, plate, cask and ballast dimensions. Unity Physics fixes the bearing tops
at 12 mm above the foundation. Their footprints do not move when loaded.
The 10 mm side clearance and both lands on each jamb must survive every lift.

`Expedition` owns kilogram loads, guide motion, the lock catch, shortcut
release, lever, 125 mm stop increments and persistence. The room publishes
four clear lifts in metres, body poses and ordered contacts. The view does
not receive the stop or an event subtype for every knock. Never announce a
catch from an apparent height, move a load to suit the art, or replay an
impact after admission. Keep the return handle tied to its own contact.

1. At fixed chart, light and eye, change one lift. Its own running parts
   follow through stall and reversal. Check line length, winding sign, the
   lands, top clearance and the stationary bearing. A second shutter and
   both floors must stay fixed.
2. Keep the same place and change the load. Compare ballast alone with a
   supported sailor and ballast, then two sailors. Compare cask and grazer,
   removal before the catch, a blocked descent and an interrupted return.
   Test both sides of a checkpoint. Keep the unsuccessful attempt.
3. Move a strike away from this lever, repeat a snapshot, rewind, stall,
   then advance a different leaf. Measure which response survives and where.
   Dry and wet ground must leave the drive and clear span unchanged.
4. Review the installed fitted parts from 1.60 m on consecutive and unfamiliar
   islands. Preserve paired views, support failures, timing, triangle counts
   and sound measurements. An offline software render and a synthetic mix
   cannot establish Unity contact, a live listening result or Metal frame time.

## What moves

* Each raised leaf hangs on a moving sheave at either end of its lower tie.
  The standing side ends at a fixed shoe. Raising the leaf by a metre
  shortens each fall by a metre and winds two metres on each 205 mm radius
  drum. The longest stroke winds 7.76 turns of 58 mm line between flanges
  454 mm apart. A post takes the bearing down through the eroded crest when a wall
  is low. A high wall takes the shaft in a socket. A change of lift rotates
  the shaft and sheaves and shortens the four straight falls. All meshes
  and indices stay fixed after fitting. The wound coils, reduction gear and
  counterweight travel inside the works are implicit.
* The weighing decks stay at their actual support heights. Cross ties stop
  at the pan. Two polished rails continue only as far as the fore ends of
  the sliding shoes can reach. The grip, open stock, stone and skids share
  the original 1.12 m square envelope. The 42 kg assembly and the loose
  cask keep their own body poses. The square ballast starts at zero yaw.
  Align its shoes with the guide and retain any measured turn from rest.
  The cask has no such constraint.
* From each scale, a low inspection cover follows the ground to the closer
  cheek. Cut a cover again where it would bridge the half-metre ground
  triangles, including their diagonals. Even the elbow must stay below the
  12 mm lip. Each cover is drawn 58 mm inside the nominal 0.65 m jamb face,
  so its last strip tucks under the foot of the stone. Intersect every cover
  triangle with the wall triangles of the finished district. Each crossing
  must lie in that final run, within the 0.38 m band and below the lip, and
  none may be coplanar. On A7 islands 7 and 8 there were 28 and 29 such
  crossings, all 0 to 24 mm behind the rod end, at most 8.1 mm above the bed
  and 190 mm from its axis. The crank beds are our own sleepers and are not
  masonry. On the return side, a crank pin works in a slotted yoke. The
  drawbar follows its horizontal throw to the buried linkage. The check
  inside the jamb can hold while the grip recovers. A separate roller
  follows the smooth edge of the moving rack at four tooth pitches per turn.
  It can roll either way without implying the pawl has engaged.
* On the lock, a wheel faces the pan. The other faces the loaded approach
  to the shortcut. Their opposed keys pass the vertical every half turn.
  Use **shortcut displacement** at both ends, even if the main gate has
  already stopped. An unopened shortcut, unchanged displacement or a
  corrected snapshot must give no new knock. Sound each end at its own
  pin through the ordinary distance, delay and screening model.
* The return line is a concealed one-to-one drive. The test for room uses
  a drop inside each jamb and a straight buried run, independent of the
  turns taken by a sailor. Sample the ground at most 120 mm apart along
  the chord and 300 mm either side. Keep the horizontal run 1.5 m below
  its lowest sample. The 29 sites needed 38.25 to 136.54 m including the
  drops. This tests room for a conduit. It adds no tunnel to the chart
  and models neither stretch nor friction.
* The [masonry owner](stone-finish.md) fits the fixed sockets against
  the shared bearing locations. Issued islands without an atlas have
  solid arch rings. On the 38 pinned pages the face at every transfer
  axle was 1.047 m from the gate plane. A wheel against the 550 mm seat
  would turn inside stone. Omit the exposed wheels, their extra knocks
  and the exposed follower there. Keep the hoist, rack, pump and controls.

## Water and sound

The local moisture of each fitting drives oxidation and damp grain.
Exposed water at the portal determines the immersion line on the closed
leaf. It travels up with the timber. Only crossing that surface adds
a water strike. The 116 measured portal centres in the stock survey were
dry. Neither their lift nor the presence of a nearby basin implies a
change of water level, current or discharge.

Pressure changes excite the support at its measured elevation. A moving
ballast loads the runner at first motion and releases each sleeper as its
trailing edge crosses. Walking on a bearing uses timber footfalls. The
gate responds to ordered contacts at its own site and to measured turns.
A pair of simultaneous contacts can excite both body and iron. This is
a timbre choice, independent of which internal stop produced the contact.

## What the person at the plate can see

When a foot, a grazer or a cask first loads the plate, the shutter can
be completely outside the view. Use the return from the sluice rack to
draw a pair of irons under the fixed straps. The 4 to 1 reduction is a
design choice inside the covered linkage. A 3.5 m lift draws the irons
875 mm toward its shoe. Neither the load in kilograms nor an assumed
opening time drives them. The reduction and the rods below the bed remain
implicit. The guides, contact faces and polished shoulders are exposed.

Check the entire sweep against the fixed timber, guide lands, keepers
and shoe. The 12 mm lip and the deck carrying the load must stay fixed.
Keep the contact sound when lift is still zero. Compare the real stroke
with only the irons held at rest in the same views. Include first contact,
opening, a stop, withdrawal and return. Record when both the plate and
shutter leave the frame, including a foot crossing and the view after a
turn from that same spot. Keep the three sightlines through the screen.

## Repeating the checks

Use `./lab verify --portable` to test the level runner and crank bed
together under 300 triangles. Measure the three linkage covers separately
against the actual fitted ground. Sweep the centre and shoulders every
25 mm from each bed into the first 40 mm of each jamb. Record the
exposed length on the slope, excluding the sockets and the crank base.

Run `./lab check presentation` for section bounds, lands, winding,
roller and wheel clearance, pressure beds, shoe crossings and audio
controls. Include strokes of 4.5, 5.25 and 6 m from the front and both
sides. Run `./lab check voyage` for pressure, blocked motion and pawl
behaviour. Run `./lab check journey --seed 7 --actions --replay --overnight`
for the return through the real openings after reload. Use
`./lab check world --epochs --stone-art --seed 0 --count 20` for the
installed masonry and its budget.

The separate offline study on charts from `3cbafb3` used pairs starting at 0, 2, …, 18, 32, 93,
6782483109434319486, 14170590416281665770 and 18446744073709551615.
The final successor wraps to 0. The 30 journeys covered 29 islands.
They used survey contacts and the ordinary journey inputs. Loaded savings
ran from 4.73 s on 93 to 108.77 s on 3. This presentation change leaves
the shorter route and the weak saving on 93 to the site owner.

From the recorded eye at all 116 half-turn strikes, 25 samples across
the local wheel cleared the fixed masonry and the moving fittings.
The projected diameter at 960 × 540 ranged from 55.6 to 103.2 pixels.
No strike gave a direct view through masonry to the remote grille.
The return wheel was outside the recorded view in 8 of 29 samples near
7 m on the loaded approach. A ray check does not include a player's
hands, crew or attention.

For the paired sound control on 6 and 7, remove only the four nearby
bearing strikes on each island. Keep the same snapshots, far wheel,
weather, music, listener and gain. At 48 kHz the first differences were
within three sample frames of the predicted arrivals. Over the first
150 ms of each strike, the RMS of the difference between mixes exceeded
the RMS of the control by 11.7 to 15.4 dB. These are software mix results
before the browser, loudspeakers and room.

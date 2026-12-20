# From wheel to mill

## Evidence and plan

The [Clodock Mill survey, p. 35](https://catalogue.millsarchive.org/uploads/r/mills-archive-2/a/0/8/a086fa42c6ca2cb25b4b1a96180b34016587162e6f0075cc5c589b6e03e4197c/CM1_Survey.pdf#page=35)
records an oak wheel shaft with metal journals turning in brass half shells.
The housings bear on timber sleepers, with a separate seat for the inner
bearing. At [Michaelchurch Mill](https://www.ewyaslacy.org.uk/-/Research-Paper-The-life-and-times-of-Michaelchurch-Mill/1241-2007/rs_ewy_400)
decayed supports let the axle fall out of line. Restorers rebuilt the frames
and levelled both bearings. The [Simpsonville Mill survey, p. 4](https://tile.loc.gov/storage-services/master/pnp/habshaer/md/md1300/md1338/data/md1338data.pdf#page=4)
describes a dedicated opening in the wall at the horizontal drive.
These are construction principles. The game dimensions below come from
the fitted wheel, room and player clearances. No source assets are used.

Begin at `aec70a6`. The seed 3 field study at tick 3962 found 45 of 5,211
fitted points on the grain worker inside the wooden shaft. The worker's
route could clear the wheel and still pass through the drive. The wall
opening and final support depended on who lived inside. Check the glass
and jamb on 45 and 47, and the unsupported end in the vacant mill on 19.

* Resolve one horizontal run from the surveyed wheel centre, axle elevation
  and half span to the near face of the mill. Start the timber 0.265 m beyond
  the half span. Protect its 0.143 m radius, the 0.241 m sleeve and a floor
  bearing even when the miller leaves. Keep the wheel phase and paddle
  contacts with the water under their existing owners.
* Trace the measured pieces through district fitting, resident and freight
  routes, visitor paths and both movement providers. Allow occupants saved
  inside a newly introduced solid to leave. Preserve chart and save bytes.
* Move the mill wall on one survey and check that length and clearance
  change together while the wheel, water and timing stay fixed. Check
  both banks, corner sweeps, the first and last supports, a blocked crossing
  and checkpoint recovery. Compare consecutive seeds 0–19 and regressions
  45, 47, 56 and 85. Replay ordinary work and inspect fitted bodies and
  matching offscreen views. Keep failures visible.

This is a spatial model. It does not compute shaft stresses, bearing wear
or gearing loads.

## Fit and use

`MillShaft` reads the mill plot and `MillDrive` in the port frame. The
outside measurement is available before leases. The town compiler checks
the bedding and water under each section separately, including the step
out to the sleeve. The shoulders and the last leg from the street grid
reserve the run for freight and people. Verges, standing sites and the
visitor's approach use the same geometry. No chart field is added.

At mount, the occupied floor comes from the lease. For a vacant house the
higher of the doorway and its two jambs sets the sill again. When there
is at least 0.493 m to the axle and room clear of the door and bed, the
inboard journal is 0.622 m from the wall. Its sleepers, braces and cap
occupy 0.155–0.815 m inside the room, 0.36 m either side of the spindle,
from the boards to 0.212 m above the axle. The sleeve reaches 0.102 m
outside the wall and 0.199 m inside. In a low older mill the timber and
sleeve bed 0.050 m into the wall, past the recessed lime face. Where a
doorway occupies the proposed opening the shaft stops at the wheel.

The wheel, journal and timber turn together on the existing paddle clock.
The brass bushings, iron shoes, posts and inside pedestal stay fixed. A
splash still comes from the blade entering the water. The model adds no
independent motor, sound clock or force to the water.

For other sounds the direct ray can meet the wheel, the timber, the sleeve
or the bearing. The main thread estimates partial screening as the width
of that fitting across a two-metre span. The open wheel uses the width of
a bearing. Only the widest crossed piece counts, even where the spindle
and sleeve overlap. The wheel's own paddle remains audible on either side.
This is a mixing approximation. It does not affect hearing or movement.

For collision the swept wheel and frames share a conservative box down to
the lowest of the six measured post beds or the lowest blade. The timber,
sleeve and pedestal have separate boxes. One millimetre of the timber box
seats inside each larger fitting to close the joint after rounding to
single precision. The boxes reserve the corners around round sections.
Walkers reserve the plan at all heights. The wildlife fitter indexes the
same blocks with their undersides so deep swimmers can pass below them.
Sight and the portable visitor and cargo solver use finite vertical bounds.
Unity uses fixed box colliders. A saved body holds off each overlapping
piece until the sailor and the load both clear it. The portable solver
uses square pads, Unity the existing round bodies. A resident caught by a
retrofit can walk outwards. The departure exception applies only to a walk.
A stationary test or a sight line still meets the fitting. No step moves
the actor to a repaired position.

## Checks

Run `./lab world --epochs --seed 0 --count 20` and repeat with individual
seeds 45, 47, 56 and 85. The fixture moves one wall by 0.75 m, verifies the
new timber and unchanged paddle timing, measures the turning mesh, both
posts and final bearing, and sweeps the freight lane. It checks high,
low and crossing rays, sound through the joint and past the paddle,
approach from both sides, an occupied bind,
departure and rebind with the remaining load. Add `--day` to include the
village watch, interruption and replay.

Run `./lab check presentation` for the paired food trail. Move the wheel
away from the mill until the longer shaft cuts the ant trail. The wheel
itself stays clear. The route to the meal must stop at an obstacle and
the route to the water must still reach its source at the same distance.

## Field checks

On the same 24 archived charts from `1854e89`, the original drive had
167 resident ticks inside the spindle across 11 inhabited villages. The
revised routes had none across 701,448 ticks. All 361 residents reached
bed. The posed seed 3 worker at tick 3962 went from 45 fitted vertices
inside the wood to zero. Loading a pre-change checkpoint at that tick
kept the old position. The worker walked clear by 3993, delivered 6 kg
of grain at 4719 and replayed through dawn. In a separate trip, blocking
the aisle delayed the same delivery from 4267 to 4307. The reload at
4085 reproduced the delay.

Use `./lab check life --index content/islands/*/islands.index` for the
bundled village days. A separate fit of the 38 bundled pages gave 20
full seats and 18 wall sockets. The low pages keep their original chart
elevations. These checks use the portable solver and offline meshes.
Unity contacts, a live mix and frame times need a player review.

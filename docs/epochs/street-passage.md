# Passing a resident with the Tideglass

A fisher can stop to greet a visitor. Both still need somewhere to stand.
A close conversation, a passing step and a collision have different causes.

## What ran before the change

I replayed the five issued pairs of field audit 04 on `28bb239` with the
portable contact provider. All seven selected approaches put the dressed
resident inside the crew capsule. These are deliberately close approaches,
not a frequency estimate. The eye came within 12.063 mm of fisher 2 on
15587664135290971499 at tick 656. Stopping late left 47 samples inside
the 35 mm near distance. Stopping earlier to take the job at 650 left
160.65 mm from the dressed surface to the capsule. The return through the
same quay put the glass through the resident for six ticks. At the other
quay, on 11172679425889040982, the glass crossed worker 13 for seven ticks
starting at 14076. A deliberate drop followed by a report paid the two
job credits on each return. Neither report banked the cargo.

The earlier M5 room chart on 7 has digest
`bf64eb68dca7736ee1128ce69233899c10f881a2a2d19a432432aeb910747537`.
Replaying the recorded counter walk through 850 with two cold mounts on
the portable authority reproduced the guest rows byte for byte. At 797
the centres of the captain and resident 5 were 240.57 mm apart. The
independent portable survey for that revision has different bytes.

## Owners and units

* The chart supplies doors, floors, bearings, workplaces, occupations and
  outbound trails. The village mounts the available homes in roster order.
  Abandoned ports have no such roster. A resident retains a home, work,
  hunger, load, memory, route bends, pace and a supported pose across
  checkpoints. A blocked visitor cannot change a lease or a job location.
* At 30 Hz the crew admits each fresh, valid command in seat order.
  The voyage resolves actions before movement. A sailor has a 310 mm
  footprint radius and 1.76 m height. The 16 kg Tideglass has a 300 mm
  radius and a 660 mm height. It is an independent solved body even in
  hand. Its position can lag or turn around the carrier. The observed
  cargo height in Life is the centre, in Simulation it is the bottom.
* The portable and Unity providers solve the voyage bodies.
  Unity's village attachment publishes data components without rigid
  body colliders. The village receives the resolved crew and glass
  **after** that solve. Walking residents budget 265 mm for a shoulder
  and 50 mm more for a basket, divide closing space with other walkers,
  and test each step on the ground. That old check covered neither
  movement into a stationary worker nor the glass.
* Test the requested and resolved displacement against the same occupied
  poses on both providers. Let a tangential or separating step out of an
  old overlap. Do not move an idle visitor, reinterpret an old save, count
  the resident as footing, or widen any reach. Keep the checks on animals
  and guardians, and limit the solved segment only along its length.
* Give way locally only where the resident can sense the approach and
  stand on a safe route. A step consumes time. Reuse the ordinary gait,
  pressure, weather, footfall and distance observations. Leave the
  destination, work owed, accounting and ownership with their current
  systems. A failed pass or a late delivery is evidence.

## Leaving a shared room

Two beds can empty into the same turn behind a door. When the turn is
blocked, a walker within 1.1 m checks for a visible housemate leaving
through that turn. The nearer person passes first. Equal distances favour
the lower resident number. The other stops clear or backs up along the
bed leg, checking both directions against the room and the retreat against
the people present. Allow their two shoulder widths, baskets, 60 mm of
passing room and another shoulder at the bend. Save the waiting point
between two copies of the turn just as at a busy doorway. Each footstep,
pause, sound and new position comes from the ordinary walk.

Run `./lab check life --families 1` to observe the first delayed pair,
reload them during the wait and follow their movement and events until
both are outdoors. On a fresh survey of 1 a farmer and a relative used
to stay 590 mm apart at this bend until the end of the day. Choose
the next step from current positions so a pair in an older save can
also leave. No bed, job, wake time or save field changes.

## Methods and checks

[Reynolds on local steering](https://www.red3d.com/cwr/steer/gdc99/)
separates the destination, the choice of a passing side and the supported
stride. [Reciprocal collision avoidance](https://gamma-web.iacs.umd.edu/ORCA/)
explains sharing the closing margin between two walkers. Here the crew
moves first. Once it has stopped, a worker cannot assume the player
will supply half a future correction. [Box2D's time of impact discussion](https://box2d.org/documentation/md_collision.html)
explains why two clear ends of a chord do not prove a clear turn.
These are method references. No code, art or libraries were imported.

Hold the chart and starting checkpoint fixed. Change one approach to
a halt, a side step or a conversation. Measure both axes, vertical overlap,
the closest point on each chord, work, delays and the actual item. Replay
from before and inside contact. Keep a distant worker and the unearned
balance fixed. Repeat with another sailor, a solid edge, an occupied
doorway, a quiet market and after dusk. Repeat the complete expeditions
with the normal input driver and check the fee separately from the display
and the one payout at each cradle. A dressed mesh study can reveal a cut
which a root distance misses. It cannot establish the live player cost,
the physical mix or artistic acceptance.

## What the focused checks hold

* `tools/checks/Journey/ResidentContactChecks.cs` tests the footprint slide
  as a pure function of two radii: a clear step passes unchanged, a turn does
  not cut the corner, an old overlap can be left along either tangent and
  never deepened, and an invalid observation (identity, seat, non-finite
  pressure) is refused.
* `Tests/Journey/Shared/ResidentVisit.cs` is called once from
  [the market walk](../../tools/checks/Journey/MarketWalk.cs) after the
  crew lands, and from `ResidentVisitTests` on the Unity solver. On a fork
  it walks to two metres from the nearest worker it can meet and presses
  straight in for six seconds, reloading in the middle. Meanwhile an idle
  fork of the same checkpoint is the control. It asks that the dressed
  footprint is never entered by more than 6 mm, that no resident moves
  more than 120 mm in a step, that the purse is untouched, and that
  every resident farther than the press can reach is byte-identical in both
  forks. A worker behind a counter is skipped, not passed.
* The shared driver now waits as a player would. If no progress is made for
  a second inside a resident's reach it stands still for two seconds, then
  backs a stride along the way it came and presses again. Time spent
  within reach does not spend the walking allowance, and a minute of it is a
  failed approach. The portable journey reports the total as ticks waited.
* The market-call life check measured the return of a startled worker
  against where it stood before it was called. A visitor's footprint keeps
  workers a body's width away rather than a shoulder's, so a worker still
  settling into its stall when called ends up farther along. The limit is
  now a quarter of a metre, still well short of home.

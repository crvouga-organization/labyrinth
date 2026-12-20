# What the landing can offer

## From production to the counter

A catch has to reach a buyer in usable condition. The [FAO guide to landing
and marketing facilities](https://www.fao.org/4/T0388E/T0388E03.htm)
treats access, throughput and the people handling the catch as connected
decisions. [Kimani's account of small fisheries](https://www.fao.org/flw-in-fish-value-chains/resources/articles/detail/improved-post-harvest-practices-for-fish-loss-and-waste-reduction/en)
explains why a fisher might dry a catch before sending it inland. Use a
preserved ration for the walk. Let someone who can bring in a shaft or
hide affect the cost of fitting out a traveller. When the houses empty,
a calling boat can still carry provisions and lend equipment.

The settlement has already budgeted household demand, local yield,
shortfalls and imports in seasonal sacks. Keep its seller, counter, coin
price and opening number of packs. Trace each occupied address through
the resident's workshop to the resource cell that paid for that job.
A vacated workshop has no hands. A sailor and a fisher may share a work
schedule without landing the same goods. Read timber, fish, game, safety
and crop cover as fractions of 255 at geographic cells 4 m apart. They
describe opportunity. Counting them again as fresh deliveries would
double the supply. Shelf life, hiring rates and the seconds of loaded
walking supported by a pack are game assumptions.

## The terms of a sale

The mounted ledger pairs each resident with their workshop. Measure the
strongest working fishery and kitchen plot once each, even when several
workers share them. A working mill with cultivated farmland can send
flatbread. A fishery supplies dried fish when there is no flour or when
its measured capacity at least matches the kitchen plot's cover.
Otherwise a port without either source falls back on ship's biscuit.
The boat at a deserted landing has only its opening cargo.

One completed market delivery of the matching fish or meal can refill
one empty space. Move one kilogram from the kitchen's store to the shelf
and leave at least one kilogram for residents. Keep the full shipment in
the delivery record. A missed appointment keeps its parcel on the carrier.
No passage of time alone refills a shelf. One purchase buys 120 seconds
of motion with the Tideglass. Before the ground and weather modifiers,
the carrier's pace rises from 3.45 to 3.88 metres per second. Standing
still and travelling empty leave those seconds available.

Hire starts at three coins for a spear or one for wraps, plus half the
food price rounded down. A forester with surviving wood saves a coin on a
shaft. The port covers that same coin on a protection job. A hunter with
game and a hare, deer, goat or boar colony saves a coin on hides, down to
a minimum charge of one. Gear draws credit before coins. Wraps halve
footfall gain on the same stride. Select the spear and face the cat
within thrust range to use it. All gear stays with this expedition.

## Why ask the crew

[Doran and Parberry](https://ianparberry.com/pubs/pcg2011.pdf) separate a
resident's motivation from the actions that meet it. Start with a named
need at this port. Check the road, the condition of the old entrance,
the workers still here and the hazards that face them. Give a player
a concrete thing to try, a reason to return and the fee before accepting.
Leave a way to help a threatened worker without killing an animal.
Losing track of the only apple or a crewmate must leave a route to a
conclusion. Use ordinary landmarks and contacts. No marker, itinerary,
trigger or quest clock should know where a player will walk.

Keep the request stable for the landfall. Life owns the remaining packs
and the availability of a speaker. The expedition checks reach, sight,
hands, physical proof, equipment, purse and capped credit. A player must
ask and return in person to collect a fee, once. A report cannot bank
the Tideglass. The room carries the confirmed offer and account state.
A returning sailor can read the balance even when there is no evidence
of a fresh payment. Preserve the terms on charts without a town survey.

The survey records the condition at the old gate. A sound entrance
calls for a test of the weight lock. Debris or fracture leaves a salvage
request at the counter, including in an empty port. Two local needs
can take precedence at an occupied salvage port.

- A road midpoint with predator pressure of at least 64 and safety below
  224 on the 255 scale earns priority for protection. The risk comes
  from the survey. The actual cat lives beyond the lock at the works.
- Otherwise a working kitchen plot with positive cover below 170 calls
  for a seed sample. The two-thirds threshold and the road cutoffs are
  tuning assumptions.

Every job requires the lock to catch. Salvagers also need the released
barrel resting on the plate with the sluice fully raised. A gardener
can inspect the real pen apple in any slot and leaves it with the sailor.
Protection requires the cat to be unable to hunt again. For all three,
securing the full 3.5 metre opening at the far lever lets workers enter
on their own and settles the request without an apple, a weapon or a
second player. A lower tooth alone is insufficient. These are proofs at
handover. Later movement of a barrel or apple leaves the paid report intact.
The job pays up to two credit within a balance of nine. Equipment and
work remain available when food sells out.

## Falsifiable checks

Run `./lab check world --epochs --market --seed 0 --count 24`. Hold the
history fixed and remove access to one local input. Check the affected
offer, the unchanged food count and an independent geographic fact.
Compare an accepted offer with the same input behind an obstruction.
Check the counter with no resident, depleted shelves, insufficient coin,
the last available pack and a competing buyer. Reload before and after a
report, replay the command, then try again. Verify the room's words and
contact events against the authority, including the absence of a receipt
on reconnect. Repeat the two-island job and bank separately with
`./lab check journey --seed 7 --actions --replay --overnight --crew 4 --room`. Portable
contacts and text checks leave the rendered walk and audible mix for
the packaged browser review.

## Portable observations

On the `b80cf2f` survey, consecutive seeds 0 through 23 gave 12 shops,
10 travelling merchants and two trading boats. Nineteen ports replenished
flatbread and three replenished dried fish within the first five minutes.
At both deserted landings, 19 and 20, the boats still had three of
their four packs after 30 seconds. On three of the 38 previously issued
islands the shop test initially placed the buyer on the seabed. Using
the supporting planks at the counter brought all three sales into reach.

Seed 1 opened with 27 packs of fish. Removing wood at the working
forester's source alone raised spear hire from three to four. Removing
game at the hunter's source instead raised wraps from one to two. Food
and the seed request stayed put in both comparisons. At tick 3,107 the
fisher delivered four kilograms, leaving three in the kitchen after the
shelf refilled. Starting dusk just before the handover kept all four
kilograms with the carrier and left the shelf short.

On 32, routing the timber haul around the working grove in `679cd2c`
left a source for shafts. Comparing `b0608b1` with `f45a46a`, retained
stems rose from 1,282 to 1,283 and the actual spear hire fell from three
coins to two. Both walks saw the same 395,088 m² catchment, 23 occupied
addresses, 29 flatbread packs, one-coin wraps and a salvage order. The
first meal delivery arrived 42 ticks earlier on the second walk.

Fourteen walks returned salvage reports, eight protected a passage and
two brought a sample. Each earned two credit with the hold still empty.
No gate in this batch was intact enough to ask only for access. The
control changes the gate record on each survey to exercise that choice.
A separate portable check cleared the fracture at the entrance on 1
and 19 (160 and 146 respectively, with no debris) and linked each order
to the ancient gate. Land, workers, opening stock and staple stayed
fixed. Those two walks needed only the weight lock and a return to
port. The shop and the boat each paid once across six reloads.

The longer walk on 1 and 13 kept the sample, paid for food with coins,
rested at the landing and went back in through the shortcut. Each sailor
used the barrel alone while a crewmate was away. The two accounts held
two and zero credit on reaching the cradle, then five and three after
stowing, reconnecting and sailing on to 2 and 14 respectively. Replaying
the same departure left one trophy and a fresh order at the next port.

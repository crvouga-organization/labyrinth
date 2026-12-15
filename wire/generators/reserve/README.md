# Finding room for a labyrinth

Every island needs space for the player's adventure before a town bids for
its shore. The natural survey tests high ground first. A landing and its
fishing village can claim only a site with an open approach and a real gap
to those uplands. A broken survey rejects its original world ID. The
registry never fills a failed slot by borrowing a different island.

## What the compiler measures

The inlet and this workshop share the same dry-ground test in
[`bays.rs`](../inlet/bays.rs). The retained component joins the heart
to accessible uplands by face-sharing eight-metre bays. A bay must have
35 cm of freeboard, no river crossing and grades at most 48% along the
survey axes. At least 1,200 bays give 76,800 m² of connected potential
land. The planning allowance leaves 6.4 m through a single bay after
reserving space for masonry. The actual installed walls, doorways, moving
loads and player collisions have separate checks in `sim`.

1. Measure travel effort from the heart on that graph. Include climbs
   during a loaded return. Band the costs into five irregular regions,
   with the most remote ground in band one. Saddles and eroded valleys
   change the bands. The boundaries describe capacity for future rings.
2. Evaluate chains of continuous districts from the heart outward.
   Dynamic programming moves each boundary up to eight percentiles of
   effort in two-point steps. Keep each band between 12% and 28% of
   connected land. Prefer balanced allocations with most of their land
   in connected districts and well-separated crossings. Count junctions,
   two-sweep walking depth, vertical range and nonoverlapping clear court
   footprints. A working court takes a three-by-three footprint for a
   pressure pan, rolling load and turning room. Require two footprints,
   substantial branches and a pair of cuts at least 24 m apart to the
   same selected adjoining district. Isolated rubble and thin corridors add no
   court capacity.
3. Choose the gate apron and pressure court together where the natural
   terrain can support them. From the prospective town exit, flood over
   natural land with space for the cart and both shoulders. Reject travel
   through the reserved interior, grades over 48% or cross-slopes over 55%.
   Test the approach in each supported direction. Retain the entrance
   normal and a recess in the stone, so a path wrapping around the coast
   can approach from the side. The tracks workshop rechecks the approach
   at walking scale on the finished land.
4. Starting at the intake, grow a connected upper district to each
   feasible pressure sill. Keep turning and loading room downstream.
   Disconnected pockets cannot stand in for a second outlet. Prefer
   shallow cuts, elevation change and lateral separation. Recheck access
   after cutting the entrance recess. The gameplay compiler selects the
   second opening against the actual corridors. Only the side of the
   mechanism and the planning band survive per bay. No solved route ships.
5. Erode the free ground by successive rows including diagonal corners.
   Check which widths can still connect both sites and the heart. Report
   the narrowest of these two widest paths. This is space available to
   build on. The operational width of a moving door must be measured
   again in the game.

The checks use ideas from [Harabor and Botea on clearance for differently
sized travellers](https://www.harabor.net/data/papers/harabor-botea-cig08.pdf)
and [Dormans on the distinction between actions and spaces in adventure
games](https://pcgworkshop.com/archive/dormans2010adventures.pdf).
Here the traffic is two-way. A player and the cargo must be able to get
home, and a second opening needs to make a real difference.

## Reproduce

Run from the repository root after explicitly baking the world registry
and inlet. These commands are offline tasks. Regular builds use installed
packs and never run this search.

```sh
cargo test --release --locked -p wire --example reserve
python3 tools/content.py bake reserve
cargo run --release --locked -p wire --example reserve -- --study content/current/inlet.pack
python3 wire/generators/reserve/gallery.py .local/review/reserve
```

A study accepts a smaller compatible inlet bank. Give an optional output
path after that input to save just the measured rows in a scratch folder.
The gallery accepts `--banks FOLDER` containing that matching pair of
packs and any ordered list of full world IDs. With no list it covers
the entire installed set. Panels use geographic north and two metres
per pixel. Cream outlines show the prospective town survey, the cream
dot its landing. Gold through purple show increasingly interior bands.
Dark marks show the two foundations. The colors are diagnostic only.
The gallery reports intersection over union on unrotated geographic
land masks. Also inspect the inlet's aligned comparison to catch similar
outlines with different headings.

The `LAND` row gives world ID, connected bay count, square metres, clear
width, depth to the most distant bay, minimum gap to the town survey,
gate x and z, lock x and z and distance from gate bay to heart through
the lock bay. The `RING` row gives ID, band, total bays, selected connected
district size in bays, district depth in metres, court count, junction count, relief
in metres and separation of alternate cuts in metres. These records
describe unbuilt terrain. Use actual walk time, first discovery,
physical opening, restored passage and loaded return when assessing fun.

The `MILLr102` bank has a 48-byte record header per world. The full u64
ID precedes ten single-precision values, in order, for gate X/Z and sill
height, pressure X/Z and base height, lateral placement sign, inward unit
normal X/Z and recess depth. Positions use metres. Two byte arrays follow,
one planning band and one pressure side per bay. All numbers are little
endian. A single eight-byte magic and a 32-byte BLAKE3 trailer cover the
release. The budget is 180,000 bytes. At 38 installed islands this uses
167,772 bytes.

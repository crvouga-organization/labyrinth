# Succession and access

[Stone and plants](fit.rs) compete for room on the compiled slopes, dry
riverbanks, forest edges and shore. Read the geometry bounds from the
[plant bank](../bower/README.md) and [outcrop bank](../skerries/README.md).
Small fronds can move through the air. A trunk or stone occupies the same
ground for the authority, walkers and visible mesh. The older grove, dry
floor, registered gates and buildings already exist when these sites compete.

[The passage check](../../../wire/generators/grove/passage.rs) searches from the town exit to the forest,
plain, working field and pond. It orders path costs lexicographically,
preferring fewer solid conflicts before accounting for distance. A long
open detour wins over displacing a boulder. The search follows [Dijkstra's
shortest path method](https://ir.cwi.nl/pub/9256). If every viable path
crosses new proposals, only the competing solids on the resulting connection
lose their claim. The grove uses the same ground, conflict costs and
full-width swept clearance between samples while trunks still compete
for space. Both passes use the measured waterwheel and shaft footprint.
Follow the town exit over its half-metre walking surface to a shared
island vertex. Retain a dry approach to the pond bank, working rows and
connected woodland and pasture interiors. A blocked centre cannot make
an isolated patch of high cover count as a stand.

## Reproduce

The [recipe](recipe.json) tracks the compiler and its inputs. The `MILLk002`
reader accepts up to 3,000,000 bytes. From the repository root, with the prerequisite
packs installed, run the following commands in the offline workshop.

```sh
cargo test --locked --release -p lab-paint --example regrowth
python3 tools/content.py bake regrowth --rebuild
python3 tools/content.py check regrowth
```

Run the competing-passes and full-width seed fixtures. Keep fewer than
5,100 instances on each page and check the actual inventory in the shared
[reader](../../../wire/src/regrowth.rs). Compare visibility levels on the
shore and beyond the road. Shortest-path access is a survey proxy. Verify
free movement and the loaded voyage separately in Rapier.

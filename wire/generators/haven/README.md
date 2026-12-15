# Land use in Haven

Compare the actual compiled habitat weights at a fixed scale. The gallery
reads the verified pack and needs no server or graphics dependencies.

```sh
python3 wire/generators/haven/gallery.py 7 8
python3 tools/content.py test haven
cargo test --locked -p sim --test haven -- --nocapture
```

Open `.local/haven/gallery.html`. Each square spans 100 m. Forest and pasture
hectares integrate suitability weights over the grid. The blue patch includes
the wet shore. Use the game at eye level to judge enclosure beneath the canopy,
long views across the plain, the farm approach from the cartway and the waterline.
The simulation tests separately measure reachable interiors from home on all
32 pages and walk a player to the seed 7 forest using public inputs.

## Experiment in isolation

```sh
python3 tools/content.py bake haven --out .local/haven/trial --rebuild
python3 wire/generators/haven/gallery.py --bank .local/haven/trial 7 8 39
```

Seed 39 repeats page 7. To compare changed rules, keep the same seeds and
save the original gallery before regenerating. The tests read the bundled
collision release. After accepting a trial, run `python3 tools/content.py bake haven`
and repeat both checks above. Ship matching collision bytes to all peers.

## What determines each site

Following [FAO land evaluation](https://www.fao.org/4/T0715e/t0715e06.htm),
compare whole candidate sites against the needs of each use. The model and
weights are original. No external terrain or art data is required.

- Farm plots face the cartway. Rank slope, haul distance and soil after
  three storms using the [basin compiler’s D8 routing](../basin/README.md).
- Choose the woodland and pasture together on opposite shoulders. Spread
  each by least-cost distance on an eight-neighbour grid. Woodland favours
  damp lows. Steep or saturated ground interrupts dry pasture.
- Score a hollow against its lowest spill point and surrounding rim. Shape
  a shallow wading bed and taper the bank back to the original survey
  within 44 m. This is a static pond without a live fluid solver.

The 283,336-byte limit covers the `MILLn001` header, 32 pages and a BLAKE3
trailer. Each 8,853-byte page starts with ten little-endian floats for pond
x and z, water elevation, nominal radius, then forest, plain and farm centres
in metres. Two 37 × 37 byte masks have 8 m spacing. The pond stores 45 × 45
vertices at 2 m spacing, each with a signed little-endian height correction
in millimetres and a wetness byte. All grids run x first, then increasing z.

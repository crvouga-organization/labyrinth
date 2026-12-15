# Rain above Saffron Mill

Use this offline study to place thirsty grass in hollows, drier growth on
steep shoulders and damp bands where sediment settles. The compiler copies
every ground height bit for bit from `region::source_sample`. Neither a
previous bake nor runtime physics feeds the survey.

## Reproduce from the workspace root

```sh
cargo test --locked -p wire --example basin -- --nocapture
mkdir -p .local/review/basin
BASIN_GALLERY=.local/review/basin/index.html cargo run --locked -p wire --example basin -- .local/review/basin/trial.pack
python3 tools/content.py bake basin --out .local/review/basin
python3 tools/content.py check basin --out .local/review/basin
cmp .local/review/basin/trial.pack .local/review/basin/basin.pack
```

Open the local HTML file. Each row compares the original climate, upstream
area, trapped silt and final dampness on identical relief. Point at a pixel
to read coordinates, height in metres and values from 0 to 255. Look for
dark green at the foot of hills, broken banks and dry divides. Watch for
grid lines, changes in overall colour and seams at the border. The sheet
shows the data behind the terrain. Judge the vegetation in the game at
walking height before accepting a change.

To compare other surveys, append exactly three distinct unsigned seeds to
the Cargo run command. The normal recipe uses all pages from 0 through 31. Keep trials
separate from the shared release. For a deliberate release update run
`python3 tools/content.py bake basin`, then `python3 tools/content.py check basin`.

## How the ground remembers rain

The routing follows the [SAGA top-down D8 reference](https://saga-gis.sourceforge.io/saga_tool_doc/9.11.4/ta_hydrology_0.html).
Each vertex drains down its steepest descending grade, with the true
diagonal distance and a seeded choice between equal slopes. High cells
contribute to lower cells once. Flat surfaces and closed pits retain
water locally. A 32 m survey margin brings in nearby runoff. More distant
catchments are truncated.

Three showers of decreasing strength carry loose soil. The water loses
volume to infiltration. When the grade eases, excess silt settles and
holds moisture through later showers. A small smoothing pass spreads
moisture along banks and limits seepage across sharp changes in height.
The effect fades to the original climate over the last 16 m of the grid.
The storms and soil response are original art controls, with no imported
terrain data, runtime fluid simulation or claim of physical calibration.

## MILLb002

The bank is exactly 10,116,584 bytes. It starts with the eight ASCII magic
bytes, followed by 32 records in seed order. Each record begins with a
little-endian u64 seed, then 193 × 273 vertices. Rows run from z = −448 to
96 m, x fastest from −192 to 192 m, both inclusive at 2 m intervals.

Each six-byte vertex stores a little-endian f32 height, a dampness byte
from dry to saturated and a runoff byte. Runoff encodes the contributing
cell count including this cell as `round(255 × min(1, log2(count) / 12))`.
A cell covers 4 m². A value of 255 means at least about 4,096 cells.
The last 32 bytes are the BLAKE3 digest of everything preceding them.
Silt remains in the offline study. Only its effect on dampness ships.

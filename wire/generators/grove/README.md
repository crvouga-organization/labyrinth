# Standing trees on a fishing island

The grove compiler owns the surviving stems and the pattern of growth on
each one. The input is the selected island's actual collision ground, runoff
survey, land use and standing stone. Use the matching compiled basin, haven
and valley. Rebuild the grove after changing any of them. A changed valley
moves the exclusion zones and casts a different shadow across the ground.

Run the workshop from the repository root. The scratch output leaves
the bundled collision bank alone.

```sh
export CARGO_BUILD_JOBS=1 RUST_TEST_THREADS=1
cargo test --locked -p wire --lib grove::
python3 tools/content.py test grove
python3 tools/content.py bake grove --out .local/grove/trial --rebuild
python3 tools/content.py check grove --out .local/grove/trial
cargo test --locked -p wire --example grove stand_survey -- --ignored --nocapture
python3 client/generators/leafage/check_models.py
```

Compare every installed ID, including consecutive and high-numbered islands.
The longer survey prints all pages, dry and productive woodland area,
species counts, recruits, busiest tile, mean water, incident light and
height. Once the integrator has assembled the matching packs, exercise
the actual walking and cargo routes, including the return and a checkpoint.
Check the exposed shore, the sheltered side of an old wall and the
woodland edge at walking height. Check both sides of each tile seam.

## Stand history

* Draw microsites in integer millimetres, right up to the 32 m tile edge.
  Respect working clearings and the full width of worn tracks. Exclude occupied land, wet
  banks, flooded soil and grades above 0.63 m/m. Require at least 0.48 m
  above the shared sea level and 0.18 m clearance at the four one-metre
  probes. Use the precise ground triangle under every foot.
* Sample the horizon in eight directions up to 32 m away on a 4 m grid
  that includes the measured tops of the stone. The south-west light and
  the prevailing wind weight different sectors. This approximates long-term
  exposure. The renderer still owns live lighting, motion and weather.
* Water retained in the soil, upslope runoff, scour, salt spray, light
  and grade affect survival. Mature colonists seed openings nearby.
  An 18-year age gap limits dispersal to established parents. Place older
  competitors first across the whole page. Roots must stay 4.3 m apart
  after encoding, including across seams. Shade from taller trees reduces
  growth and suppresses shoots on the crowded side.
* Four growth habits span the dry, wind-pruned and water-loving forms.
  The best rotation of a shared branching pattern approximates each tree's
  surviving shoots. Its real light, moisture and eight sector strengths
  inform the close detail. The outer silhouette, contacts and location
  stay attached to the same stem as detail changes.
* Reserve the outer leaf radius of each species plus 0.34 m of horizontal
  sway from the wind shader. All trunks, including mature oaks, must fit
  the compiled clearances. No root gets a guaranteed location.

The compiler rejects more than 42 trunks per tile. The inner forest
requires the largest of three lower bounds. Keep at least 350 stems,
one per 125 dry square metres and one per 60 productive square metres,
rounding up. Each two-metre sample contributes its area times the site's
survival weight to productive area. Across 38 installed worlds the reader
counts 31,187 trunks. The smallest stand totals 487 on island 12 and the
largest totals 1,194 on island 2. The busiest tile has 27 trunks.

## MILLg002

The 2,000,000-byte limit includes the eight-byte header and BLAKE3
trailer. A little-endian u32 directory holds cumulative record counts,
starting at zero, for 36 × 36 tiles per installed ID. X increases first.
The south-west corner is (−576, −576) m and the north-east corner is
(576, 576) m. Empty tiles can be tested without unpacking a stem.

Each 12-byte record starts with little-endian u16 local x, local z and
height in millimetres. A one-byte microsite tag follows. Zero is reserved. Five bytes encode age in four-year steps and rotation
in eighth-turns, light and available water in four bits each, a six-bit
model key and two-bit sweep, then eight two-bit branch strengths. The
decoder combines the tag and 16-bit page/tile index with those five bytes
in the existing appearance seed. Collision and art still receive the
same `region::Tree`. Use the matching client and authority for this revision.

## Methods

[Deussen and colleagues, 1998](https://www.graphics.stanford.edu/papers/ecosys/econofig.pdf)
informed the separation of simple competing plants from shared detailed
models. [Cordonnier and colleagues, 2017](https://www.cs.purdue.edu/cgvlab/www/resources/papers/Cordonnier-ACM_Trans_Graph-2017-Authoring_Landscapes_by_Combining_Ecosystem_and_Terrain_Erosion_.pdf)
informed the joint use of slope, soil and incident light. The discrete
opening directions simplify the competition for growing space described
by [Runions, Lane and Prusinkiewicz, 2007](https://www.algorithmicbotany.org/papers/colonization.egwnp2007.pdf).
All shapes, coefficients, palettes and textures are original.

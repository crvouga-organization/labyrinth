# Exposed limestone

The last rise should show narrow, pale tops against much colder cuts. Up
close, follow a chipped lip to an eroded joint and, where the ground is
damp enough, to a trailing plant. The geometry and pigment are original.
The creative director's hillside image informed the scale and value range.

## Bake and compare

Run the workshop from the repository root. It needs one CPU worker and
the locked geometry package. The recipe has no input from a previous bake.

```sh
export CARGO_BUILD_JOBS=1
python3 tools/content.py test ashlar
python3 tools/content.py bake ashlar --out .local/stone
python3 tools/content.py bake ashlar --out .local/stone --rebuild
python3 tools/content.py check ashlar --out .local/stone
```

The release owner runs `python3 tools/content.py bake ashlar` with the
other packs before building the client. With that release in place, run
`cargo test --locked -p client rampart` and, separately, the full survey
`cargo test --locked -p client every_surveyed_block -- --ignored`.
Compare the same approach and reverse walk on seeds 7, 118 and 241.
Check the saddle, the bottom of a descending wall and the raised shoe from
both sides. Cross a visibility boundary while looking along a coping.
A mesh count cannot establish the native frame rate or visual acceptance.

## What is baked

`MILLa001` contains 32 paired cuts in each of four length ranges ending
at 5, 9 and 16 metres and continuing beyond. The body is a fixed-integer
bincode vector of near/far face lists followed by the BLAKE3 trailer.
Each corner stores its signed position along a run, signed offset from
a flank in millimetres, fraction up to the coping bed, relief in millimetres
and sRGB. A face carries outward axis, moisture retention, abrasion and
a threshold for growth. All foliage is solid triangles. The proxy keeps
both ends and the most damaged joint, with their actual bevel normals.

The recipe rejects bad dimensions, folded faces, excess triangles and a
bank over 800,000 bytes. The target is about 160 near triangles per run
on average across the district. The longest vegetated treatment has a
224-triangle ceiling. The far shell is 28 triangles. The gate is separate.

## Fit and approximations

The client selects by page and block centre, independent of survey order.
It fits the baked pair once to `valley::walls` in metres. `Block::top`
is absolute. The highest surviving edge meets it. The bed is 0.52 m below.
A 26 mm taper separates overlapping faces. The lowest perimeter crossing
of the shared terrain triangles determines the skirt, buried another 0.24 m.
Three terrain samples per flank approximate the height of splash staining.
A plant can stand out at most 0.13 m. Both jambs stay clear of growth.
All solids belong to the 32 m tile containing their centre. Their vertices
stay in world coordinates. The moving relief keeps its own local origin.

The plant threshold combines retained moisture and upstream runoff at the
block centre. The low side of the largest drop directs staining and growth.
This approximates deposition from [Dorsey, Pedersen and Hanrahan](https://graphics.stanford.edu/papers/flow/).
[Historic England's observations on ivy](https://historicengland.org.uk/advice/technical-advice/monuments-and-sites/ivy-on-walls/)
inform the use of sheltered mortar joints. There is no live fluid or plant
simulation here. Changing the wetness fixture adds growth while retaining
the same masonry, opening and distant footprint. The authority alone owns
door movement, passage and contact.

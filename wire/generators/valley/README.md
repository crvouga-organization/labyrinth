# The island works

Inspect the same wall footprints, moving door sites and bay connections that
the current island uses. The voyage starts aboard a boat. Take the treasure
back to the cradle to finish. The gallery is a developer tool and contains
spoilers. Keep its output local and out of player materials.

## Why some walls survive higher

The plan determines the skyline. Flood the built footprint inward from
exposed stone, including breaches and open ravines. One sheltered bay can
preserve 1.4 m more masonry, to a maximum of 9 m above the broken perimeter.
A perpendicular return braces an end of a run. Losing both returns leaves
little height even deep inside. Stone bedding changes the surviving courses.
The coefficient and height limits are art controls. Historic England's
[structural assessment of ruined walls](https://historicengland.org.uk/images-books/publications/structural-conservation-ruins/)
and [discussion of wind, stone and deterioration](https://historicengland.org.uk/education/training-skills/training/webinars/recordings/structural-conservation-ruins-masonry-walls-pt1)
informed the choice of conditions to represent.

The offline compiler writes the resulting solid once for contacts, visibility,
shadow, near and distant art. Working gate openings keep their clearances.
No input from the camera, review walk or a desired reveal affects the shape.
Run `cargo test --locked -p wire --example valley shelter` to remove supports
and breach a wall. Compare `cargo run --release --locked -p tools --example approaches`
with actual player views before accepting a change.

## Compare islands

```sh
python3 tools/content.py check valley
python3 wire/generators/valley/gallery.py 7 8
```

Open `.local/valley/gallery.html` offline. The file embeds both maps and needs
no server, graphics driver, JavaScript or optional Python packages. Repeating
the command replaces this file. Save it elsewhere in `.local` to compare
revisions. With no arguments the gallery displays the first two installed
IDs. Supply one or more exact unsigned 64-bit IDs in the order to review,
or use `--all` for a larger file covering the catalogue. A missing ID
stops the command. **Compare side by side** aligns the two scales across
worlds. **Hide markers** exposes the apertures between the jambs.

Each overview uses the same 1,154 m square, including half a sample beyond
each outermost vertex. The boat travels up the page along game +Z. Geographic
north changes with the landing. The [reservation gallery](../reserve/README.md)
also compares islands in geographic coordinates.

- **L** locates the landing. The lane passes the surveyed buildings.
  The pale main road climbs toward **G**, the daylight gate. Secondary
  tracks appear in gold. Distance sums horizontal lengths of the town
  lane and main road, ending at the dry gate approach. It excludes boat
  travel and branches. A missing or stale tracks bake leaves only the
  town lane and a warning. No replacement route is drawn.
- The dashed frame encloses the enlarged plan. Black-green shapes are
  compiled wall footprints. Ochre bays occupy the entry district. **P**
  marks the pressure shutter beside the pan and captive sled. Its latch
  releases the second shutter **S**. Teal bays show the additional
  district. Ivory arrows indicate the initial push direction of the
  three hinged pairs. The mauve waterworks has a separate detailed
  survey, so its internal puzzle geometry is omitted here.
- **Show the five planning bands** replaces the district colours with
  the upstream land allocation. Band one is the most remote from the
  heart. These bands measure room for expansion. They confer no player
  progress and imply no five-step solution.
- Area is the number of occupied eight-metre bays times 64 m². It excludes
  the separate waterworks and includes stone inside each bay. Loop count
  uses ordinary connections minus bays plus one, including the pressure
  crossing and excluding the shortcut and swing doors.

The relief uses two-metre basin samples with the excavated pond bed and
river stages. It omits the fine half-metre ground, trees, rocks, live
loads and door poses. Compare small and large districts at player height
and check an actual loaded return, obstruction, latch and restored game.
The map cannot establish clearances, travel time or fun.

## Reproduce the survey

The [reservation](../reserve/README.md) supplies the entrance, watershed
division and pressure court. The [compiler](compile.rs) tests the grade and
freeboard of neighbouring bays across the width of a crossing. A
[Growing Tree](https://weblog.jamisbuck.org/2011/1/27/maze-generation-growing-tree-algorithm.html)
pass connects eligible ground. Wet seams and blind alleys invite additional
openings. The [door search](wickets.rs) measures alternate cuts across the
divide and room to swing downhill. The compiled structure contains no
prescribed path to the treasure.

```sh
python3 tools/content.py test valley
python3 tools/content.py bake valley --out .local/valley/trial --rebuild
python3 wire/generators/valley/gallery.py --bank .local/valley/trial 7 8
```

A trial carries the direct inputs used by its compiler. Downstream tracks
are optional. The gallery checks the valley fingerprint and pack receipts,
then cross-checks the [world registry](../../src/worlds.rs), reservation
and connections across **all** worlds, even for a single selection. It
rejects disagreement between the two sides of the lock, a shortcut within
one district or a push door over an already open seam.

The [reader](../../src/valley.rs) consumes `MILLv008` in exact registry
order. Each record has thirty little-endian signed 16-bit words for the
wall count and mechanism data, then a 59 × 37 byte bay grid and five
signed 16-bit words per wall. Spatial values use centimetres. The complete
bank includes an eight-byte magic and a 32-byte BLAKE3 trailer checked
by Rust. The [recipe](recipe.json) caps it at 1,400,000 bytes.

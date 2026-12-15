# How stone fits the hillside

[Survey both sides](compile.rs) of the same wall. The local colour comes from
the quarry. Sky visibility, grade and water retention can differ across the
thickness of one run. Carry those differences across changes of detail.
The original wall supplies the solid footprint. Extend the skirt to the lowest
support underneath the face so a downhill approach cannot see under it.

## Spanning the cut

[Opposing walls](span.rs) without enough transverse support can carry a
rib. Return walls already brace a junction. Reject the span at a moving
opening, a crossing crown or a missing bearing. The relationship between
span, uniform load, horizontal thrust and rise follows the parabolic
approximation in [Udoeyo, Arches and Cables](https://eng.libretexts.org/Bookshelves/Civil_Engineering/Structural_Analysis_%28Udoeyo%29/01%253A_Chapters/1.06%253A_Arches_and_Cables).
This is an appearance and clearance model. It does not solve masonry failure.

[The profile](../../geometry/src/bedding/arches.rs) gives both mesh levels
the same bearings and intrados. Check every supporting ground triangle under
the footprint. Require at least 3.05 m of space above the ground, keeping the
upper stone outside the swept volume of players and cargo. The renderer
instances the resulting shapes. [The sound mixer](../../src/sound/rib.rs)
uses the same underside at the point of a footfall. The extra path length
for a single overhead reflection follows the [image method of Allen and Berkley](https://pubs.aip.org/asa/jasa/article/65/4/943/765693/Image-method-for-efficiently-simulating-small-room).
The model omits side reflections and diffraction.

## Reproduce

The [recipe](recipe.json) tracks the compiler and its inputs. The `MILLD202`
reader accepts up to 8,000,000 bytes. From the repository root, with the prerequisite
packs installed, run the following commands in the offline workshop.

```sh
cargo test --locked --release -p lab-paint --example bedding
python3 tools/content.py bake bedding --rebuild
python3 tools/content.py check bedding
```

Compare short, long, stepped and rotated wall pairs. Change shade while
holding the foundation still. Check the lowest clearance at both detail levels,
then cross a rib in each direction with the native mix. Rebuild the dependent
[climbers](../climbers/README.md) after any change to the accepted spans.

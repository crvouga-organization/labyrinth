# Vegetation on old stone

[The compiler](compile.rs) samples wall joints, retained water, ground
support, shade and competition for a root. Mature neighbours seed nearby
sites. Direct light can encourage flowering and also dry the surface.
A return wall, moving gate or existing stone brace can exclude a fan. Leave
room for the wind at the outer tips.

The attachment model draws on [Historic England's observations of ivy on walls](https://historicengland.org.uk/advice/technical-advice/monuments-and-sites/ivy-on-walls)
and [research on modelling climbing growth](https://www.jstage.jst.go.jp/article/itej/66/12/66_J516/_article/-char/en).
[The shoots](shoot.rs) simplify the growth history into reusable shapes.
Root grade, species and position stay fixed for a compiled world. Only motion
and detail selection run during play. These small plants add no new solid
obstacles.

## Reproduce

The [recipe](recipe.json) tracks the compiler and its inputs. The `MILLJ101`
reader accepts up to 5,000,000 bytes. From the repository root, with the prerequisite
packs installed, run the following commands in the offline workshop.

```sh
cargo test --locked --release -p lab-paint --example climbers
python3 tools/content.py bake climbers --rebuild
python3 tools/content.py check climbers
```

Vary sunlight and drainage separately on the same footing. Compare every
installed root with the surveyed wall and swept equipment. Inspect the same
passage from the other end and in low light. Never put a
plant in a specific turn to label the route.

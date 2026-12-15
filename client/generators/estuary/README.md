# Water, ground and the occupied port

The [natural survey](../../../wire/generators/inlet/README.md) determines
where the port can grow. [The town](../../../wire/generators/town/README.md)
provides the occupied houses, civic contacts and actual walking surfaces.
Compile these in survey metres before converting to the client frame.
The shared rail, bank and bridge dimensions also govern collision.

[Clip the river](river.rs) against the same two triangles under the
player's feet. Interpolate stage under the dry bank. Crossing an edge from
its wet end gives adjacent faces the same rounded shoreline. Reject faces
that collapse on quantization. Store the velocity in the direction the
water travels. [The shader](../../assets/gouache.wgsl) blends two phases
of drifting surface detail, following [Vlachos on water flow](https://advances.realtimerendering.com/s2010/Vlachos-Waterflow%28SIGGRAPH%202010%20Advanced%20RealTime%20Rendering%20Course%29.pdf).
The flow map is a persistent survey. Only its appearance cycles.

The texture coordinates carry current in metres per second, including the
change from survey +Z to renderer −Z. The three vertex colour channels of
family 12 carry depth in metres, the fraction of sheltered sky and the
potential for aeration. The renderer filters the moving ripples at the
pixel footprint and mixes sky with the bed according to depth and viewing
angle. Check both a shallow stream and a shadowed crossing in motion.

The workshop traces eight horizons at distances of 0.75 to 12 m against
the occupied banks and buildings. For a horizontal receiver under diffuse
light, an elevation angle θ blocks a fraction sin²θ of that sector.
Average those sectors and account for the bridge deck separately. This
approximates the [sky view factor](https://journals.ametsoc.org/downloadpdf/journals/atsc/66/9/2009jas2940.1.pdf#page=4).
The wheel's measured blade entry, lift, span and speed define the reach
where the water foams. The current spreads and carries that disturbance.
The 18 s lifetime and spread rate are artistic approximations. Actual
blade impacts still drive the moving contact curls, drops and sounds.

## Reproduce

The [recipe](recipe.json) tracks the compiler and its inputs. The `MILLE003`
reader accepts up to 48,000,000 bytes. From the repository root, with the prerequisite
packs installed, run the following commands in the offline workshop.

```sh
cargo test --locked --release -p lab-paint --example estuary
python3 tools/content.py bake estuary --rebuild
python3 tools/content.py check estuary
```

Check that civic geometry stays at or below 24,000 triangles per survey and
round-trips within the coordinate quantization tested in [compile.rs](compile.rs).
Walk the bed, banks, bridge and mill at low eye height. Verify that carried
cargo clears the rail, the visible current runs downhill and paddle sounds
agree with the wheel. Report failures before changing the survey.

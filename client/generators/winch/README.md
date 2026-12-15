# A load the player can read

Use the [physical dimensions and travel](../../../wire/src/valley/lock.rs)
shared with [the solver](../../../physics/src/lock.rs). [Fit the two
supports](compile.rs) against the actual wall depth on either side of
each opening. Share repeated castings between foundations. Bake the pan,
ballast, marked gauge, shutter, haul wheel, pawl and moving counterweight
as separate parts. The exposed bronze catches the light. Recesses retain
their darker finish.

At runtime [the client](../../src/counterpoise.rs) maps the observed load,
lift and catch to the moving pieces. [Mechanism sounds](../../src/sound/mechanisms.rs)
also follow those changes. The rope makes the transmitted motion visible.
It has no separate elastic simulation. Neither moving the camera into the
court nor following an approach should open either passage.

## Reproduce

The [recipe](recipe.json) tracks the compiler and its inputs. The `MILLW101`
reader accepts up to 12,000,000 bytes. From the repository root, with the prerequisite
packs installed, run the following commands in the offline workshop.

```sh
cargo test --locked --release -p lab-paint --example winch
python3 tools/content.py bake winch --rebuild
python3 tools/content.py check winch
```

Check repeatability and rejection of mixed or truncated records. Run
`cargo test --locked --release -p sim --test first_ring -- --ignored --test-threads=1` and inspect the
opening from both sides. Remove weight early, let two travellers try the
plate without the sled and load a checkpoint during actuation. Time the
return carrying the Tideglass. Verify the catch persists and the shortcut
cannot let the player enter an unsolved district.

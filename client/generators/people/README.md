# Working islanders

One fitted body and one joint palette per person. The surface is made in
metres. The hands grip the same measured points the loom uses to weave
basket handles. The island supplies the resident's position, yaw, job, gait
phase, work load and ownership of the Tideglass. The renderer solves posture
and balance from those facts. Nearby motion uses every frame. At a distance
only pose evaluation slows down. The authority keeps making decisions.

## Workshop

From the repository root run the following to regenerate the pack, compare
two fittings and check every seam in motion.

```sh
python3 tools/content.py bake people
python3 tools/content.py check
cargo test --locked --release -p lab-paint --example people
cargo run --locked --release -p lab-paint --example people -- --gallery .local/people 19837 72841
for frame in .local/people/*.ppm
do
    ffmpeg -loglevel error -i "$frame" -vf scale=1248:-2 -y "$frame.png"
done
cargo test --locked --release -p client locals
python3 tools/studio.py market 7
python3 tools/studio.py film 7 watch
python3 tools/studio.py film 7 interrupt
```

The offline gallery shows every face head-on, in three-quarter view and
in profile under a common diffuse light. It is a geometry inspection tool.
Judge skin, movement, cloth, light and sound in the native client. Preserve
matched player-height frames in sun, shade and lantern light. Spend time
with the least convincing face and record how the generator changed it.
For a carry review keep the same work shift and compare a full basket with
an empty one. A worker can carry an empty basket at the hip by a high loop.
Watch the free arm balance against the legs. The second hand should come
back as the basket takes weight. Only the free hand opens in greeting.
Residents carrying a pot or tray nod while keeping their grip, even if the
vessel is empty. Look for shoes drifting on a bank,
disconnected sleeves, a handle moving without the fingers and both arms
waving under a load. Verify a worker who takes the Tideglass leaves both
hands on its measured rim, including as it moves off centre.

## Change one source

- `compile.rs` grades work patterns. `cut.rs` defines the measurement
  frame and consistent skin weights. `dress.rs` and `tailor.rs` fit
  sleeves, aprons, straps, coats and mantles. `face.rs`, `hair.rs`
  and `gear.rs` own the other surfaces. Generate variation from measurements
  and occupation. Correct bad fits here for all residents.
- [Skin contract](../../geometry/src/people.rs) owns the palette, four
  influences per vertex, metre bind points and validation. No mesh editing
  in the frame loop. Maximum 12,000 triangles, 8,000 vertices and 26 joints
  per actor. All twelve skins together must fit 8 MB. Check actual frame
  intervals on M5 MacBook Air at full quality during the voyage, in the
  market and with four players. The target is sustained 60 FPS.
- [Feet](../../src/locals/feet.rs) anchors a toe in world space and rolls
  the ankle around that contact. The local walking rules and both boots use
  [the port surface](../../../wire/src/port.rs), including the pier.
  [Pose](../../src/locals/pose.rs) solves the pelvis, balance, gestures,
  attention and wind. [Grip](../../src/locals/pose/grip.rs) constrains the
  wrist and keeps both links of each limb connected. The load response is
  quasi-static balance with damping. It does not apply forces to a person.
  Work loads expose only kilograms on the wire. Their linen, meals and
  catch are visual indicators. Work equipment has no independent collision.
  The physical relic is a separate authority-owned object. Its replicated
  pose and dimensions drive the reaching motion.

## Origin and references

All geometry, workwear motifs, pigmentation, bind poses and animation
functions are original Labyrinth code. No outside models, animation clips,
textures or likenesses are included. The generator uses the repository's
existing Rust toolchain, materials and geometry library.

- [Bevy custom skinning](https://bevy.org/examples/animation/custom-skinned-mesh/)
  informed the use of indexed per-vertex weights and inverse bind transforms.
- [Bunnell's surface elements](https://developer.nvidia.com/gpugems/gpugems2/part-ii-shading-lighting-and-shadows/chapter-14-dynamic-ambient-occlusion-and)
  informed the short-range shading of folds and curls. The workshop
  integrates nearby surface coverage within a joint before shipping.
- [Johansen's locomotion research](https://runevision.com/thesis/) informed
  foot placement based on previous contact, estimated motion and terrain.
  [Holden's foot locking study](https://theorangeduck.com/page/inverse-kinematics-foot-locking)
  motivates the explicit contact anchor through turns and changes of job.
- The existing attention study follows [Andrist et al.](https://graphics.cs.wisc.edu/Papers/2012/APMG12a/)
  for eye movement leading the head. Jobs, perception and cargo ownership
  remain decisions of the simulated world.

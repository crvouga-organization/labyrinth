# Working islanders

One fitted body and one joint palette per person. The surface is made in
metres. The hands grip the same measured points the loom uses to weave
basket handles. The island supplies the resident's position, yaw, job, gait
phase, work load and ownership of the Tideglass. The renderer solves posture
and balance from those facts. Nearby motion uses every frame. At a distance
only pose evaluation slows down. The authority keeps making decisions.

## One community per island

The island ecology supplies one habitat for the whole resident roster.
The release compiler fits the same twelve IDs in Grove (0), Reed (1)
and Crag (2) order. The habitat consumes no random numbers. The seed
and resident ID still grade the jaw, bridge, eyelids, expression, height
and build. Occupation, age, hair, clothes and tools retain their individual
patterns. Habitat never chooses a job, disposition, voice performance,
decision or physical ability.

In [ancestry.rs](ancestry.rs) the Grove ear curls upward around a honey
rib, the Reed ear fans into a fluted shell and the Crag ear forms a short
ledge below paired brow plates. Each contour grades the same skull used
for the HM08 relief and expression surfaces. One pigment reaches head,
neck and hands. Each village repeats its cut and weave along fitted hems.
These are fictional motifs. The ear and brow growths move rigidly with
the head and have no independent collisions or hearing effects.

The MILLp003 payload has three consecutive blocks, each prefixed by its
little-endian u32 byte length. After the envelope checksum, the loader
skips two blocks by length and validates just the selected twelve skins.
The pack still contains all three. Changing the habitat requires selecting
the new community at world load. The mesh streams, pose palette, grip,
boot contacts, mass and draw path stay shared. This pack contains no
voices, music, ecology classifier, player models or wildlife.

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

The example test compiles 19837 twice and checks 0, 72841,
`0x95eb40874a2d0193` and the maximum u64. At each seed it compares the
same ID across all pairs of habitats. Expect a changed skull and hem,
stable eye and brow positions in front projection, and identical bind
points, grips, hands, boots, loads, height scale and mass. A deliberately
broken first block after envelope removal must fail Grove decoding while
Reed still decodes. The release checksum covers every block.

The offline gallery reads the compiled blocks and shows every face head-on,
in three-quarter view and in profile under a common diffuse light. Compare
the same cell across `people-19837-{Grove,Reed,Crag}-33.ppm`. Check ear
attachments under hats and the visibility of the brow plates below bangs.
It is a geometry inspection tool.
Judge skin, movement, cloth, light and sound in the native client. Preserve
matched player-height frames in sun, shade and lantern light. Spend time
with the least convincing face and record how the generator changed it.
For a carry review keep the same work shift and compare a full basket with
an empty one. A worker can carry an empty basket at the hip by a high loop.
Watch the free arm balance against the legs. The second hand should come
back as the basket takes weight. Only the free hand opens in greeting.
Residents carrying a pot or tray nod while keeping their grip, even if the
vessel is empty. A new work assignment can arrive while the free arm is still
moving. Weight should transfer as the hand reaches the second loop.
The harvesting basket carries a tied sack in the mill's double red stripe.
The same sack represents field grain and ground meal, which share the
same visible packaging. Look for shoes drifting on a bank,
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
  per actor. Each community must fit 8 MB and the entire file including
  lengths and envelope must fit 24 MB. Check actual frame
  intervals on M5 MacBook Air at full quality during the voyage, in the
  market and with four players. The target is sustained 60 FPS.
- [Feet](../../src/locals/feet.rs) anchors a toe in world space and rolls
  the ankle around that contact. The local walking rules and both boots use
  [the port surface](../../../wire/src/port.rs), including the pier. The
  [step test](../../src/locals/tests/contact.rs) samples the deepest
  traversable lip on each side of the pier for every compiled layout.
  The foot solver can transfer support early on a tight turn. Listen for
  drift against footfalls, which follow replicated phase.
  [Pose](../../src/locals/pose.rs) solves the pelvis, balance, gestures,
  attention and wind. [Grip](../../src/locals/pose/grip.rs) constrains the
  wrist and keeps both links of each limb connected. The load response is
  quasi-static balance with damping. It does not apply forces to a person.
  A raised knee uses the trouser radius and woven base dimensions from
  the skin contract. This is a clearance estimate, with a small gap for
  cloth, so inspect the side view at the steepest point of the climb.
  Work loads expose only kilograms on the wire. Their linen, meals and
  catch are visual indicators. Work equipment has no independent collision.
  The physical relic is a separate authority-owned object. Its replicated
  pose and dimensions drive the reaching motion. The torso turns around
  the same centre as both hands. The wrist can lag at pickup if the vessel
  is still outside arm's reach. Test for an actual grip once it settles.

## Watch the response

Look at both irises in profile and in shade. The eye surface is mirrored
but both normals point out of the face. Test greetings on a slope where the
listeners stand at different heights. The body turns toward the subject of
attention in the authority. When two people greet, the client estimates a
visible partner from facing and distance, and follows the fitted eye height.
The addressee's identity is private, so a crowd can still produce a mistaken
glance. Wingbeats can distract a worker but cannot override a greeting.

During the greeting listen for the opening breath and watch the lips.
[ResidentVoice](../../src/sound/residents.rs) supplies onset, vowel opening
and release to the mixer and face at their respective sample rates. The
clock starts when the new job is observed. A first snapshot during a
greeting should produce neither a new vocalization nor a new jaw opening.
The replies are wordless. This is envelope-driven mouth motion, with no
phoneme or dialogue track.

Compare full and empty uphill trips at the same grade. The next sole's
measured rise relative to the support foot moves the hips forward before
landing and briefly dips the gaze toward the tread. Retain one planted
boot, a supported basket and a stable head through the transfer. The
direction of the response follows [inclined walking kinematics](https://pubmed.ncbi.nlm.nih.gov/16169000/).
The magnitudes are stylized for the resident proportions.

## Origin and references

The nasal bridge, orbits, cheeks and lips incorporate an offline projection
of the **MakeHuman HM08 base mesh**, released under
[CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). The
[original OBJ header](https://raw.githubusercontent.com/makehumancommunity/makehuman/master/makehuman/data/3dobjs/base.obj)
credits Data Collection AB, Joel Palmius and Jonas Hauquier, 2020.
The [project license](https://github.com/makehumancommunity/mpfb2/blob/master/LICENSE.md)
separates graphical assets from code. No MakeHuman software, reference
body, identifiable likeness, textures or animation clips ship. The cut,
workwear, palette, skin paint, hair, joints and gestures are Labyrinth's.

The checked-in `hm08-face.u16` stores only the near surface of a half face,
65 × 137 little-endian samples at 1.25 mm spacing in the source model.
`head.rs` aligns five facial landmarks, blends the planes into our model and
fits the result to each person's build. Both eyelids move independently of
the underlying skin. A regular bake uses this tiny local field offline.
To verify or reproduce the import explicitly, keep the OBJ outside Git.

```bash
mkdir -p .local/people
curl -fL https://raw.githubusercontent.com/makehumancommunity/makehuman/master/makehuman/data/3dobjs/base.obj -o .local/people/base.obj
python3 client/generators/people/import_head.py .local/people/base.obj
git diff --exit-code -- client/generators/people/hm08-face.u16
```

The importer rejects changed source bytes. Review upstream copyright,
scope and proportions again before accepting a replacement digest.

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

# Faces at speaking distance

## A face belongs to a person

Start at `02a3c93`. Follow the same resident from work to a greeting to
sleep. Look first for the break at an ordinary 1.60 m eye height. Check the
profile against the neck and collar as well as the frontal silhouette.
Use an enlarged crop to diagnose causes that survive at walking scale.

[Life](../../Assets/Labyrinth/Life/Observations.cs) assigns a village's
people, then each face, age in years, standing height in metres and pigment
in [0,1]. [The snapshot](../../Assets/Labyrinth/Contracts/Presentation/PlaySnapshot.cs)
carries these values through to the fitted model. Preserve all identities,
individual feature streams, haircuts and garment choices. The record has no
sex field. Review a range of masculine and feminine appearances without
inferring sex from hair, complexion, work, voice or stature. Pigment must
never change a fitting, address, trade, schedule or movement.

## Shape and motion

* Fit in thousandths of standing height, then convert once into joint-local
  metres, +Y toward the crown and +Z toward the nose. Retain the existing
  [section study and provenance](../../tools/ingredients/References/fit_faces.py)
  for the neutral head. Inspect brow, orbit, cheek, nasal wing, muzzle,
  chin and mandibular angle as one continuous surface. Age can shift volume
  under a lid or beside the mouth by millimetres. Check the change in side
  light before deepening a crease. [The Facial Aging Process From the
  Inside Out](https://pmc.ncbi.nlm.nih.gov/articles/PMC8438644/) informs
  these relationships. Its illustrations and patient data are excluded.
* [Bérard et al.](https://cgl.ethz.ch/publications/papers/paperPas14a.php)
  distinguish sclera, iris and corneal surface. [Realistic Eye Motion](https://media.disneyanimation.com/uploads/production/publication_asset/66/asset/realisticEyeMotion.pdf)
  connects gaze, lid curvature and the surrounding skin. Check the visible
  opening on the *posed* surface. The iris must stay under a moving lash,
  keep its roundness during a glance and disappear in sleep. Keep the inner
  and outer corners anchored. Neither eye should track a camera.
* [Zoss et al.](https://cgl.ethz.ch/publications/papers/paperZos18a.php)
  describe the coupled motion of the jaw. Approximate the short greeting
  with the existing hinge, a mobile chin, restrained commissures and a
  fixed upper dental arch. Check the dark interval between lips at both
  accents and their release. The only speech input is an observed amplitude.
  Exact consonants and independently timed vowels cannot be recovered.
* Treat hair as rooted masses that separate along their growth direction.
  Let local pigment, compressed tissue and contact under locks support the
  shape in both sunlight and shade. Keep the existing surface families and
  reserve strong reflections for wet surfaces. Any new sculpt or colour
  work is original. No scans, textures or external code are imported.

## Ownership and checks

[Motion](../../Assets/Labyrinth/Motion/) fits the resident once and the
workshop bakes the four crew models. Preserve the bone order, bind origins,
head Euler convention, contact points, material packing, two influences,
culling and draw count. Stay under the existing 9,000 triangle ceiling
per clothed person. Keep new fitting work out of frames. BodyMotion owns
gaze and blink, the confirmed voice drives the mouth, and rest owns the
bolster and the turn to sleep. No camera, pose fixture or character art
may decide what a resident does.

Compare the fitted meshes on at least seeds 0 through 19 in order. Retain
the ordinary and worst cases with pose inputs and matched light and framing.
Include work or conversation in a group, direct and averted gaze, profile,
dusk and closed eyes. Replay a checkpoint. Suppress only the greeting,
then compare lip separation, feet and blink. Change only complexion and
compare all positions, normals, cloth and hair. Include the largest fitted
model, packed cost, allocation evidence and a rejected treatment.

Run `./lab verify --contracts`, `python3 -B tools/assemblies/check.py`,
`./lab ingredients test` and `./lab check presentation` from an isolated
export. Keep existing bed, collar, palm, heel and work tolerances. Offline
skinning and Mesa studies can expose clipping, false glints and scale
errors. The packaged browser, live mix, four players and sustained
16.67 ms on the M5 Air require separate review by the integration owner.

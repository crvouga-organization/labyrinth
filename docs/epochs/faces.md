# Faces at speaking distance

## A face belongs to a person

The first study used `02a3c93`. The matched study applies the eight motion
and check files to an export of `7545764`. It uses the unmodified export as
the control. Follow the same resident from work to a greeting to sleep.
Look first for the break at an ordinary 1.60 m eye height. Check the
profile against the neck and collar as well as the frontal silhouette. Use
an enlarged crop to diagnose causes that survive at walking scale.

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

## The fitted surface

[Motion](../../Assets/Labyrinth/Motion/) fits residents once. The workshop
uses the same cut for the four crew slots. Pair fresh `people` ingredients
with the player. Bone order, bind origins, two influences, material bytes
and the 9,000 triangle limit stay fixed.

* [Faces](../../Assets/Labyrinth/Motion/Faces.cs) fits the profile and
  intersects the actual triangles under a feature. The corners of the
  mouth, nasal wings, eyelid folds, eyebrows and whiskers follow that
  surface. The arch clears the ridge of its own upper lid.
* [Features](../../Assets/Labyrinth/Motion/Features.cs) sews two moving
  margins to fixed corners on a 13-column orbit. The existing hide code on
  an eye joint selects a dry skin sample. It shares the adjacent skin
  coordinates and matte material. Sclera and iris retain the wet finish.
  [Skin weights](../../Assets/Labyrinth/Motion/SkinBinding.cs) ease into
  the corners. [BodyView](../../Assets/Labyrinth/Motion/Engine/BodyView.cs)
  scales the socket while the rigid iris turns along the corneal profile.
  The aperture follows the existing gaze and blink. The final recession is
  about 1.8 mm on a 1.7 m resident. There is no new animation input.
* At a confirmed greeting the lower lip and chin follow the existing jaw
  angle. The dark lining spans the two lips. Recessed upper teeth stay
  attached to the skull. The corners use the existing width-based jaw weights.
* [Hair](../../Assets/Labyrinth/Motion/Hair.cs) uses the original part
  side, six haircut choices and beard decision. Fit the locks from the
  crown, grow the beard from the cheek stations and attach the moustache
  along the upper lip. Fold the texture behind the temples to keep a short
  edge at the nape from interpolating a whole turn. On a swept fringe
  trace adjacent scalp rows so a long chord cannot disappear into the
  temple and emerge again at the crown.

## What failed and how to check it

At 414 × 139 pixels the initial sleep study exposed wet material in 1,372
of 1,375 views. The worst case was seed 8, resident 6 viewed at −38° yaw
and −31° pitch with 1,117 wet pixels. A first correction passed a frontal
raster but left one or two iris pixels in 12 views during sideways blinks.
The worst pupil protruded 0.023 mm.
[FaceAnatomy](../../tools/checks/Presentation/FaceAnatomy.cs) now puts a
depth sample on the moving pupil centre at closure. It checks dry seams,
the shrinking aperture, horizontal gaze travel, full closure and hair
texture stretch. The offline study also checked the winning material in
five directions across every observed sleeper and blink. All 2,750 fitted
views hid both wet surfaces.

An early rear hair treatment moved skull support on 15 residents by up to
0.924 mm. The retained fit preserves skull, bolster, collar, back, seat,
elbow, palm and heel measurements and the samples outside the head. A
separate treatment joined the teeth exactly at the lip edge and caused
single-pixel glints in silent poses. A three-angle material pass found no
teeth in 816 quiet daytime and 825 sleeping views of the recessed join. All
825 second-accent views exposed some upper teeth.

A first sweep over the temples left isolated patches in 459 of 500 views.
The retained sweep left two views of seed 1, resident 1. This diagnostic
counts locks surrounded entirely by the crown, at least 12 contiguous
pixels in a 203 × 165 crop. It flags visual interruptions, including some
intact locks. The broad shine on dark hair can still break into facets.
Altering the strand direction in the offline light calculation softened
that reflection. The game shader is unchanged.

The offline survey followed seeds 0 through 19 in order. There were 275
residents aged 18–75 and one empty island, seed 19. The two runs had
byte-identical pose records for 7,469 observations and matching logs for
3,903 voice events. Each inhabited island has a 90-tick checkpoint replay
and a 30-tick replay of the first greeting. Removing only the voice input
kept both soles and the blink fixed over all 570 paired samples. Recordings
use village contacts and the portable motion solver. The speaking studies
use a 1.60 m observer about 1.38 m away. Diagnostic enlargements follow the
skull.

For the same 275 identities, refitting from 18 to 75 years changed the
head and kept every nonfacial sample. Changing pigment alone from 0.11
to 0.89 moved no vertex. A separate profile comparison removes standing
height by scaling to 1.70 m. Round jaw and chin widths and the projections
of nose and chin relative to the midline at eye height to 5 mm. There
were 107 different combinations before fitting and 159 afterwards. This
measures geometry. Whether people are easier to recognise needs review.

Run `./lab verify --contracts`, `python3 -B tools/assemblies/check.py`,
`./lab ingredients test` and `./lab check presentation` on an isolated
export. The largest vertex count was 5,229 on seed 6, resident 6. Seed 1,
resident 15 had the most triangles at 8,859. A separate 4,096-identity
stress run reached 8,865 triangles. The mesh uses the existing draw path,
visibility decisions and head pose. Check actual draw counts, frame times
and quality in the packaged player.

The local `~/.local/share/labyrinth/review/overhaul/faces-02` gallery
holds the matched images, clip, inputs, recorder, reproduction script
and measurements. Mesa software shading approximates the district light,
hair sheen, skin and shadows. The clip uses isolated calls through the
portable mixer. Scenery, live ambience and exact sleeve deformation are
outside the study.

On a shared x86-64 Linux host the median one-time fit rose from 344 to
402 µs. The paired people package grew from 941,652 to 943,008 bytes.
All ten other families matched. The browser, live mix, four players and
sustained 16.67 ms on the M5 Air require separate review by the integration
owner.

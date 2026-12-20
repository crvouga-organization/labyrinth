# Where the rain entered the works

On the approach, light should catch the sloping shoulders of the wall heads.
Near a gate the clearest edges belong to the rubbed guides. At eye level
look for the lip of a lost stone, a colder patch below a failed joint and
a different finish where feet still find the old road. A screen conceals
the little altar. Both paths around it must remain open.

## Evidence in the fabric

* [Historic Environment Scotland on coursing, coping and failure](https://www.engineshed.scot/building-advice/building-components/boundary-walls/)
  describes how a cap sheds water and how failed pointing and roots open
  the core. Stagger head joints, span the wall with the cap and cut back
  exposed edges within its surviving section. Let a braced return carry
  only the additional lifts measured by the shared wall fit.
* The [ICOMOS-ISCS glossary of visible stone damage](https://www.icomos.org/public/publications/monuments_and_sites/15/index.htm)
  distinguishes material loss, deposits and biological colonisation.
  A spall changes the normal and silhouette. A damp stain changes colour.
  Live foliage needs a plant site and a bearing on the actual mesh.
* [Dorsey, Pedersen and Hanrahan](https://graphics.stanford.edu/papers/flow/)
  relate washes and deposits to material and the path of water. Approximate
  this with a dark foot at wet ground, streaks below open joints and a
  pale, exposed arris. The atlas supplies long-term conditions. There is
  no particle flow or live structural simulation here.
* [English Heritage on old roads](https://www.english-heritage.org.uk/learn/story-of-england/romans/roman-roads/)
  describes a local stone or gravel surface over a prepared core. Show
  the surviving wearing course and let the soil show through at the
  margins. Keep the walking surface on the surveyed grade. A line of
  treads cannot introduce a second climb.

These are construction and weathering references. All forms and colour
recipes are original. No external assets or code are imported.

## What owns the shape

The creation worker records sites in geographic metres and directions in
east and north components. Translate roots once and rotate axes without
translation. On mount the district reads both generations. It never runs
a survey, changes a contact, rolls a placement or reads the player's path.
Keep the old fitting for issued charts without an atlas.

| Evidence | Visible result and independent constraint |
| --- | --- |
| Ancient wall, one-based parent of a remnant, lithology, surviving height and fitted block | Return, staggered courses and parapet terminate inside the contact footprint and reach the fitted top. Fracture, roots, damp and shade are byte fractions. |
| Transverse rubble block and failed wall | The deposit bears on the bed, inherits the parent rock and occupies the actual obstruction. No loose boulders fill the passage. |
| Surviving roof, underside Y and thickness in metres | Cross members bear on both plates. Loss of the roof removes the overhead surface. Preserve the clearance below. |
| Road, stair and causeway with surviving thickness, traffic and wear | Follow the measured half-run each way from the midpoint. Keep shallow edge losses and tread seams on the occupied ground. |
| Rain terrace, feed and tank invert | Line the existing slopes down to the basin. The water owner draws the actual stage. |
| Bridge deck top and width, or fallen trunk diameter and bank-to-bank axis | End each span at its two bearings. Do not insert posts in a crossing or a handrail without a solid. |
| Lookout bearing, shrine type and gate aperture | Face the approach with a sight slit or relief. Keep the shutter sweep, the screened return and the mechanism beds usable. |

Simulation owns the shutters, controls, loads and movement. The fixed
masonry batch uses existing materials, shadows and spatial culling.
Surface colour and edge relief are approximations. Square tower and
shrine contacts limit the depth of recesses. The ground contact mesh
limits how far a stair nosing can rise.

## Checks to falsify the fit

Run `./lab check world --epochs --stone-art --seed 0 --count 20` in an
independent export. Record missing supports and the largest packed batch.
Check finite, outward triangles, clear openings, support at the foot and
the actual top of each obstruction. Repeat the fit without moving the
survey. Change one wall's dampness, require a change to its colour and
preserve the dimensions, distant masonry and chart. Remove a roof record
and check for daylight at the same soffit. Inspect ordinary and worst
views from 1.60 m, including a wet cut and the reverse approach.

Count vertices, indices and batches before making a performance claim.
Offline geometry and software lighting are studies. The release test is
the [four-player M5 route](../performance.md) with native lighting, motion,
sound and sustained frame intervals.

## What the fit cost

The fixed masonry batch has a check limit of 215,000 triangles and
21 MiB. On survey revision `5b3b09f`, island 58 had 47 roofs and exceeded
the triangle limit by 1,144. Binding the ends with one fascia, covering
the assembly once and using four planks per two-metre bay removed 144
triangles per roof. The same island then fit in 209,376 triangles and
20,512,792 bytes. The wood still bears at both ends under the same slab.

On a clean export of `c4ee61d`, the epoch check above passed with
`--seed 0`, `--seed 20` and `--seed 40`, each with `--count 20`.
It measured 11,403 fitted wall and rubble solids, 1,633 surviving roofs
and 97 bridge or trunk crossings. Island 58 remained the largest batch
by both measures. The archive check uses
`./lab check world --epochs --stone-art --seed 18446744073709551615 --archive`
to mount the maximum seed and its successor together. Both banks
round-tripped in 19,554,223 bytes. A separate run on `fa77dcd`
passed `--seed 58 --count 12` with the deeper plinths, including the
outer shrine on 61.

For a paired count, keep the survey at `02d8cc2`. Fit seeds 0–19 first
with that revision's masonry and then with the five stone art sources
from `c4ee61d`. Count the packed arrays after the landscape and masonry
passes, including the extra ground and water where the new beds refine
the mesh. A vertex takes 40 bytes and an index takes four. All measured
site and fitted wall tables were identical within each pair.

| Mean per island | Original | Revised |
| --- | ---: | ---: |
| Masonry triangles | 199,566 | 182,677 |
| Masonry bytes | 19,921,526 | 17,874,275 |
| Ground, water and masonry triangles | 573,626 | 562,095 |
| Ground, water and masonry bytes | 32,125,139 | 30,249,917 |

The largest increase was island 12 with 9,694 more triangles and 199,608
more bytes across the three batches. Across the 463 roofs in the paired
survey, all 11,112 corners on the undersides of the timber beam ends
lay inside the supporting walls. The smallest inset was about 0.65 m.

The bridge checks sample 31 points across each end. The deck solid has
no intermediate supports. On `5b3b09f` island 10, one longitudinal bearer
of the 24 m crossing cleared the ground by more than 1 cm over a
continuous 17.45 m when sampled every 5 cm. This remains a construction
limitation. A future trestle needs a surveyed footprint in the stream
and the same contact for movement, sight and art.

## Dressed channels on locally refined beds

At a flow boundary, several fitted triangles can share a single
half-metre paving seat. On the original lining, island 13 had 18.22 cm
of air inside one such face and island 32 had 6.48 cm. The four corners
alone missed the change in grade. Both failures reproduced before the
change in river diagonals.

Check each proposed half against the fitted triangles as for a worn
road. Where either half loses its bearing, clip the actual bed triangles
to the inset stone, keep the measured lift above each and close the
outer edge into the joint. Internal subdivisions receive no side faces.
This affects only the masonry mesh. The channel height, water, contacts,
materials and number of draws stay fixed.

With this change over `48c598b`, `./lab check world --epochs --seed 0
--count 60 --stone-art --coast` in three consecutive groups of 20 checked
11,412 wall or rubble solids, 1,635 roofs and 104 crossings. The peak
remained on 58 at 209,392 triangles and 20,515,224 bytes. The original
triangle-centre and corner checks also passed on 13 and 32 with the
new rock profiles. These are portable geometry checks.

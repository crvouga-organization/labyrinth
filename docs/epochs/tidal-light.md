# Light on the water

A sailor looking almost along the water sees a broken image of the sky
and the opposite bank. Looking down between two piles reveals more of
the bed. The [Fresnel equations for dielectrics](https://pbr-book.org/4ed/Reflection_Models/Specular_Reflection_and_Transmission)
give about 2% reflection at normal incidence for air and water. The share
rises sharply at grazing incidence. Each patch of tilted water sees a
different part of that sky. [Finch on water at two scales](https://developer.nvidia.com/gpugems/gpugems/part-i-natural-effects/chapter-1-effective-water-simulation-physical-models)
informs the separation of the moving mesh from finer optical slopes.
[Bruneton, Neyret and Holzschuch](https://doi.org/10.1111/j.1467-8659.2009.01618.x)
show why a pixel covering many ripples still needs a broad reflection.

The shallow return depends on light travelling down and back through
the water. [Beam transmittance](https://pbr-book.org/4ed/Volume_Scattering/Transmittance)
falls exponentially with the path through a uniform medium.
[NOAA CoastWatch on shallow water](https://cwcaribbean.aoml.noaa.gov/bilko/module7/lesson4/)
explains why a pale bed can be visible through blue-green water while
red light has already been lost. A cliff and a shallow flat give
different returns. Use the measured depth at each corner.

A stream carries short disturbances downstream. Overlap two short
intervals of advection to limit stretching across a change in velocity,
following [Vlachos on flowing normals](https://advances.realtimerendering.com/s2010/Vlachos-Waterflow%28SIGGRAPH%202010%20Advanced%20RealTime%20Rendering%20Course%29.pdf#page=24).
A pool at rest can still receive rain. [Measurements of rain on waves](https://doi.org/10.1029/2020GL087287)
show the increase in short, widely spread slopes as impact rings develop.
These references inform the method. All material inputs come from the
existing Labyrinth workshop and the mounted chart.

## Owners and limits

* [Land](land.md) owns bed and stage in metres, surveyed velocity and
  shelter. [The fitted coast](coast.md) owns the shared wet triangles.
  `WaterFlow` packs current in the boat frame in 0.025 m/s steps, fetch
  and agitation in fractions of 255. The storm and the chart retain
  their own clocks. The red sounding is signed, in 1/64 m steps from
  −2 to 127/64 m. The green palette retains a coarser indication of
  deeper water. Blue 0–63 records impact on a protruding joint. Old
  charts lack the signed sounding and current.
* The workshop supplies a periodic 256² slope, height and breakup field.
  `DistrictCoast` fits a 512² view of fixed terrain with quarter-metre
  heights above sea level. Its zero border represents open water.
  `DistrictView` supplies the wind in m/s, seconds, rain fraction, sun,
  cloud travel and lamps. Use the sky and cloud projection already in
  the district. Only view-dependent optics and filtering use the eye.
* The water fragment owns the appearance alone. The opaque depth-writing
  pass has no scene colour, submerged image, actor wake field or measured
  sediment concentration. Bed visibility and suspended fines are optical
  approximations. Preserve the vertex path, shadow and depth passes,
  boat and foot contacts, fish motion and the bank exactly. No second
  clock, geometry, render pass, texture allocation, shader variant or
  live survey. The [M5 gate](../performance.md) remains 16.67 ms over
  the whole four-player trip.

## From a corner to a pixel

Keep the family selected by the packed integer coating. In the Web
translation an extra vertex assignment of `6u` travelled through a
float as the subnormal `8.40779079e-45`. Losing it sent water to the
stone path. A negative control sets only this family to zero.
Compare with the correctly dispatched old material as a second control.

* In the sea, two filtered slope fields move along and across the wind.
  Apply the pressure phase from `Conditions.GustAt` in landing metres
  and seconds. The measured fetch suppresses the long train quadratically
  and the short one linearly. Resolve individual rain impacts only while
  the pixel footprint is small enough and agitation is low.
* A channel uses those two reads for overlapping advection. Each phase
  spans 1.28 s and resets when its weight vanishes. A stagger across the
  water prevents the entire reach from changing together. Along a crest
  the clock advances at the base rate plus the dot product of current
  and stagger. Divide velocity by that sum to recover the measured drift.
  Each component is bounded by 127/40 m/s. Even with both components at
  that limit, the combined clock rate stays above 0.393 Hz in any wind.
  Advance each field to a different part of the tile while it is
  invisible. Odd offsets in a 256² tile visit 256 positions before
  returning. The offsets (57, 43) and (83, −23) texels have low
  autocorrelation across the four channels in the first eight resets.
  Fall and rock impact break the surface locally. No extra speed is
  added to the current.
* A bank can join a moving triangle to a still one. The two unrelated
  wave phases used to meet abruptly at the 0.01 m/s cutoff in
  `WaterFlow`. Interpolation can put a fragment between zero and the
  first nonzero speed code of 0.025 m/s. Only within that interval,
  taper both sets of slopes and crests to zero at the cutoff, using
  a smooth cubic in squared speed. This is an optical approximation.
  Rain rings remain independent. Wind on still water and drift from
  the first measured speed onward keep their full response.
* Estimate one point on the reflected ray from depth and elevation.
  Test that point against fixed relief. Where it clears the bank, use
  the same sky gradient and moving cloud coordinates as the sky shader.
  Near normal incidence the broad gradient suffices. The directional
  highlight uses the faded key. Each nearby lamp contributes a broken
  reflection in the existing light loop.
* In less than 1.55 m, displace the shore's soil lookup along an
  approximate refracted path. A vertical sounding overestimates the path
  to a rising bank, stretching grains up the face. Limit the view offset
  to 30 cm per metre of depth and keep the ripple displacement separate.
  Attenuate the red, green and blue returns at different rates. Height
  above sea level, agitation and rain stand in for suspended soil. Fade
  the bed out as the return weakens. At the waterline, use the grain and
  crest to modulate the wet edge within the fitted surface. On old pages
  the 2 m sentinel selects an estimate from the green palette, including
  its 45% inland colour mix. For those pages alone, use a sheltered
  optical exposure of 0.16 on raised water, halfway between the two
  limits in `WaterFlow`. Keep the old mesh displacement. There is no
  current to recover from those bytes.

The world span of a pixel selects a fractional mip for each periodic
field. Allow half the span on the slope textures, about two thirds on
the bed seen through them. A reset in one channel must never blur its
neighbour. The two wave samples use the existing trilinear array.
Resolving a reflection adds one cloud and one bank sample. The shallow
bed costs one more. The maximum is five water reads, as before, with
the second bank probe traded for the bed. The shared direct-light cloud
and shadow lookups still run.

The cheaper paths skip the bed at depth and fine reflection structure
when looking down. Neither changes the depth buffer. A single terrain
probe can miss a narrow spit or a second ridge. Submerged objects are
still occluded by the sheet. The fitted contact and rising silhouettes
of feet, fish, hulls and wakes remain with their existing owners.

## Checks

From an independent archive run the following checks in order.

```sh
./lab verify --contracts
python3 -B tools/assemblies/check.py
./lab ingredients test
./lab check world --epochs --seed 0 --count 20 --coast
./lab check presentation
```

Retain all seeds, including failed fits. Include mounted archive pages.
Reproject the original and candidate HLSL against identical packed
corners, clocks and camera paths. Inspect the deck, a steep shore, the
river mouth, a pool, a rapid and the lit landing. Hold the mesh fixed
and vary rain, wind and current separately. Rain should break up a
reflection on a still pool. Reversing a current should reverse drifting
detail and leave a separate pool unchanged. Removing the impact byte
on the same rock should change only the disturbed patch. At full
horizon fade, reversing the key must leave water unchanged.

Compare dry pixels, coverage and the depth buffer for changes. Compile
the ordinary, cutout, depth, shadow and lamp variants and compare
texture reads and timings. Software raster studies can expose seams,
pulsing and relative cost. The matching browser build, live mix and
M5 frame intervals need separate review.

For an optical speed check, place two sheets side by side at 1 cm per
pixel in an orthographic view. Hold depth, lighting and time samples
fixed. Change only the current on the left. Track the moving detail by
correlating successive differences at 25 Hz for 66 frames. This crosses
two phase resets. In the software study of (1, 0.75), (−1, −0.75) and
(−2.25, 1.5) m/s the largest error over a four-step interval was
0.0083 m/s. The other pool and the depth buffer stayed byte-identical.

Check the same spot at the exact phase interval. On a seed 7 rapid, the
first version carried detail at the right speed but repeated the same
foam every 1.28 s. The correlation between brightness differences one
period apart was 0.989. With the texture offsets it fell to 0.012. At
two periods it fell from 0.998 to 0.011. The test uses 66 frames of the
same submerged patch at 25 Hz, with no change to geometry or camera.

To check the filter, render the same views at 1280 × 720 and
2560 × 1440. Average four fine pixels in linear light. For a slope
tile 256 texels wide, test factors 96, 128, 192 and 256 times the
pixel footprint and the spatial frequency. Across ten views, 128 gave
the smallest RMS error in displayed brightness in seven. In the other
three it was within 0.06 levels of the best. In a separate experiment,
substituting the ground shelter map for the cloud probe cost the pools
their moving image of the sky. Keep the fitted terrain and cloud
reflections, together with the shared shadow on the bed.

Keep the ripple and gravel samples in full precision. A reduced
precision translation rounded the coordinates together with their
results. At island distances this produced square patches. Test the
same twelve views with relaxed precision on the water and a separate
run rounding both normal and colour inputs to binary16. Across
5,081,409 wet pixels, 759,036 differed from full precision by more
than twelve display levels in some channel with half results. After
protecting the three reads, 17 did. Rounding the inputs as well
raised that count to 26. All 24 ordinary proxy programs retained
identical generated GLSL ES and Metal source. The reduced precision
test is a translator stress case. Check the generated Web program
and the sea in motion on the device.

To check that join on seed 17, keep the trout on route 450 at tick
10800. Compare three views above it on each of the original mesh and
the fit from `bc8f419`. For each adjacent pair of visible water pixels
that straddles the cutoff, measure the largest absolute change in
an eight-bit colour channel. Tapering the response lowered the mean
from 11.40 to 1.83 levels over 7,707 pairs. Adjacent water in the
same slow reaches averaged 2.15. Over 381 views on 45 charts, all
357,562 changed pixels were inside the interpolated speed interval.
Depth, visible skin and surface geometry stayed fixed across materials.
The five wet fragment programs added eight SPIR-V instructions each
in the proxy, with no extra texture reads or branches.

The first offline comparison used the district at `1fa9051`, Mesa llvmpipe,
two rendering threads on a Ryzen 9 9955HX and 1280 × 720. Alternate
the programs at each instant, warming six pairs before timing 34 pairs
per pose. Across eleven views with lamps, median process CPU time for
the water draw fell 13.5–24.0% from the correctly dispatched original.
At the deck the median fell from 61.9 to 49.9 ms. Elapsed p99 rose in
the night and close rain views. In a separate 28-pair comparison over
nine views without lamps, median CPU time fell 16.2–27.4%.

Compare also with the original failure. With lamps, the new material
took 24.0–54.7% more median process CPU time than the cheaper path
with a lost family, over 28 pairs at each of eleven poses. All runs
omit depth writes and time only the water draw. The host was shared.
Check the launch, close rain, open sea and sunset on the M5 before
acceptance. None of these timings establishes player performance.

A separate run with the taper repeated those same controls and sample
counts. With lamps, median process CPU time fell 12.9–24.4% per pose
against the correctly dispatched original. The deck p50/p95/p99 fell
from 45.86/48.68/50.47 to 36.63/41.26/41.74 ms. Without lamps, median
CPU time fell 15.3–26.6%, while elapsed p99 rose in the rainy pool and
ocean storm. Against the lost family the cost rose 22.3–68.6% with
lamps. Isolating the taper itself, the median per-pose change in CPU
time was −1.2% with lamps and +1.3% without. These are still software
draws. Compare only paired timings within a run.

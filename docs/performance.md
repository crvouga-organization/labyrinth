# Frame time on the M5 MacBook Air

The release requirement is **60 FPS sustained**, a **16.67 ms** frame budget,
on the player's Apple M5 MacBook Air. Measure optimized Metal gameplay at
the reviewed resolution and quality with the live mix. Cover four connected
players and a complete trip out and back. Keep the busiest harbor view,
the first turn into the works, a loaded shortcut and the homecoming in the
measurement. A good average can hide an unplayable street.

## Measure the browser game

Keep the Air offscreen with speaker output muted until the player schedules
a display test. Use the [WebGL rehearsal](../tools/browser/README.md#profile-the-web-player-on-a-linked-m5-air)
with a matching private player and authority. Time the complete trip with
the captain on the M5 and three guests on the controller. Verify Chrome's
actual WebGL renderer, drawing buffer, CSS viewport, device pixel ratio,
seat count, chart digest, admission, stow and six-second tail. Repeat the
same seed, route and guests on both revisions. Include a separate detailed
pass for CPU, GPU and geometry, then record pictures and the live mix.

Group arrival intervals by action as well as across the whole trip. Count
missed 60 Hz slots by rounding each difference of successive draw-bearing
animation timestamps to the nearest number of refreshes and subtracting
one, bounded below by zero. A callback can arrive late and still submit
before the next refresh. Keep the raw late arrivals and the animation
timestamps. An exact five-second window can contain 299 intervals after
boundary jitter. Report its count and crossing time alongside the missed
slots. Offscreen tests cannot verify display scanout or input-to-photon time.

The browser's CPU span covers the animation callback that submitted draws.
The GPU span begins at the first draw and ends when that callback finishes
submitting work. Reject disjoint or pending results. Keep their actual
sample counts. Triangle totals include shadow and screen passes. Inspect
the viewport sizes carrying geometry to distinguish internal 3D resolution
from UI and canvas dimensions. Chrome heap figures exclude GPU memory and
do not describe the entire WebAssembly process.

On a tiled GPU an elapsed query can include the wait for the next
submission. On deck the first draw usually updates the cloud map well
before the world camera starts. Skipping it can move the beginning of
the query by several milliseconds. When attributing work to clouds,
keep that draw in every version. Close its query straight after the draw
and measure the remaining passes separately.

The Web launcher requests premultiplied alpha while retaining the
loader's high performance GPU preference and disposable drawing buffer.
[Chromium's drawing buffer](https://github.com/chromium/chromium/blob/main/third_party/blink/renderer/platform/graphics/gpu/drawing_buffer.cc)
can require a staging texture and a conversion on presentation when the
compositor supports scanout and the canvas asks for straight alpha. The
final game image is opaque. After changing the overlay or scene copy,
read the default framebuffer at the end of the drawing callback and
check that every pixel still has alpha 255. Include settings, the deck,
both boats, the market and dialogue. Keep these readbacks out of frame
measurements. Offscreen timing alone cannot establish a scanout saving.

### Check motion between room updates

At 30 Hz the browser keeps sending commands even at rest. Each send owns
one 30-byte packet. Keep the four floats at their original precision and
the action at four bytes. Compare every byte with the original stream
writer in `./lab check room`, including signed zero and a pending send.
When measuring allocations, count the sender separately from the room
reply. Earlier decoded snapshots can still be on screen.

A tap can begin and end between two commands. The keyboard reader
checks [press edges](https://docs.unity3d.com/Packages/com.unity.inputsystem@6.7/api/UnityEngine.InputSystem.Controls.ButtonControl.html#UnityEngine_InputSystem_Controls_ButtonControl_wasPressedThisFrame)
as well as held directions. `Controls` remembers one unsent step using
the heading at the time of the input. Current movement takes priority.
Once a hold has sent a command, releasing it stops the next step. Focus
loss, a change of seat or a missed command for lack of room credit
clears the unsent movement. Button actions keep their existing order.

In `./lab check controls`, move a one-frame tap across the command
boundary at 60 to 240 Hz. Turn on release and check the command count,
direction and action. In Chrome compare the arrival of physical key
events with the walk vectors sent on the socket, then confirm movement
on the next replies. Include a tap shorter than a display frame, the
end of a held walk and replies arriving together.

On the home ship compare successive world camera positions with the
deck motion setting at 100%. Count repeated positions and inspect the
elapsed seconds sent to the wind shader. At a crest two positions can
round to the same float. A series of repeats followed by a jump in
world time can be visible even with perfect refresh intervals.

The player uses [snapshot interpolation](https://gafferongames.com/post/snapshot_interpolation/).
During a browser poll, pass each accepted snapshot to the display in
order. A pair of replies can contain a turn. Drawing a straight line
between the endpoints would take the camera across the inside of that
corner. Keep the existing limit of eight replies per poll. The newest
snapshot owns input and actions, and each contact sounds once.

Deliver three to eight of the room's 30 Hz updates together. Also try
a burst followed by singles every half second. A 200 ms interruption can
end with seven replies in one poll. Dropping the first interval makes the
camera jump on arrival and stop before the next burst, even at 60 FPS.
While still or continuing a walk within 45 degrees of the held direction,
retain up to a full poll (eight ticks, 267 ms) of confirmed motion.
After half a second without a burst, reduce that allowance by one tick
per twelve back to the ordinary two. Count the fraction of the room tick
between replies when measuring the delay. This lets recovery continue
between updates at 60 and 144 Hz. Test 59 and 61 Hz as well. A batch
can arrive partway through the command tick. On the first frame of a
new batch after a pause, use the fraction since that boundary, with
at least a quarter of a frame of motion. Check the peak speed during
recovery and the delay after three seconds of regular delivery.

When walking starts, drop any queued pause at the same fixed position
and height. Keep actual steps in order, including the first one. After
a stop or turn spend extra steps at up to twice the usual pace, even
when the replies arrive after the key came up. Once the last confirmed
position is reached, wait for the room.
Looking and sending commands remain independent of playback.
Run `./lab check controls` for a stop, reversal, mouse turn, obstruction,
and launch arrivals in both directions. Use `./lab check room` to confirm
that consecutive replies still yield consecutive poses after a freeze.

The Web room consumes the bytes of a confirmed delta immediately.
Its private client can alternate between two byte arrays, keeping
the last good one untouched until the next passes validation. When
the length changes, align the prefix and suffix and clear the gap.
The snapshots used for display own their decoded values. Ordinary
clients, initial frames and repair packets keep their own storage.
Run `./lab check room` to exercise changes in length, bad replies,
backpressure, recovery and a rejoin. Compare managed memory growth
between collections while standing still with the same crew.

### Check the scene resolution

The private Web player's page memory line includes `Preparation ms` and
`Longest slice ms`. These give the sum and maximum elapsed time in a
task between measurements or yields. Several slices can precede the
same frame. They include blocking driver calls. Browser scheduling, network
and other work outside these spans still count toward total startup.
Compare with the program calls in the same run before attributing a slow
frame to shader compilation.

Every 300 presented frames a private validation player records average
and peak wall time in microseconds. `Room` ends with the current snapshot.
`Listener` includes animal observation and listening. `Upload` includes
the guardians and crowd. `Contacts` covers the small contact map and
the ground cover it moves. `Water` ends after wakes and splashes. The
time after the panel and before the camera begins is separate from
`Camera`, which runs between the two render pipeline events. Older
nine-part samples include that gap in `Camera`. These are elapsed spans
on one thread and include waits. Use the GPU query for graphics time.

F3 measures each presented interval but refreshes its text twice a
second. Count renderers and test their visibility only for that refresh.
Toggle the panel while standing on deck, walk off the ship, then close
and reopen it. The worst interval and p95 should still include the
frames between counts. Compare the `Panel` span in alternating windows
with and without the label. Keep it closed for ordinary measurements.

Select **High** on both builds for a fixed comparison. The Web player
sets the [Universal Render Pipeline render scale](https://docs.unity.com/en-us/engine/6000.0/manual/render-pipelines/universal-render-pipeline/urp-reference/universalrp-asset)
when the camera dimensions change. Through 5.76 million pixels High uses
the whole window. Above that budget it multiplies both dimensions by
the square root of budget divided by area, up to 0.95. The pinned renderer
discards smaller departures from full size. A 5120 × 2880 canvas should
have a 3200 × 1800 scene, the ordinary shadow passes and full-size UI.
Check the actual geometry viewports on a detailed run. Report the 5K
control and any adaptive results separately. None of the four fixed
grades depends on the route, frame rate, device model or browser identity.
Leaving the district restores the prior scale.

Use two multisample points per pixel for the Web loading page.
This matches High and Auto. Changing to four and back for a voyage
can allocate a new set of full-screen colour and depth buffers twice.
Ultra keeps four during play. Record the dimensions, formats and
sample counts from WebGL at admission and at the next landfall.
Keep canvas size, scene scale, light and crew fixed for the comparison.

**Auto**, the default, starts with High. It follows the
[WebGL recommendation to budget the back buffer](https://developer.mozilla.org/en-US/docs/Web/API/WebGL_API/WebGL_best_practices#consider_rendering_to_a_smaller_back_buffer)
for the scene alone. It keeps the same textures, shadow range, sample
count, projection, interaction and full-resolution interface. The usual
level-of-detail rules use the new pixel height to select meshes.
`AutoResolution` normally measures unscaled frame intervals over at
least 450 ms and eight frames. It excludes the longest interval.
A gap of at least twenty seconds, or a quarter second away from the
focused window, restarts the measurement. Ignore the first gap of
250 ms or more in play as well. Count subsequent gaps if less than
450 ms of ordinary frames have elapsed since the last one. Otherwise
a renderer running below four frames per second could stay at full
resolution forever.

The room's silence limit is twenty seconds. A foreground canvas can
stay below one frame per second without losing the room. After a gap,
allow two extra samples for a short burst followed by good frames.
Three consecutive intervals over 25 ms can trigger a
reduction if the trimmed average exceeds 100 ms. At 500 ms or
more go straight to the smallest permitted size. At 2560 × 1664
even perfect scaling with pixel count would still cost 70 ms there.
Use ordinary frames to time a prompt return to full detail once
the scene sustains 60 Hz. A failed increase still backs off.
Check a steady 310 ms clock with and without pixel cost,
alternating 190 and 330 ms at full size, consecutive delays of
several seconds on a focused canvas and isolated pauses. The
usual early decision takes six consecutive intervals over 25 ms.
Also count repeated misses interleaved with good
frames. For that decision cap each cost at two refreshes and count
shorter frames in full. From five samples on, a deficit of 2.5 refreshes
after excluding the worst interval can trigger a reduction. A normal
window within 12% of budget by this measure uses the capped average,
so a pair of unrelated long pauses cannot dominate it. During the first
two seconds of a trial, three consecutive late intervals or five
consistently expensive frames can reverse the increase.

A sudden drop to 10 Hz can cross two measurement windows. Outside
the pause check, count runs of three frames that each take at least
2.5 refreshes (41.7 ms). Use the shortest of the three to estimate
the required reduction. Two isolated stalls cannot trigger this rule.
After a reduction, check for three more consecutive intervals of at
least 1.75 refreshes (29.2 ms). This catches a view still taking two
refreshes despite a few milliseconds of variation in callback times.
Two late frames followed by smooth play leave the new size alone.
At the lowest size keep the ordinary windows for checking a cap.
If even that estimate needs half size or less, go directly to half size
on a dense display. This holds during an increase too. In ordinary
conditions reduce by at most four sixteenths at once. On a dense
display it tries half size before going lower. If frames are still too
slow, it can use seven or six sixteenths of each dimension. A 2560 × 1664
canvas can reach 960 × 624. Always preserve at least the area of 960 × 540
pixels or the entire window if smaller.
On a 60 Hz screen, both 29 ms and 19 ms of work can take two refreshes.
If even the lowest resolution stays at the same pace for two windows,
restore the sharpest size that achieved it and wait for a change.
Allow 3% variation when comparing costs, or 5.5% below half size where
a small speedup costs more visible detail. When a cap changes, compare
again using the next complete window.
Recovery tries one step at a time. If the new size starts missing
refreshes within 4.5 seconds, normally drop one step and double the
wait before the next attempt. On a failed quick return, include any
time left in the four-second trial. Cap the total at 48 seconds.
A mildly late window costs a second
of recovery per extra refresh after the longest interval is excluded.
This lets occasional pairs of slow frames interrupt recovery without
erasing it. An actual reduction clears the accumulated time. Once the
larger size holds, the following step needs at most 4.5 seconds of good
frames. A plateau ends as soon as frame times meet the budget,
including a change from 55 to 60 Hz.

If frames remain late even at a floor below half size, a temporary
overload can leave the view soft long after it clears. Without a recent
smooth view, allow the first four increases their usual four seconds
each at 60 Hz. After those
four steps, a second of good frames can buy the next step even at
vsync. A reduction, a pause or a fixed cap cancels this faster return.
It cannot shorten the wait to retry a failed size. In the portable
burst check a 2560 × 1664 scene returns from 960 × 624 in ten steps
within 26 seconds. Repeat with a slowdown at the fifth increase.

When a full-size view has held for five good seconds, remember it
for nine seconds through a burst. When a cut reaches the floor below
half size and frames meet the budget again, try one step after 1.6 good
seconds, then one every 0.8 good seconds. The burst can end during the
cut itself. Test each of the first ten frames after the cut. A longer
burst can give the same frame rate at two sizes. Hold the sharper
picture while that rate lasts. At half size or below, the nine seconds
still run down during this wait. Try a quick return only if the rate
changes in time for the first trial. Compare two seconds at 30 Hz with
ten seconds under the same cap. A late window on
the way up, a pause or a gap of 1.6 seconds between increases ends
this quicker return. A failed trial still doubles the wait. After
an increase, require 24 seconds at full size before remembering it
again. Once full size holds for 24 good seconds, retire the penalty
for earlier failed trials there. At smaller sizes the next successful
increase can do this. At full size there is no next increase. Check
a two-minute load that misses budget only at full size. Remove it,
wait for the next trial, then interrupt after six or thirty good
seconds. Only the second case should earn a quick return.

The portable check covers a short interruption after eight
smooth seconds, a recurrence, sustained load and a failed first step.
At 60 Hz the short case must return to full size within 11 seconds.

A shorter run at full size can end as more seats join. Three good
seconds let Auto remember that size for six seconds of disruption plus
the four seconds of a normal trial. After a fall of at least six steps,
starting the return within this window earns a shorter wait on the
third increase. Allow four seconds each before the first two increases,
two before the third and four to confirm it. Then two good seconds can
buy each remaining step. The existing faster returns still apply.
A pause, a cap or another cut ends this climb. One exception matters
after a brief overload on a previously smooth deck. A quick first
increase can fail while the load is still high. If that takes the
view back to the same starting size, pay the entire retry delay and
give the rejected size a full trial. Once it holds, allow the shorter
wait before the third increase. A second failure cancels the climb.

In `./lab check presentation`, reject the first increase from 960
to 1120 pixels wide on a 2560 × 1664 canvas. Check the first ten
seconds for early retries and the return to full width within 38
seconds of rejection. In a browser, compare a temporary increase in
pixel cost with one that recurs as the image gets sharper. Record
missed refreshes as well as time below full size.

A single costly allocation can disappear from the mean. Watch the
first 200 ms of each increase. If two consecutive increases each
coincide with an interval over 25 ms, cancel the faster return.
Keep the current size until the ordinary timing rules change it.
Test the same overload after four and eight seconds on deck, a fall
to ten sixteenths, delayed load at the third increase and a pair
of expensive resizes. Cover both the first half minute of admission
and steady play. Recording only after the last guest joins can miss
most of the time spent below half size.

The same interruption can end just as the picture reaches half width.
Allow the same cautious return above the floor if the previous reduction
did not improve frame time beyond the plateau tolerance and one window
forced another reduction to half size or below. A gradual, effective
reduction still takes the ordinary path. Test 18 consecutive 26 ms frames
with and without an earlier stretch of smooth play. Only the proven view
should try a larger picture in the first three seconds. Check all eight
steps, then repeat with a slowdown on the first one.

CPU stalls, background scheduling and display caps can also
affect these intervals. This feedback cannot measure GPU cost directly.
The portable `presentation` check varies those inputs at a fixed pixel
count and tests the small-window floor separately.

When Auto reduces the scene, the final enlargement softens textured
surfaces. For buildings and fittings, narrow the texture gradients by
58% of the lost linear scale up to a 29% reduction. At half size or
below the texture footprint is 71% of the usual width, a
[mip bias](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Texture-mipMapBias.html)
just under half a level toward more detail. The original scale and all
fixed grades keep the usual footprint. Inspect the wood on deck and
the plaster in the shop while moving. Look for sparkling seams and
check that the cut and the wood grain stay together.

Measure projected detail with the height of the 3D target. Unity's
[camera height](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Camera-scaledPixelHeight.html)
accounts for dynamic resolution. The separate URP render scale still
applies. The pipeline truncates the product to whole pixels. Use one
focal length for terrain detail, the minimum width of rigging and the
width of blades and flower stems. For a 5K canvas drawing 3200 × 1800,
check that the world span of a pixel at one metre is the same as at
native 3200 × 1800. Check thin lines moving against the sky and watch
the cost of the extra grass coverage on a bank.

At 87.5% of the canvas dimensions or below, Auto replaces the last
[URP scene copy](https://docs.unity.com/en-us/engine/6000.0/manual/render-pipelines/universal-render-pipeline/customizing-urp/render-graph/blit).
The interface still goes on afterwards. The filter borrows the idea of
combining enlargement and local sharpening from
[AMD's contrast adaptive sharpening](https://gpuopen.com/fidelityfx-cas/).
Our shader moves the sample a little closer to its texel centre and
sharpens against four neighbours. It limits undershoot to the smaller
of 3.5% of local range and 8% of the darkest linear value per channel.
At 87.5% through half size the edge gain is 0.60. Bilinear filtering
can soften thin lines even at the first step. Below half size, draw
samples closer to their centres and taper the edge gain to 0.45 at
37.5%. A zero reduction leaves the bilinear reference untouched. Check
the same turn with and without this copy. Watch thin lines against the sky and dark
timber against the water. Count the full-size draws to catch a second
copy or a change to the overlay. The [compiled shader check](../tools/browser/README.md)
exercises the filter independently of the game.

### From triangles to shaded pixels

The offline chart supplies the original faces, dyes, panel cuts and
weathering facts. After reduction, `Shape.GroupFaces` groups triangles
whose three corners agree on the scan and material family. Bare and
painted timber, plaster, iron and cloth use the same shading equations
with constants for the known inputs. Canvas and laid rope share a scan.
Each face still supplies its cut, dye, shelter and rope detail.
In a mixed mesh require at least 4,096 cloth triangles to split the draw.
The rigging over the deck qualifies. Most scattered coils stay with their
surroundings, including at distant levels. Check a mixed iron eye at
that boundary in `CheckRigging`. Glass, openings, basins, the mill wheel
and mixed triangles keep the general path. The vertex buffer, contact
field, depth and shadow passes stay shared. Small groups stay together
to bound the extra draws.
`LevelChecks` changes one corner, checks the winding and order in each
range and checks a homogeneous wall and a tiny mixed patch.

Use the same grouping for the woodland shop and launch hull. Keep the
original local coordinates and one transform each. The lamp still needs
the general pass. The shutters beside it can cover most of the view.
Check the lamp, boards and hinges with `CounterChecks`. Compare frame
intervals and GPU time while boarding and facing the shop window on
foot. At the same resolution, check for changes to colour, lighting,
depth and shadows. Count pixels by finish in a separate diagnostic run.
Readback stalls the browser and invalidates that run for timing.

Each finished `Shape` measures its local bounds in metres once. The
spatial cut, level selection and mesh upload share that measurement.
Measure each reduced level separately. The uploader keeps one array
for mixed indices and records one byte per triangle while counting the
finishes. Use those same decisions to scatter indices in face order.
Both individual groups and the combined range end within `Faces.Length`.

On Web, `DistrictModels` owns the incoming corners for a chunk or
court and a separate page for each level of a cut piece. Preserve the
face order and seams of the complete surface. Finish uploading all
levels of one piece before the next one borrows those pages. A rejected
level aliases its predecessor. Deferred levels keep their own arrays.
Use `CornerCount` for reduction, material selection and upload. An
interrupted upload owns every handle it has received until the complete
group passes to the district. In `./lab check surfaces --assets DIR PIN 7`
interrupt a wide cut, check for leftover handles and try it again.

In `./lab check presentation`, put a distant pane and three invalid
indices beyond the end of a smaller wall. Check the cut, bounds,
shader choice, ordered triangles and reduced wall. Across islands,
compare uploaded corners and active indices byte for byte. Count
allocation traffic during loading separately from peak browser memory.

The same corner goes through `Displaced` for colour, depth and shadows.
Test the old paving cut before branching into the two wind calculations.
Combining the tests in one expression made the generated GLSL require
both the cloth and stone material codes on the same vertex. Use the
[browser paving check](../tools/browser/README.md#find-what-a-frame-spends-its-time-on)
on the translated programs. A rigid wall, timber and a character's bind
coordinates all stay fixed when the wind blows. Leaves, cloth and the
apparent width of distant cords still use their own measurements.

Only mixed batches need an extra copy of the indices. Unity requires
[disjoint submesh ranges](https://docs.unity3d.com/2023.2/Documentation/ScriptReference/Mesh.SetSubMeshes.html).
Their last range covers all the triangles. The [material pass switches](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Material.SetShaderPassEnabled.html)
use the shader's LightMode tags to draw that range for depth and shadows,
and only the smaller ranges for colour. Compare the masked and colour
draw counts, submitted triangles and actual shadows at the same camera.
Missing occluders and extra copies of the geometry both fail this check.

The panel cut distinguishes a pane of glass from an opening in a
thick wall. An opening takes the unit face normal for shadow bias and
can receive light from behind the face. A dressed wall keeps the
geometric normal for bias and uses the scan normal for lamps. Both go
through the same shadow filter and lamp loop. The pane keeps its own
reflection. All three share the final haze and film response.

During a cold launch, record the time in the player's existing
[WebGL status queries](https://developer.mozilla.org/en-US/docs/Web/API/WebGL_API/WebGL_best_practices#prefer_khr_parallel_shader_compile).
These calls can wait for a compile or link. Compare the translated
fragment programs with and without lamps. Each should contain one
shadow filter even when it handles both walls and openings. Hold the
camera and material fixed, vary the sunlight and check the sill, jamb,
wall, glass and the room seen through the opening. Repeat under a lamp.

The [timber scan](../tools/ingredients/Materials/README.md) has seven
planks across two metres. The normal map contains steep slopes on each
side of the photographed seams. Sampling across them put two broken dark
lines *inside* a fitted deck board. `Dress` keeps its old physical panel
width, selects the grain inside one photographed board and supplies its
own texture derivatives. `WeatheringChecks.BoardCuts` reads the packed
relief at 256, 512 and 1024 texels and checks both the cuts and adjacent
joints. The fitted nails, caulking and actual contact surface stay put.

For the near bushes, herbs and reeds the Web camera first lays down
the bent cards with their cut edges. Use [the same alpha to coverage](https://docs.unity3d.com/6000.0/Documentation/Manual/SL-AlphaToMask.html)
in both passes. This includes the gaps in bracken, the lip at the root
of a herb and the moving edge of weed. Bind the whole colour target.
Partial colour masks cost more on the Air in the harbour test. The
second pass keeps the [samples at the recorded depth](https://developer.apple.com/documentation/metal/calculating-primitive-visibility-using-depth-testing)
and shades them with the relief, sunlight and lamps. Check every
sample in a fixed view against a single pass, also in silhouette
against water. Compare both a thicket and an open view. The extra
vertices cost time even where the leaves barely overlap.

Check the vertex textures in each linked program, including the depth
and shadow passes. A sampler can disappear if its only output goes
unused in the fragment shader. On Chromium a missing
[uniform location](https://developer.mozilla.org/en-US/docs/Web/API/WebGLRenderingContext/getUniformLocation)
left Unity binding unit −1 several times per frame even at rest.
Shadows omit the canopy light lookup, distant crowns read it only for
colour and leaf scans skip the stone moisture lookup. Near trees and
plants need identical vertex programs for equal depth. Keep their
lighting inputs live in the first pass. Tree colour writes are
[masked](https://docs.unity3d.com/6000.0/Documentation/Manual/SL-ColorMask.html).
The plant pass keeps the same alpha and the lit pass replaces its tint.
The two-browser crossing counts invalid texture unit errors through
reconnection. Inspect coverage at the leaf edges as well as the count.

The WebGL depth pass reads the camera's culled additional light count.
URP can keep its additional light keyword enabled with an empty list.
An empty list or exposure at or below 0.30 selects the ground and
district programs without the lamp loop. The diffuse and glint terms
already have zero weight there. Flames remain visible. This follows
the same [specialization principle](https://developer.apple.com/documentation/Metal/using-function-specialization-to-build-pipeline-variants)
as the material groups. Check a torch entering and leaving the view as
well as daylight and lantern light. The sun, moon and shadows stay active.

The island's theme fixes the amount of snow or ash lying on a surface.
Weather can stop the flakes while the snow stays on the roof. Select the
[shader variant](https://docs.unity3d.com/6000.0/Documentation/Manual/shader-keywords.html)
without deposits only when both amounts are zero. Keep rain, wet wood,
roof shade and the light from the sky on either path. Start the
[shared programs](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ShaderVariantCollection.WarmUpProgressively.html)
during admission. Once the crew has its chart, warm the ground and
district finishes for that island with and without lamps. Check the
first lit view after sailing in both directions between climates.

Include both the visible and shadow programs for people, distant
trees, rocks and wildlife. A cold camera can ask for these alongside
the spray and the ground and district shadows in one browser callback.
Measure the cost of status queries on the first frame with the full
island as well as the time to reach it. The six seconds of warm-up
used to compare steady play omit this frame.

The small shadow beside a planted foot has a different bound. The
contact circle excludes an empty list. A vacant second slot means only
the first load can contribute. Give the shader this bound before it
enters the loop. Check a second person arriving, a full set of eight
loads, a lone sailor left on deck and the last person moving away.

A WebGL driver can also block the first draw of an unseen program.
The final exposure and AgX film curve in `LabyrinthFrame.hlsl` apply to
water, land, people and the sky. Evaluate the same polynomial in Horner
form and fold the constant saturation into the three output rows before
shading. Inspect the linked WebGL source for constant rows and check
the result against the original curve before quantisation. Keep full
precision on the bright shoulder. This follows Apple's [shader optimisation
guidance](https://developer.apple.com/videos/play/wwdc2016/606/).

`BrowserShaders` uses [progressive warm-up](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/shadervariantcollection/warmupprogressively)
during room preparation. Check both admission time and the first
encounters with cover, climbing leaves and tree shadows. Preparing
the unlit variant alone still left the scene copy to link during play
in Chrome. To match the [draw layout during warm-up](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ShaderVariantCollection.WarmUp.html),
draw its full-screen triangle with a black source into a private
4 × 2 target on the loading page. Check its link before the first
shadow atlas, even if the deck never needs the smaller image. Reload a crew
returning with the glass. Check for the river stones' shadows, then for
the stream and stones themselves on the approach to the ship. Trace
any remaining late status calls in the browser. Warming a variant does
not guarantee that every driver has finished all of its work.

On the first deck frame, Chrome also linked the cloud map and visible
sky together. After uploading the cloud volume, issue two private
[draws](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Rendering.CommandBuffer.DrawProcedural.html)
in separate loading steps. One uses six indices from the actual air
grid and the other uses the skybox's position input. Discard the 4 × 2
target after each draw. Check the links for `_LabAirGrid` and `_LabDome`
before the first shadow atlas and include their cost in admission.
Compare time to first input as well as the first two camera intervals.

Opening the live district used to paint a full dry sky at clock zero,
then start a strip of the real sky before displaying either. Now the
first camera sample uses the room's clock, rain, wind and eye position
after applying the chosen quality. Only a standalone `Finish()` needs
the default view. Check the very first picture on a night or wet
checkpoint against the first completed sweep, including reflections.

The sky used to draw a thirty-second of the environment map every frame.
The same map supplies the sky, water reflections and distant haze. A new
sweep uses the duration of the last complete sweep in island seconds to
aim for one map per 1.5 seconds, bounded to 32–96 strips. The first map
is complete at admission. Subsequent sweeps freeze their lighting and
strip count until all columns have been filled. The sun, moon, and shift
from `CloudDrift` still follow the current frame. Check for a step in cloud
lighting at handover, especially at dusk. Resolution, mip levels and
weather in the room are unchanged.

Advance the wind offset from the map the camera will actually see.
The frame that draws the last strip also shows the new sky. Using
the previous origin there advances the clouds twice for one frame
and then pulls them back. For a new map size, draw the whole map
with zero offset. In `./lab check presentation`, watch the first
map, both tile wraps and a resize during a sweep at 12, 30, 47,
60 and 120 Hz. Every column must still belong to exactly one strip.

Separate the clear sky from high-frequency cloud and sun detail, as in
[Hillaire's sky-view method](https://sebh.github.io/publications/egsr2020.pdf).
The scattering integral depends on the viewing direction, sun and mist.
Evaluate it at the corners of a 192 × 112 grid over the existing dome,
with more samples near the horizon. Adjacent strips draw the same grid
cells where they meet. Only clear-air radiance is interpolated. The
cloud march, sun halo, wind and rain still use the full map. The portable
presentation check compares both triangles with the independent CPU
integral at five sun elevations, dry and misty horizons, and the wrap.
Compare actual daylight, dusk, night and reflections on the same chart.

Sweep the camera past the join in the sky. At the
negative X axis, adjacent rays can have longitudes almost one turn
apart. In Chrome 159 on Mesa AGX, sampling the dome with literal level
zero left a dashed line two pixels wide through both cloud and clear
air. Rotating the sky mesh left the line in place. Flat colour and
manual bilinear sampling of the base level both cleared it. Use an
[explicit negative level](https://registry.khronos.org/OpenGL/specs/es/3.0/GLSL_ES_Specification_3.00.pdf#page=107)
to select the [base image](https://registry.khronos.org/OpenGL/specs/es/3.0/es_spec_3.0.pdf#page=173)
with linear filtering. The sea and other reflections still choose
their level by roughness. Check the opposite bearing for a displaced
line and the horizon for a change in cloud detail.

Keep the two triangles in each cell and share their corners with an
[index buffer](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/GraphicsBuffer.Target.Index.html).
`SeaAndSky` owns the buffer for the life of the island. A full map has
129,024 indices and 21,809 different corners. Each later strip uses only
the prefix for its width. Its first column still comes from the scissor
edge. In `./lab check presentation`, compare every index with the two
original triangles and check strip edges at both resolutions. In the
browser, time the sky draw separately. For a colour check, read the
same strip of the half-float target after each draw with the same light,
noise and wind. Exclude those readbacks from frame timing.

For the [volumetric clouds](https://www.guerrilla-games.com/read/the-real-time-volumetric-cloudscapes-of-horizon-zero-dawn),
use one set of sampling distances across the dome. Jittering each
ray separately made lit edges sparkle. Starting each ray half a step
inside the layer put bands across the horizon. Shell boundaries now lie
at exp(j / 56) − 1.4 kilometres from the eye. The 1.4 km offset
gives a 45 m step at the bottom of the layer. Twenty-eight samples span
1.6 km overhead. At most 46 cross the curved layer before the 14 km cap.
Multiply density by each shell's actual width before taking the
exponential, following the [sampling-rate discussion in GPU Gems](https://developer.nvidia.com/gpugems/gpugems/part-vi-beyond-triangles/chapter-39-volume-rendering-techniques).
Four midpoint samples still trace 852.5 m towards the sun.

Both paths through `Mass` read the broad red field at the base of the
64³ volume. Ask for level −1, which [clamps to the base level](https://learn.microsoft.com/en-us/windows/win32/direct3dhlsl/dx-graphics-hlsl-to-samplelevel)
with the billow sampler. A literal zero left bright arcs in Chromium
on Mesa AGX where adjacent rays skipped different empty shells. The
transmission stayed smooth. Changing just the broad read towards the
sun removed the arcs. Keep skipping empty shells.

To check this on hardware, compare the same deck view and day with
the same wind. For a reference, set densities at or below .001 to zero
and evaluate the four light samples even at zero density. In the sky
texture, subtract the mean of the two neighbouring rows from each
green value, average across the cloud and compare the strongest rows
with that reference. Check transmission separately in alpha. Inspect
the image in motion as the map changes. The [browser sky check](../tools/browser/README.md#find-what-a-frame-spends-its-time-on)
checks the translated lookups even on drivers that do not show the arcs.

The wind moves all frequencies of the original noise field together.
Use the first mip for fine curls. Between 4 and 8 km the step crosses
enough curls to fade to the green channel's mean (.477, deviation .118).
Approximate the remaining variation around the clipped edge by averaging
over ±.075 density at full fade. The larger shapes shift to their first
mip from 6 to 11 km. The broad pattern stays at full resolution.

In a CPU study of 99,000 rays with six cover values and three sun
heights, mean absolute error against a 144 by 12 sample reference fell
from .0041 to .0033 for direct light and from .0110 to .0101 for
transmittance. These are unitless model errors. Measure GPU cost
separately. `./lab check weather --seed 7 --count 2 --days 1` checks
the noise statistics, adjacent rays, a 17 m drift and obscured sky
at eleven cover values in eight locations against the unfiltered
144-step integral. Also watch for shimmer in water reflections.

At night compare the horizon, a wall in shade, a moving figure and a
lantern. [Jensen and colleagues](https://graphics.stanford.edu/~henrik/papers/night/)
distinguish the light arriving at night from what a dark-adapted eye
can see. The game keeps its stylized colour response. Below the horizon
the existing night weight gradually raises the diffuse sky contribution
by up to 3.5 times its original value, capped at .026 extra radiance,
and adds up to 35% to the moon. The ground returns a share of this light.
The grey card, lantern exposure, cloud map, time of day and gameplay
visibility are unchanged. The calculation runs with the sky survey and
adds no texture reads or fragment work.

At a low viewing angle a pixel spans a long, thin patch of sea. The
shorter wind waves used to disappear across the view as well as along it.
`LabyrinthSea` measures both screen derivatives in metres. For the 10.3 m
band the filter covers at least 1.53 times the shorter derivative and
0.29 times the longer one. The glittering bands use 2.55 and 0.55.
The remaining slope variance still broadens the reflection, following
[Bruneton, Neyret and Holzschuch](https://anato-data.inrialpes.fr/Publications/2010/BNH10/article.pdf).
The 47 m band, swell, waterline and boat motion keep their own sampling.
Compare the same morning from deck and launch, with the same shadow map,
checking for sparkling edges in motion and the depth of the hull at rest.

A mip of a volume averages time as well as space. At level three
the 128 × 128 wind tile has only eight of its 64 instants left. A
crest that moves far during the exposure disappears. Give each instant
its own [array layer](https://docs.gl/es3/glGenerateMipmap). Each
[upload offset](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Texture2DArray.SetPixelData.html)
counts 16-bit components, two per texel. Keep the original slopes and
phase centres. Blend the two layers either side of the requested time,
including the last and first at the turn. Leave the height and fold
volume alone. Streams and frozen water use the same slope sampler.

Increase the spatial blur from zero at level zero to 0.9 of a level
at 2.45 and above. In a matched Chromium study of the water beside
the ship on seed 8, this retained more horizontal ripple detail than
the volume without the sparkle of the sharpest layers. Keep the
lighting, camera and wind fixed between comparisons. Measure spatial
differences and changes between adjacent frames in the same water
patch. Look again while turning. Run `./lab check water twin` for the
loop seam, upload order and height at frames 0, 17 and 63.

Surface weathering used four evaluations of `Hash12` per smooth noise band.
Following the [GPU Gems discussion of noise lookup tables](https://developer.nvidia.com/gpugems/gpugems2/part-iii-high-quality-rendering/chapter-26-implementing-improved-perlin-noise),
`ScanTextures` prepares 256 KiB of linear R8 samples once with the material
pages. A bilinear read at the same cubic weights supplies the four corners.
The table covers integer coordinates −256 through 255 on each axis, then
repeats. Individual stains outside this range change. Built finishes,
ground flecks and the small-scale mottling of skin, clothes, hair and
coats share this table. Check the wrist in front of the camera and the
weave on a whole garment for visible tiling. Scanned wood, individual
board cuts and feather placement keep their own coordinates. Placement,
wind, water and the shared land colours still evaluate the original noise.

### Haze over the ground

The land uses [range-based vertex fog](https://learn.microsoft.com/en-us/windows/win32/direct3d9/vertex-fog).
Each corner samples the sky and the air along the actual ray to the eye.
Interpolate the added light and the fraction of ground light that reaches
the camera. Keep underwater absorption per pixel. Its red channel can
change substantially across a single triangle.

`./lab check presentation` compares the interpolated fraction with a
direct ray in rain and low mist at both reduced levels. Also check the
sunward ridge, a low horizon and the waterline in matched frames. The
numerical check covers transmission alone. It cannot catch a wrong sky
colour or a step between terrain levels.

### Preparing material arrays

Use [uninitialised textures](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Texture2D-ctor.html)
only where the uploader fills the entire base level and supplies or
generates every mip before first use. This includes the leaf pages,
the weather volume, the wind sea, maps of the hull, land and coast,
ground cover, paving, stone and the material lookup tables. Keep
linear samples linear and compare internal formats as well as sizes.
During a cold launch count calls and bytes for the first and second
writes to the same level. Include compressed images and array layers.
On a second crossing distinguish shared textures from new island maps.

In a cold Chrome join, trace WebGL `texStorage3D` by internal format,
width and slice count, from the loading page through the first minute on
deck. The six scan pages, 14 foliage pages and 28 materials each need a
colour array and a relief array. With BC7 and High, three sets of 256,
512 and 1024 texels had all been allocated before the first deck frame.
Each larger set included the smaller mips again.

On Web, `SurfaceArrays` prepares the requested size directly. BC7 uses up
to 1024 texels and RGBA32 up to 512. Low and Medium cap the resizable
surfaces at 512. The same strips decode from the same ingredient bytes.
Check for six allocations at the selected sizes, a complete mip chain,
no new uploads during the first walk, and stable memory between islands.
A [new array](https://docs.unity.com/en-us/engine/6000.5/script-reference/unityengine/texture2darray/ctor)
can skip its initial fill. Each slice must supply all levels from a
single texel to the selected width before the pair becomes visible.
Count calls to `compressedTexSubImage3D` on a BC7 host. At 1024 texels
the 48 slices, two maps and eleven levels require 1,056 updates.
A quality change still builds its replacement beside the displayed pair.
Time preparation separately from the network, shader startup and terrain.

While Unity fits the island, two to four browser workers unpack the
verified colour and relief images. Each job owns a copy of the coded
bytes. The page and worker [transfer the buffers](https://developer.mozilla.org/en-US/docs/Web/API/Web_Workers_API/Transferable_objects)
and reuse the finished storage after Unity takes the mip levels.
`SurfaceCrew` budgets 8 MiB per pair for queued inputs and results. During
loading it can borrow more while all pairs together are under 32 MiB.
These figures exclude worker scratch space and Unity's textures.

Only Unity uploads the arrays. A pair changes together. The loading page
returns to the browser between messages and waits for the first complete
set. Selecting another size discards unfinished work and retains the last
displayed pair. When the last pair finishes, the page terminates the
workers and revokes the script URL. A refused worker, lost picture or
timeout leaves the C# strip decoder responsible for the missing bytes.
Compare a cold room launch with workers enabled and disabled. Check the
number of pictures, browser elapsed time to the deck, managed heap and
the first minute of play. The texture preparation counter measures main
thread work, excluding the concurrent time in browser workers.

The [rANS decoder](https://fgiesen.wordpress.com/2014/02/02/rans-notes/)
in `SurfaceStream` keeps the coding tables, neighbourhood and grain
unchanged. Its nine weighted neighbours contribute at most 40 each.
The last context extends to 360 so every valid sum indexes the table.
Uncoded bands skip coefficient reads, retaining their grain. For BC7,
`SurfaceBlocks` accumulates covariance products on the first read of
each 4 × 4 block. Compare every emitted mip byte in both formats, including
the two maps on a cutout, before accepting a change in preparation time.

### Reading the ship and crew

For the Web player the family downloads overlap. One reader at a time
takes the bytes, checks the digest, and can return to the page after
each model, image or sound. Keep the column buffers within that family.
Read only the requested number of samples, even after a larger model
or a long sound. A completed model keeps its own indices and vertices.
Only the final, length-checked result enters the library. Abandon the
ship after its first model and load it again in the ingredient checks.

The browser checks its loading budget between outfits, then
between the preparations for the residents and wildlife. An individual
step can take longer. On the same island, compare the first loading
frame, time to control, longest callback and bytes allocated per family.
Check a missing outfit and cancellation before the last step. The
ordinary player checks run the same steps to completion.

### Loading the fitted terrain

The first hunt snapshot names the island, run and saved edition. The
room and the browser fit the same plan from that survey. During the
fit, `Pitches` keeps the fixed road, footprints and obstructions in
arrays. Only reservations change. Check a neighbouring eight-metre
tree tile only when the clearance reaches its edge, then test the
actual distance to each trunk. Where the survey offers
`IIslandLevels`, read the bed and water in metres without calculating
the rest of the surface. In a court, the same bed height serves the
depth, step and headroom tests. A cell clear for a radius of 0.98 m
also takes a radius of 0.78 m on the same survey. Check connectivity
independently for each radius. A traveller with empty hands may
enter a part the loaded party cannot reach.

Share the ordered road points between the pitch survey and the search
for footpaths to the road. Measure the total length in metres once.
The first equally close bend still wins. The hut's foundation and steps
only need bed and water heights. Compare them against full surface
samples across the timber plate.

Use `./lab check run hut 7` for repeated road queries, a new
reservation and both clearances at the entrance, gate and heart.
When changing the fit, replay the same charts and saved editions.
Compare the ordered trail bends, spot and den placements and the
reachable cells in both passes. Measure cold plan construction and
allocation separately from the first loading frame in Chromium.
Returning to the same run can reuse the plan and conceal this cost.

Unity runs [Web player C# on one thread](https://docs.unity3d.com/6000.0/Documentation/Manual/webgl-performance.html).
When the authority starts another hunt, the browser keeps the first
reply and its command together until the new plan is complete. It
can pause between pairs of road samples and groups of eight courts.
It checks the clock at each pause and returns to the display after
about 8 ms of work. An individual step can take longer. The previous
view stays available throughout. No more commands are sampled and no
other reply can overwrite the delta buffer. The socket remains open
and checked. Fitting a reply already in memory does not count toward
the network silence timeout. Normal decoding still
checks the transmitted edition. An initial join, including a restored
save, uses that edition directly.

Use `./lab check room` to damage the first reply of a new voyage and
hold its repair over three display frames. Check command credit, the
acknowledgement, the later replies and the returning seat. In `run hut`,
interrupt a fit and mount a saved edition while another fit is in
progress. Compare the finished trails, people, dens and way home.
In the Web player, time the last view of the old deck through the first
view of the new one. Include both the longest interval and the total
wait. A pause spread across frames can still make a voyage take longer.

The woodland hut has first choice of the walkable clearings. Score
each site when checking its route, before reserving any land. Draw
the random part of the score in the original selection order. On the
coast, a stranding must start within 120 m of the road. Project all
the bends into the north-up survey and extend their bounds by that
distance plus a grid cell for rounding. Keep the same row and bearing
order, measuring the true distance and testing the wave approach as
before. Pause every three approaches with at least 16 m of open
water. Each can test four different stranding positions.
`./lab check run salvage 7 8` also checks the excluded banks against
the road in world coordinates.

The search for a fishing site can sample 125 depths on each of 96
bearings. Pause every eight bearings with the best price so far.
Depth uses the same bed and water levels as the full surface. A
possible basket still needs the flow, channel and stones. The browser
fits the reaches one at a time before testing the banks. The water
renderer reuses them when the new deck comes into view.

For each of the six setbacks from the water (0.5 to 3 m), remember
the last bank position and the walk from the bench, including a
failed search. Several depths on the same bearing can use that bank.
The path is independent of depth and the obstacles stay fixed during
this search. Check the cord again for each basket position. Pause
every two new walks since each can try ten bends after a direct
approach fails. Compare every sample, the route, the bank and the
work done there with
`./lab check run fishing 7 8`. Include a dry bench and a working pair.

When a falling or rising wall forces a detour, run one
[breadth-first search](https://algs4.cs.princeton.edu/41graph/)
from the entrance over the remaining passages. Keep the wall only if every
previously reachable bay still has a way home and the detour passes
the length checks. A single walk uses the same neighbour order and
can stop as soon as it finds the starting bay. The hut check compares
the exact paths from all these bays before and after the walls move.

On the 0.4 m court grid, walking reaches every consecutive open
cell in a row once it reaches any of them. Queue the run once, then
look for connections immediately above and below. At a sloping gate
the height change across each step still matters, so test each edge
separately there. The hut check closes a wall and moves a single
opening through every row, checking the floor from both sides.

The 169 water corners in a flooded court read one list of fittings
in construction order. Foam extends 1.2 m from a fitting, beyond the
one-metre guarantee of the contact tiles. Keep the full court. Sample
bed height directly at the original metre stations. In `./lab check run`
compare the bed and flow with the full survey, check the winding of
both triangles per square and check foam against the complete building
list on two crossing lines.

Terrain edges, footpaths and people ask which twelve-metre bay owns
a point. Round each axis to the nearest bay as before, including ties
to even. The chart order decides the first occupant. Store those bay
numbers in a rectangle only when it costs at most four integers per
occupied bay. Sparse or empty charts keep their dictionary. Check both
sides of every edge, the edge itself and the shared corners.

For the four-metre building tiles, village obstructions and eight-metre
stone tiles, spread the row numbers before combining them with columns.
This avoids long chains on diagonals when the two halves of a 64-bit key
are folded together. The odd multiplier keeps row numbers distinct.

Use the same spread in the road, animal and ground cover indexes.
[.NET](https://github.com/dotnet/runtime/blob/v10.0.0/src/libraries/System.Private.CoreLib/src/System/Int64.cs#L96-L98)
and [Mono](https://github.com/mono/mono/blob/main/mcs/class/referencesource/mscorlib/system/int64.cs#L80-L81)
combine the halves by XOR. Without the spread, opposite sides of
many tiles fall into the same bucket. The full pair stays in the
key and the legs, tracks and obstacles in each tile retain their
survey order. Compare lane distance with a full scan at the shoulder.
Check ground cover, the animal clearances and the two directions
of the loaded crossing on the same chart.

Retain a one-tile border around rock bodies. An absent tile rules out
the entire contact search. An empty border tile still needs the ordinary
nine tiles in their original order. A new body can fill it while the
stones are being placed. Compare contacts on both sides of the circle
with a full scan, including a one-body buffer, in `./lab check cover`.
Exercise the same obstacles with `./lab check life` and the crew replay.

Web land preparation belongs to the requested run on the loading page.
On Web, measure the time from the end of DEFLATE to the chart
acknowledgement separately from the time to read the confirmed seat.
Submit the exact expanded bytes to [Web Crypto](https://developer.mozilla.org/en-US/docs/Web/API/SubtleCrypto/digest)
for SHA-256. Keep only JavaScript storage during the wait. Copy the
bytes and the result to the current heap together and compare the
result to the room's offer. A failed digest rejects the transfer. A
browser without Web Crypto computes SHA-256 in the player. Keep all
format, bank and survey checks. Exercise growth of the WebAssembly
heap, cancellation and bad input with
`node --test tools/checks/Room/browser.test.mjs`.

On a current survey, `ChartCodec` reads the little-endian banks directly
from the verified array. Every read must fit inside its own bank. Keep
the array until both island proofs finish. The Web reader checks an
8 ms budget between banks, within the atlas and every 512 KiB during
[managed SHA-256](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.hashalgorithm.transformblock?view=netstandard-2.1).
For the whole file and any bank at least 1 MiB long the Web player can
submit the range to [Web Crypto](https://www.w3.org/TR/webcrypto-2/#SubtleCrypto-method-digest).
The call copies its input before returning. The next poll reads the
digest into the current [WebAssembly heap](https://docs.unity3d.com/6000.0/Documentation/Manual/web-interacting-browser-js-to-unity.html).
Only the absence of this API selects the managed fallback for a large
range. A failed operation rejects the chart. The ordinary reader stays
synchronous. Publish and acknowledge only after the checks finish.

Run `node --test tools/checks/World/digest.test.mjs` for view offsets,
heap growth, cancellation and failure. `./lab check world --seed 7` tries
a shortened bank with both digests renewed, then checks a valid
round trip after clearing the input bytes. `./lab check room` rejects a
failure after a pause and checks that the crew cannot reuse that chart.

The first snapshot carries the edition after the crew offers. On a
current edition, pause between stages of `RunPlan.Steps` at about
8 ms of work, keeping the reader on that snapshot. Finish reading the
plan, wildlife and contacts before committing the seat. The ordinary
frame path and older editions use their synchronous decoder. In
`./lab check room` cancel a confirmed welcome while the plan is
opening. The same crew must be able to reclaim that pending seat.
`./lab check bridge` reads the banked welcome on the way to the
second island, with a damaged delta on either side of departure.

One call to fit wildlife routes can occupy the browser for a second
before the next yield. A five-millisecond budget around the call did
little for the crew at the cradle. Keep the old scene interactive after
victory or a wipe. Time the six seconds after stowing and the next
admission separately. Time spent reading the summary no longer shortens
the next loading screen.

An island can also cost time after it goes out of sight. On the Linux
Studio, thousands of WebGL buffer deletions in one frame preceded a
739 ms wait in the GPU service during a later buffer upload. One
possible cause is [deferred eviction in the Asahi buffer cache](https://fossies.org/linux/mesa/src/asahi/lib/agx_bo.c).
The trace cannot establish that cause or predict the macOS driver.
Compare the same crossing with four browser processes and keep the
latency of the other three seats in the measurement.

Once the old root is hidden, release meshes over 8,192 vertices
immediately. For smaller meshes schedule [destruction](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Object.Destroy.html)
over up to four seconds of game time. Unity owns the timers even if
admission is cancelled. A slow loading frame can group several of
these releases. Check the peak retained memory, last delete, longest
upload and time to draw the next island.

After requesting another run, find the first frame that draws only the
loading page. A continuation posted from Update can still run before
the same frame draws. Wait for the frame number to advance before
fitting routes, then check the elapsed budget even on a dry island.
The Web player starts one clock in Update. Shader preparation,
texture uploads, fitting the island, dressing the people and opening
the scene normally share 12.5 ms. Give the material and part arrays up to
three quarters of the remaining time, then give the trees the balance.
Aim to leave a quarter of each 60 Hz frame for the loading page.

A loading page running below 10 Hz can take minutes just to yield
between slices. Count one for each delay over 100 ms and subtract two
for an ordinary interval. At seven, use Unity's
[on-demand rendering](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Rendering.OnDemandRendering.html)
to draw the loading page once every four updates. Input and preparation
keep running. On a delayed update the allowance rises to 29.2 ms.
An ordinary update still gets 12.5 ms. If even the updates without
a redraw all take over 100 ms, show every update until a quicker one
arrives. Leave this mode after eight ordinary updates, a suspension of
two seconds or more, on leaving the loading page or when disabling
the player. Restore the previous draw interval in each case.
`./lab check controls` checks brief delays, sustained load and recovery.
Compare draw intervals with time to first input in a foreground
browser on both an accelerated and a software renderer. Check cancelling
and reopening a room as well as boarding the ship.

This is a budget between steps. A single link, upload, collection or
fit can overrun it. Record the actual callback gaps and time to the
next controllable deck, including the wait for the room.

When the survey supplies soil, evaluate the broad patch used by
`GroundFacts.Bare`. Only the older ground model needs the finer
exposure patch. They use independent coordinates in the same seeded
field. During fitting, return control to the loading budget between
survey batches and at each home. A row may contain dense riverbanks,
so also check after cells that took the current batch past 2,048
triangles. Finish at most 8,192 faces per step. A fold still reads
the original three corners before redirecting an index. Compare the
same folded bank in one step and two, including water heights and
normals. Time complete landfalls as well as their longest steps.
These checks do not limit a single cell or make a new mesh visible
before fitting ends.

The first ground patch needs the whole canopy. `Woods.Steps` yields
between clearings, candidate rows, plantings and shade passes. Only a
complete stand enters the cache shared by contacts, cover and drawing.
Check cancellation on the first island and a synchronous request during
the second fit in `./lab check run`. An archived stand copies the chart's
ordered trunks directly.

Preserve the original 64-bit planting order. Count by the top 14 bits,
place the trials into their ranges and use insertion sort within each
short range, following [Princeton's radix sort notes](https://algs4.cs.princeton.edu/51radix/).
Two identical keys need the original full sort from the original trial
sequence, including both coordinates. Keep distances in centimetres.
Only reject a bin if even the widest crown seen so far cannot conflict
with the candidate. Visit each neighbouring pair once for shade and
apply its two crown weights separately. Compare the entire ordered
stand across a fresh survey and both landfalls of each saved edition.

The fitter visits strips of the boat grid in increasing Z. Every
extra corner lies in its own closed cell, even when a sounding cuts
an edge. Keep the northern border for the next strip. Reuse the
other point table there. The edge lists retain this strip and its
predecessor, including decisions to leave an edge whole. Their numbers
keep advancing so a link into a retired page cannot name a new cut.
The finished mesh, stages and face ranges still cover the whole island.
This follows the [two-slice approach to sharing mesh corners](https://valvearchive.com/Publications/Natural%20Interaction%20with%20a%20Virtual%20World/p35-rosenberg.pdf#page=5).

A row of half-metre stations has many identical low bits. Use the
high bits of the [Fibonacci hash](https://probablydance.com/2018/06/16/fibonacci-hashing-the-optimization-that-the-world-forgot-or-a-better-alternative-to-integer-modulo/)
at each table size and compare the full pair of coordinates. Check
shared indices across the long terrace and the tilted ridge in
`SurveyFold`. Compare every fitted corner and index on both landfalls,
including banks, and measure the allocations and longest loading steps.

Pack the ground in vertex order, carrying the water level of each
used corner into its exact slot. When packing ends, use those slots
as visit marks for the jointed rock survey. An index can lie on many
faces but needs one shade and clearance test per rock. The sea and
the river share the first sounding at each position. Give grid
positions direct addresses even when a river reaches them first.
Keep the other river positions in the original point table.

The workshop and the moving grass map each take one bound around
the chart’s grazing stations. The metre around each station includes
the 0.66 m bite and a margin for rounding. Keep the fallow footprints.
Inside the bounds, test the same stations and wear as before. Compare
the pasture test with a full scan at every ground vertex. Read the
blue channel on either side of a bite. Other parts of the ground can
pick up a tint from an old road.

Bound each eight successive legs of the main road together. Reject
a group only when the expanded rectangle misses the query. Keep
the original projection on every surviving segment. Exercise both
sides of the cap and a transition between groups. In the district
checks, compare the bank colours and signed depths, including
coincident corners that have different water levels. A pause while
welding houses or rocks must leave the first owner of a vertex intact.

A 32 by 64 metre patch can span a cave or a foundation. In the
fine grid, stop every four complete rows at those sites. Keep the
shared edges and water cuts until the patch ends. Pause a long road
after the cell that reaches 65,536 index visits. Keep its visit
marks across pauses and tint up to 32,768 vertices at a time. Split
the trading boat between fittings. No pause publishes part of a mesh.

A single 64 m survey interval can contain thousands of fitted triangles
under the old works. For a cell with more than 24 faces, the first
bearing or paving query records the horizontal bounds of each eight
successive faces. Query points and rectangles reject only disjoint
groups. Touching groups keep their original order so a root on a crease
still finds the same normal. Fitted faces, water triangles and gameplay
heights are unchanged. The index lives with the loading grid. The
ingredient check exercises the last short group, the shared edge and
a gap within the same cell. Compare both vertices and indices of every
district batch on the same charts.

When refining a ground face, measure half its edge in 1/1024 m steps.
A fractional count in either direction rules out a midpoint. Two even
counts also permit quarters. Multiplication by 512 is exact for these
survey coordinates, including negative offsets, and the counts fit in
signed 32-bit integers. This replaces floating-point remainders in
the inner loop. Compare all vertex and index bytes, including the faces
beside an unsplit edge. The survey and error tolerances stay fixed.

Fitting a colony's departure times compares trips to the same bank.
Following the [broad phase in GPU Gems 3](https://developer.nvidia.com/gpugems/gpugems3/part-v-physics-simulation/chapter-32-broad-phase-collision-detection-cuda),
group eight successive stretches of a trip by the bounds of their
centres and the largest sweep radius. Only reject the group when the
original box test would reject every member. Check the remaining
footprints in their original order, including the stop and return,
to keep the interval merges and waiting times unchanged. The shared
bank check moves one herd's water and compares the other herd's
stations on both legs.

The browser draws open water with `SeaGrid` and the waterways with
`WaterDrawing`. Omit the workshop's separate group 2 sheet during
normal play. An overhead review flight uses its triangles to measure
clearance and still requests them. Rock shade, wet cells, water levels
at the surveyed corners and the signed depth on every bank vertex
belong to the fitted ground. Only the sheet needs the list of rocks
breaking through the water.

Where the renderer supplies both water and low plants on surveyed
land, keep just three rows of surface samples for the ground normals.
Fit each row once its northern neighbour is available. Once the
bank triangles are fitted, reuse the old depth array for the water
levels recorded at survey points before subdivision. Stone and animal
supports can still check the water at a contact. Older charts
and workshop plantings retain the complete
survey. The district check toggles only the sheet. Compare the exact
vertices, indices, plant attachments and waterline bytes of every
remaining batch, including those built after the shore.

The browser mounts the same wave fields as the authority in batches.
Keep the [fast marching update and arrival order](https://cs.lbl.gov/assets/timeline/docs/1996-Fast-Marching-Level-Set-Methods.pdf)
when pausing the wave front. Size the initial queue for the perimeter
and grow it if needed. For exposure, rays on a given bearing use
the same rounded columns and rows. Round after adding each origin,
including origins next to the chart edge. Only cells within the pier
and wharf search radius can lose swell at the landing. Test the bounds
in the survey frame, with one extra grid cell for numerical error,
then run the original distance test in the boat frame. The water
suite abandons a partial fit and compares lag, depth, open share and
distance to shore at every cell of a fresh decode.

The first eye position on the launch needs the fitted sea. Advance
the presentation clock and hold the accepted pair of snapshots and
their interpolation fraction while the browser mounts the chart.
Construct the view from that interval only once the water is ready.
Asking for the ride earlier runs the entire fit in the first update
and leaves an empty water step in the loading profile.

The browser prepares the sea and streams before the colonies. A displaced
colony may need the water depth at a retained pool. During a fit the
loading page can also run between colonies, after every eight resting
sites tried on a hillside, between contacts on the longer feeding
path and after a batch of 64 departures. Failed sites count towards
the budget. A settled range only replaces the old one once the whole
group has room. Cancellation abandons the private fit. A synchronous
consumer can still finish a fit while the browser is paused. Keep the
first complete result for that island object. The presentation checks
interrupt a fit and compare contact and visitor order over a day.

The ground uses more scratch pages than later work on the same
island. After handing off the last ground batch, keep room for up to
one unshared quad per survey sample, rounded to pages. Four vertices
and six indices cover the usual later batches. A larger batch can
grow the lists again. This is a storage estimate and leaves the
subdivision, welding and mesh order intact. In the mesh page checks,
retain a partial page range, grow past the old capacity, release all
the pages and reuse the builder. Compare every uploaded vertex and
index on the same islands, then check memory with several landscapes
kept alive.

The wall builder can yield after a fitted arm, building or surviving
course and every 16,384 corners while joining the courses. Keep the
first complete corner in the same scratch pages. Use
[linear probing](https://algs4.cs.princeton.edu/34hash/) with at most
half the table occupied. Check all the bits of the position, normal,
tint and material and the wind weight before sharing an index. Only
publish the finished mesh. In the workshop checks, cross both a page
and a loading break, then fit a smaller wall and compare the ordered
bytes with uninterrupted work. Compare peak memory as well as time.

The fitted ground already shares its corners. Omit unused seabed
samples in order, keeping the original water stage at each bank.
A road paints each corner at most once even where several triangles
share it. The strongest road still wins. `CheckRoadCorners` passes
255 sites before crossing the same corner again. Where the renderer
grows its own ground cover, skip the rock and masonry attachment sites
used only by `PlantBed`. Keep the stems, roots and animal shelters
from `WildGround` and check them against a full survey.

For a terrace, each survey sample can only widen the range of heights
above and below a proposed flag. Once this forces a cut or leaves too
much bend for even the shortest piece, the remaining probes cannot
change the decision. Always finish the survey of a piece that stays.
Its tilt, lip and support for marks still use the measured extremes.
During this fit alone, a 256-entry table on the stack reuses samples
at shared corners and cuts. Both world coordinates must match exactly.
The hash can evict a previous reading but cannot move a sample.
Each opposite edge is filed by facing and quarter-metre band. Check
the exact line, overlap and rise in laying order before hiding any side.
The bands never move a joint. `./lab check run archive CHART` checks
the drawn faces, uncovered edges and marks. `cover --charts DIRECTORY`
checks the ground and grass beneath them.

The occupied height query carries the bed and water in metres through
the same survey triangle and one-metre changes as the full sample.
Construct a surface only where the foundations need it. Each occupied
row of the chart holds 256 references to the same 16 m tiles used for
writing and copying the survey. A replacement or removal changes the
index at the same time, including when a trial road fails. The height
query keeps no state between calls. Compare both levels bit for bit
across occupied tile boundaries and check the four corners after an
edit, replacement and rollback with `./lab check world --seed 7`. Check
the same queries at the graded supports with `./lab check foundations`. Time court fitting and
walking separately. Neither the stored chart nor its units change.

In Web builds IL2CPP tests for the optional height interface at run time.
Resolve it once for the workshop and once for the four readings of a
standalone gradient. The ground fit still samples each proposed cut at
the exact intersection. Check both a fitted island and a yard that only
implements the full surface query. Compare the packed corners and indices
in order before timing the fit.

Each maze block has a first and last bay. Group the hazards, stakes and
lofts by that same block before starting the masonry. At the last bay
fit those pieces in plan order, keeping the blocks in first-bay order.
Measure sight and shadow bounds while the vertices still exist. The Web
loader can then upload the pieces immediately and lend the emptied
vertex and index lists to the next block. Core and detail have separate
lists. When unfinished blocks overlap, keep the larger available buffers
until the end of this build. Empty sections release their reserves too.
The workshop keeps its geometry for inspection, reserving up to 16,384
entries per list from half the previous capacity for that kind of area.

Compare both paths with `./lab check surfaces --assets STREAMING_ASSETS
INGREDIENT_DIGEST 7`. Check every index count, court origin, lamp,
paving mark, growth count and sightline from the bays. A completed
block must give up its buffers before the next completed block arrives.
On 38 generated islands the same offline upload probe allocated 79–157 MB
less per island with reuse. The ordered mesh data and sightline results
matched. This measures allocation traffic, not the Web heap high-water mark.

A 32 m leaf keeps dense folds separate. Four sparse siblings can share a
draw up to 8,000 triangles for continuous ground or 3,400 for buildings.
If all four cannot fit, try two rows and two columns. Choose the direction
that joins more adjacent pairs, preferring rows on a tie. Keep each dense
leaf intact. Mark the shared seams after grouping. Unity
[culls a combined mesh as one](https://docs.unity3d.com/6000.0/Documentation/Manual/combining-meshes.html),
so wider groups can submit extra triangles at the frame edges. Compare
draws and triangles for the eye and shadows on deck, road and inside the
works, alongside `scene --levels`. The presentation checks use a broad
hill and a slope with denser faces on one side. The nearest level must
keep every face in order within its group and all levels keep the seams.

The spatial cut reads the original corners and indices. Only reduction
needs writable copies. Once the last triangles join, resolve the final
root of every position while measuring its component box. Both the
32 m cut and the small-piece test read those roots. A parent partway up
a chain can have an empty box. After the cut, reuse the links to record
which positions touch more than one square. Test a connected strip
across a boundary, shrink the squares and check its new seam after
reusing the same workspace for two reductions.

Once the final collapse pass has counted the surviving indices, reuse
the previous mesh if at least 80% remain. Copy the indices and distinct
corners out of scratch storage only for a level that will be drawn.
Check the exact limit, then accept the same reduction in the same
workspace and compare it with a fresh cut.

A mesh cut can pause between passes over the original faces. Join
components at their smallest corner index, then visit parents in that
same order. Each earlier parent already has its final root. Keep the
nine bits of each grid coordinate interleaved in a lookup table.
The same Morton order still determines the pieces and the order of
faces within each piece. Compare every uploaded level, including
seams, face groups and bounds, when switching from one cut to another.

The ground may already be divided into nine visibility sections before
this cut. An edge at the limit of a section has no opposite face in the
local mesh. Both ends must stay fixed even if its neighbour uses a
different level. A tiny separate patch can also continue in the next
section, so skip the connected component search for removing small
pieces of ground. Keep it for buildings and fittings. Compare the
directed edges left after cancelling all opposite pairs at each level.
One displaced edge can show up as a few bright pixels of sky on a slope.

The skyline test uses the [occlusion horizon principle](https://people.eecs.berkeley.edu/~sequin/PAPERS/I3D01_HorizonCull.pdf).
Every direction covered by a box must have higher ground **in front**
of it. The first 250 m keep the original 2.5 m spacing. Beyond that,
sample every 7.5 m up to 610 m, taking the minimum height of a wider
footprint. The narrower geographic axis limits the range so the space
between rays cannot close a pass. The coarser table costs 256 KiB and
the extra slopes at most 96 KiB. These are render estimates. Movement,
sound and the authority still use the original ground. In
`./lab check presentation`, the distant ridge must hide a bank while a
one-metre pass, a nearer bank and the top of a tower remain visible.

Keep the scheduled eye for each eighth of the compass. Trace a ray
when a box first asks for it. A vertical movement of `h` metres changes
each slope by at most `abs(h) / 2.5`. This also bounds the change of
their maximum. Add 0.0005 for rounding and trace again if a roof, plant
or shadow could cross that limit. A horizontal change replaces the rays
for its sector. The two tangent corners of a box set its angular extent.
Near a ray boundary check all four for rounding in opposite directions.
Test the wrap, a side aligned with a ray and a roof crossing a ridge
as the eye moves vertically. Compare against a freshly measured skyline.

The sun and moon use the light's own
[bias settings](https://docs.unity3d.com/Packages/com.unity.render-pipelines.universal@17.0/api/UnityEngine.Rendering.Universal.UniversalAdditionalLightData.html#UnityEngine_Rendering_Universal_UniversalAdditionalLightData_usePipelineSettings).
URP 17.7 adds one constant depth unit to each shadow slice, on top of
its slope factor. Each caster cancels just that unit with
[`Offset 0, -1`](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Rendering.CommandBuffer.SetGlobalDepthBias.html).
The [WebGL increment](https://developer.mozilla.org/en-US/docs/Web/API/WebGLRenderingContext/polygonOffset)
depends on the implementation. In a 16-bit depth map on Mesa AGX even
half a unit pushed all three cascades to the far plane. The browser still
drew the geometry but every point facing the sun received full light.
Keep the slope term, the normal displacement in metres and the filtered
depth comparison. The browser crossing checks the combined offsets on
the deck. When changing pipelines also compare the depth in each occupied
slice with the unused quadrant and inspect low sun on the rail and pier.

The scene shaders use URP's main-light fade to end shadows at the
selected distance from the eye. A visible object can be outside this
range while its shadow still crosses it. Sweep the sphere enclosing its
bounds away from the light and keep it if the sweep meets that range.
Allow 3 m for the shadow filter, bias and movement of loose edges, up
to three 1.25 m camera steps across a rolling update and a change of
0.0025 in the unit light direction per frame for eight frames. Larger
steps and changes of shadow distance refresh every caster immediately.
The low sun, a turn of the light and a change of quality are separate
checks on the same roof in the presentation suite.

Tree roots are listed by 8 m square, then by survey order within
each square. A query across a row reads one contiguous span between
the first and last requested bin boundaries. Empty bins add no entries.
Keep the original order when sweeping a body or multiplying crown
interception. A ground sample outside a crown's projected radius
(1.12 times its measured radius) skips the division. `./lab check run`
compares the indices with an independently sorted walk on both banks
of seeds 0, 7 and 32, including reversed and out-of-range boxes. Check
the shade at individual roots against the original falloff as well.

For drawing, the 32 m squares run in rows across the island. Keep
the lowest and highest Z of the fitted crowns in each row. Before
testing squares, skip rows beyond the eye’s 84 m detail range or
40 m shadow range. The floor of each light shaft uses its own centre
and radius. A low sun can put that floor far from the eye. Keep the
order of all remaining squares. With the light overhead, compare
the visible and casting counts at both cutoffs against every trunk
in `./lab check presentation`.

The close trees have a fresh draw list every frame. Intersect each of
the first two light shafts with a [shadow caster volume](https://gamedev.net/tutorials/programming/general-and-gameplay-programming/shadow-caster-volumes-for-the-culling-of-potential-shadow-casters-r2330).
Sweep the four sides of the current view towards the sun or moon.
Keep the sides facing the light and combine each with the opposite-facing
sides so the new planes are parallel to the rays. A tree behind the
camera can still shade the path. Leave 3 m for the filter, bias and
loose tips. Add the maximum lean from `Blown` in metres, rounded up to
0.00001 times the square of both wind speed in m/s and height in metres.
The land and buildings use the same swept planes on each frame, even
when their skyline checks are spread over eight frames. Start casting
2 m early to avoid repeated state changes when the ship moves. Lantern
selection takes the original four sides. This test leaves the colour,
camera depth and far sheet alone. In
`./lab check presentation`, rotate the light across an offscreen tree
and check rays from the corners of the view, including grazing light.

Brooks, fixed pools and stream stones use the same rolling skyline as
their banks. The box includes the stones and 10 cm of vertical travel
on either side of the surface. Hidden stones can still cast shadows.
The open sea and water moved by a mechanism keep their own draws.
Check the fitted boxes in `surfaces`, turn on deck and then walk to the
bank. Compare submitted stream and stone triangles, the moving shoreline
and the shadow under an overhang. None of this changes water depth,
contacts or sound.

During loading the reducer ranks candidate edges by the same error and
original edge number. A stable [radix sort](https://xlinux.nist.gov/dads/HTML/radixsort.html)
of the four cost bytes replaces repeated searches across sorted runs.
Equal costs keep their original order. A paint channel constant across a
triangle has zero gradient, so only its intercept needs accumulating.
When scoring an edge, each nonzero channel at the destination contributes
one more term. Record their indices once per corner in the space previously
used for the position lookup. Keep their original order, followed by the
normal, so a tie between edges still resolves the same way. The flat grid
check switches between full, sparse and empty paint, then adds one sharp
spot that must survive reduction.

Two faces which still name the exact same corner already agree on its
paint. The two directions of a candidate edge also share one distance.
Add its penalty to both errors before comparing them so rounding keeps
the original direction on a tie. Neither endpoint has moved this pass
when the first corner arrives. Look through the destination's indexed
corners then. For the next colour, include the corners that just moved
there by walking the faces again. Check both a matching timber surface
and timber over iron on the same fixed rim.

Only the first pass measures material boundaries. Record the incoming
edges then. Count the faces running back along each edge and add the
matching slots. Read the sum only for a unique match. A gap or a fork
on the ground keeps both endpoints in place. Check the same flat fan
closed, opened, with one face repeated and closed again. Later passes
rebuild just the incident corners, in face
order, and offer the same three directed edges in winding order. Keep
the cached paint error only on painted ground. Test by alternating
ground with boards and fittings in one reducer. Compare every level,
including its seam flags and whether it reuses the previous mesh.

The level checks compare repeated costs with the full two-key sort and
verify painted ground, seams, walls and disappearing small pieces.

The tilted survey can put a ridge between two ground samples. The fitter
tests each edge in a canonical direction and records the decision under
its higher numbered vertex. A short list of neighbours in mesh pages
holds both cuts and intact edges. Both faces read the same result.
Only an edge that needs a cut can fold a new face. Check the midpoint
against the accepted boundary after finding the cut, and stop at the
first boundary segment within 0.1 mm. Keep the candidate test and the
fold test at their original positions on the edge.
No island-sized edge table needs to be copied when a page fills. The
position lookup still joins corners that meet at the same place.
`SurveyFold` in the ingredient checks raises an isolated ridge, checks
the opposite side of each edge, measures the height of the resulting
triangles and verifies the quay stayed still.

### Creature models

Before the first frame, a crew used to grow each required skin from its
distance field, fit its joints and reduce a second copy for the distance.
The workshop now does this once per kind. The browser opens the verified
`foes` family with the rest of the art and reads the near and far columns
for `FoesForms.Cast` separately. The cache belongs to that family. A
change of island can reuse the same bodies. A change of art clears them.
Only the body in its rest pose is shared. The actor still follows the
room's motion, terrain and contacts.

Joint positions retain their float bits. Skin positions use 8192 steps
per metre, bind-space cloth uses 4096, and weights use 1024 per unit.
Normals reuse the tree reader's octahedral projection with 2047 steps per
half axis. See [Cigolle et al. on unit vector representations](https://jcgt.org/published/0003/02/01/).
Far vertices refer to the corresponding near skin and carry their own
normals. Run `./lab check foes --bodies` for positional and angular error,
winding, materials and malformed columns. Compare cold `maze` time,
heap size and download bytes on the same island. Include a second island
to measure the cost of loading any newly required kinds.

### Fitting water and animal trails at landfall

The browser and authority start with the same chart. `Swell` finishes
the wave march before computing exposure. Until every exposure is
written, that grid can hold arrival times. Fill missing coastal delays
from the already computed delays of reachable neighbours. Keep the
reachability test on the arrival grid so a filled cell cannot extend
the wave inland. Publish only the finished field.

A stream's rounded spline intervals determine the first station count.
The [marching front](https://math.berkeley.edu/~sethian/2006/Explanations/fast_marching_explain.html)
compares a single signed key. Order the finite arrival times by the
[sortable float rule](https://github.com/apache/lucene/blob/main/lucene/core/src/java/org/apache/lucene/util/NumericUtils.java),
giving both signs of zero the same value. The low 32 bits hold the survey
cell, so simultaneous arrivals still advance in cell order. Keep the same
4096 visits between yields. Each of the seven exposure bearings shares
the rounded columns and row offsets. Store the first step off the chart
on each axis at index zero, before the ray starts. Check these against
full independent rays outside the shelter of the pier.

Include the receiving water, then sort and compact the additional stops
at falls with the same 35 mm spacing. Allocate the final station array
once. Both bank surveys start on the same measured bed. Reuse lateral
offsets for levels only after the whole centre line has been placed.
The [collection capacity documentation](https://learn.microsoft.com/en-us/dotnet/api/system.collections.generic.list-1.capacity)
describes the backing array copies avoided by counting first.

The wildlife fitter reads port geometry and the elevation provider
once per survey. Test the walk to a bed against timber and occupied
sleeping places as each step is accepted, including any existing path
up to the fork. Ordinary trips keep their ability to turn around a
blocked step. Compare departing visitors in time order. Skip only a
continuous prefix of expired intervals, resetting if the interval moves
backwards. Where both ends of every station interval advance in time,
the next four stations can be skipped together if even the last ends
too soon for the other visitor. Use the actual delayed start for that
comparison and the same 40 ms clearance on the other interval.
A visitor whose return already misses the waking period
cannot gain time by waiting.

Use `./lab check water` for abandoned and completed surveys, crest
exposure and station spacing. Use `./lab check presentation` for
shared banks, crowded returns and entire walks to neighbouring beds.
Compare the same chart bytes, including wet and dry cells, stream
stations and stones, every fitted route, bed and departure, and both
island saves. Separate preparation from playing frame intervals.

### Fitting the eel pools

The island supplies 38 bank heights in metres per pool. The water sheet
stays at its original level. The rounded stones follow those heights.
Keep the nearby shapes together for a block of field samples, then
visit only the cells that straddle the surface to connect its faces.
The reducer checks each neighbouring corner once in the original order
and counts shared neighbours with the same marks.

The loading loop can yield every 48 blocks of 125 samples, eight layers
of cells and 512 fitted corners. Only the complete mesh goes to the
renderer. Run `./lab check foes --bodies` for the continuous and stepped
fits, a raised bank, unchanged water and the near and far creatures.
In a browser trace, check the longest individual `foes` steps and
compare the whole opening, including the work after the final yield.

### Grass at walking speed

The compiled survey supplies ground heights, plant cover and wear. The
camera carries a 96 m square of these samples at half-metre spacing.
Following the [moving window in geometry clipmaps](https://developer.nvidia.com/gpugems/gpugems2/part-i-geometric-complexity/chapter-2-terrain-rendering-using-gpu-based-geometry),
`CoverMap.Follow` skips the overlap after a complete update. An interrupted
move resumes at the next unfilled sample. Changing direction before it
finishes requires checking ownership again, even on a return to the old
view. Each call still reads at most 1,500 new samples in the player.
Each address also remembers its previous coordinates and all 16 bytes
of the displaced sample. This costs 864 KiB per island in play. A short
turn back can reuse those bits. Crossing an entire texture span again
must consult the survey if the coordinates disagree.

Height and both gradients come from the same half-metre stations.
A moving strip holds 4,096 full-precision survey samples and their two
integer coordinates, another 160 KiB. The address stride keeps three
neighbouring rows or columns distinct across the window. A collision
reads the survey again. Check height and both slopes at the centre and
wrapped corners against the island itself, including after a reversal.

The plant survey and loose stones share a 96-cell budget. Starting a
bed costs 48 cells, then two survey entries cost one cell. Each bed
keeps its own cursor until the patch is complete or the bed leaves the
cache. Show the survey together, then add the loose material in order.
The stream check interrupts planting after a single pair and compares
the resumed positions, scales, draw levels and order with a single pass.

Each 4 m grass tile reads coverage at every second texel, including both
ends, and the height range of its four corners. Replacing or restoring a
sample clears just the tiles that read it. A corner can belong to four
tiles, even where both texture axes wrap. The camera still tests the
current frustum, hills and distance every frame. Run `./lab check cover
--stream --seed 7` to check every edge of the wrapped map during a move,
an interrupted return and two complete landfalls against fresh samples.

A bed keeps the largest visible distance and the bounds of all the
individual plant tests, also recorded for successive groups of 16.
The camera tests these boxes before the individual plants. A partially
built bed expands its bounds at each placement. Visible items retain
their survey order, level and distance fade. Compare the lists element
by element with a camera testing each plant separately on a turn.

The grass tiles and animal copies only translate. Plants and scanned
props add a turn about the vertical and one scale shared by all axes.
These passes use [Unity's uniform scaling option](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Graphics.RenderMeshInstanced.html)
so each instance needs only its forward matrix. Inspect the linked
vertex programs and buffer uploads for both the visible and shadow
passes. Independent axis scaling would require the inverse again.

### Wildlife in view

`WildBatch` still chooses all visible bodies, poses and indices. WebGL
can upload the full 24-byte pose and 16-byte coat buffers for a partial
mesh update. Size the dynamic mesh in `WildlifeView` to the next power
of two from 512 vertices, capped by the island's batch. A dense index
list can also trigger growth. After 180 visible frames below a quarter
of capacity, a smaller buffer can take its place. On any resize, upload
the coat and [rebuild the index range](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Mesh.SetIndexBufferParams.html)
even if the bodies did not change. Run `./lab check presentation` for
the boundary, largest shoal, unchanged pose and small colony. Compare
actual WebGL array uploads and drawn index counts during a crossing.

The wildlife rig turns each joint around its own pivot, in adult
body lengths. Rotate the negative pivot by the first active turn,
carry it through the remaining turns and add the pivot back. Keep
roll, pitch and yaw in that order, even for a single fin or ear.
The species length still converts the final position to metres.
The presentation checks try all eight combinations of active axes
against a [quaternion](https://learn.microsoft.com/dotnet/api/system.numerics.quaternion.createfromyawpitchroll).
The pivot must stay fixed while the offset and normal turn together.

### Where people stand

The two support planes follow the exact sole position in metres, bearing
and floor of each sailor and resident. A slope needs eleven height samples
to establish the planes. `StandingFeet` reuses those planes only while the
person and mounted island are the same and all three inputs hold. The
launch always gets the first test, including its live pitch, roll and
heave. A planted foot can still query the ground beyond its local tangent.
The controls check turns on a bank, moves onto a raised floor, brings a
moving launch underneath and changes charts at the same location.

For a joint already turning less than half a turn, keep the signed
angle in radians. Converting it to a direction and back took three
trigonometric calls per correction of the eyes, neck, hips and wrists.
At and beyond either float representation of a half turn keep the
previous sine, cosine and atan2 calculation. Check both sides of the
wrap and the final small steps of a gaze in the presentation suite.

Each dressed rig owns its resting arm and leg directions and lengths.
The live solve still fits them to the current shoulders, wrists,
knees and soles. Form the three axes of each joint together from
its quaternion. The [System.Numerics convention](https://learn.microsoft.com/dotnet/api/system.numerics.matrix4x4)
places those axes in rows. The skin texture reads them in columns.
Compare each axis to a rotated unit vector, then check the resulting
poses, faces, hands and first-person sleeves with `./lab check presentation`.
Allow for float rounding when comparing the skinned corners in metres.

When the resident tries a bed during fitting, take each hard contact
once. The middle level supplies the contacts except for extra sleeve
ridges in the fine mesh. A corner that yields to the bedding will
yield at either level. Keep its index in the original 16 bits. In
each of the three fits, apply just the positions with the same bone
order, weights and origin as the dressed mesh. The sleep check in
`./lab check presentation` compares those positions before measuring
the mat and pillow.

The Web player uploads the complete bone texture when a pose changes.
Each row has 194 RGBA float texels, or 3,104 bytes. A four-person
departure on seed 7 changed up to row 26 counting from one. Start with
32 rows (97 KiB) and keep doubling on demand up to 256. Each crew member
also owns a row for their sleeves. Check the dimensions of the float
uploads on deck and in the browser crowd study. At a growth boundary,
check that existing rows keep their numbers, bone transforms, clothing
and world origins. The vertex shader still fetches by integer coordinates.

A vertex addresses its row with one byte. On seed 17 the private
tenfold crowd repeats 38 residents. A single 256-row texture ran out
during admission. Keep the body and its optional sleeve row together.
If a sheet cannot hold both, use another sheet with its own material
and groups. Returned rows belong to the same sheet. Check `flight06`
with `--crowd` on seeds 7 and 17, then repeat without the extra cast.
Verify that the ordinary crew can still turn on deck and that all
sheets release on departure.

The distant rig holds each pose for two frames. Stagger those updates
by the row of the rig. Beyond the 45 m hand-prop range a visible
resident can reuse the same pose for those two frames, including its
support calculation. Keep the pelvis offset from the last solve in
metres. Apply it to the interpolated position and floor height even
on a frame that holds the limbs. Update the mesh bounds and bone
texture together. In a fixed deck view, track the last texel of each
moving resident's bone row. Look for repeated origins followed by a
double step. The controls check climbs a bank at 60 Hz with 30 poses
per second. Pass the elapsed seconds to the next pose. Keep
updating a load, a cup in motion or a resident just coming into view.
This decision affects drawing only. It has no bearing on the room,
the listener or an inhabitant's own sight.

On the farthest mesh the colour, depth and shadow passes see the same
cut. Keep up to eight neighbouring residents in one mesh. Each corner
retains its own bone row. Put the pelvis position in metres beside
the clothing state in the [animation texture](https://developer.nvidia.com/gpugems/gpugems3/part-i-geometry/chapter-2-animated-crowd-rendering).
This lets each person move even on a frame that holds the rig. The
ordinary individual mesh keeps zero there and moves with its root.
On a change of level, dress or company, pack the affected group once
before the camera renders. Update the bounds on every frame.

Unity [culls combined meshes as a whole](https://docs.unity3d.com/6000.0/Documentation/Manual/combining-meshes.html).
A hidden neighbour may draw and refresh poses while another is in sight.
Limit admission to 32 m from the first resident. A traveller over 64 m
away finds a new group. Check every index, dye, bone and row across
movement, departure and a change to night clothes with
`./lab check presentation people`. Compare the number of draws and
triangles for the eye and sun on both sides of a walk through town.

Fit a resident's whole body at every distance, but only collect a
separate first-person sleeve mesh for crew. Each outfit uses one
temporary index per source corner. Assign indices in triangle order
and copy each referenced corner once per level, clearing its index
for the next level. The fixed joint lists determine the three remaps
for distance and the left and right sleeves. The person's dimensions
still determine the shoulder axes and the cut at the underarm.
Where two slots now name one joint, sum their byte weights in first-use
order. The full corner sums to 255. Each positive slot costs three
bone texture reads in the skinning program. In the people check,
reconstruct the share due to every joint from the original corner.
Check surfaces and draw order for both day and night clothes.

The local open arm and the gripping arm share their triangles. Fit
skin coordinates in the resting pose before closing the hand, including
the fitted shoulder seam. When the rig first closes all five digits
on a weapon, use the posed skin to measure distance and facing against
the 20 mm shaft radius. Attenuate the existing ambient channel within
one radius of the handle. Bind corners moved only by those curled
joints and the palm in the local frame of the palm. A contribution from
the forearm keeps all the original weights. The cache adds one sleeve
mesh once both poses have been seen. Only one is submitted.

Use the ordinary sleeves on release, when reaching, handling a line
or cloth, or tumbling. Other people and the full body keep moving
their own hands. In `./lab check presentation hands`, hold the cached
grip through a swing and thrust. Against a freshly posed arm check
position to 0.01 mm, normals, skin coordinates and clearance at each
pad. Compare the knife and maul in motion.

### Sound between frames

`BrowserMix` measures consumption in seconds on the Web Audio clock.
Once several callbacks arrive late, a second stall can follow even after
40 ordinary frames. Keep 160 ms of forecast for 800 ms after a stall
or a repeated late callback. The regular decay takes over afterwards.
The four-player market watch showed a 24 ms frame as the only warning
of a 69 ms interval. A slip over 22 ms between two short callbacks
keeps 86 ms of forecast for six seconds. A long block over 120 ms
increases the short-lived busy forecast to 320 ms for the next 24
seconds. This covers the spacing of repeat stalls during recording.
The long block alone does not keep that much sound queued once the
display recovers. A first unexpected stop can still exhaust the mix.
On fast displays the crossing also showed isolated stalls over eight
seconds apart. If a callback exceeds 25 ms between two shorter than
23 ms, retain a forecast of 1.5 times the gap, bounded to 68–160 ms,
for 12 seconds. A sustained fall to 30 Hz does not trigger this.
New contacts can replace the unplayed tail beyond the first 60–80 ms
under load. Once only the intermittent reserve remains, that falls
to 40–60 ms, or 32–52 ms for small slips. These are mixer times before
propagation and playback on the output device.
The mixer keeps that stereo tail. When no new voice started in it,
[Web Audio](https://web.dev/articles/audio-scheduling) can keep the
scheduled samples and append only the new part on the same clock.
Even with an attack, retain the identical samples up to its first
arrival, including propagation time. Use the original mixer frame number
when reporting a late attack. A 160 ms reserve occupies eight blocks
plus the one playing. Consolidate the tail at twelve outstanding sources,
leaving four slots for late callbacks even when the reserve grows to
seventeen blocks. A replacement can cross multiple
sources. [Stopping one before its start](https://developer.mozilla.org/en-US/docs/Web/API/AudioScheduledSourceNode/stop)
lets us disconnect it immediately. Leave a partially played source
connected through the cut so that no gap opens before the new attack.
Pausing clears both the forecast and the queued contacts. The presentation
checks replay measured intervals with exact and 128-sample clocks and
compare the resulting footstep against an uninterrupted mix. Measure
gaps in scheduled sound separately from drift in the recording clock.

Each contact has its own filter, delays and sample history. Use
[loop interchange](https://gcc.gnu.org/onlinedocs/gcc/Optimize-Options.html#index-floop-interchange)
to keep that state together. Mix one voice at a time, in the same
addition order at each sample. Stop just before the next arrival or
after the last sample of the shortest voice. A new sound can then
take a slot or duck the score at its first sample. Stereo uses the
output as scratch space. Other layouts use 128 pairs at a time.
Keep the limiter after the mono sum.

In `./lab check presentation`, compare a block of simultaneous steps,
a bell and later strikes with one frame per call in mono, stereo
and six channels. Repeat with the baked strikes.

## Rehearse a private player package

Keep M5 Air tests offscreen and silent until the user schedules onscreen
testing. With a verified [validation package](../tools/player/README.md)
for this commit, use a fresh session to check the measurement path.

```sh
./lab review --seed 7 --crew 4 --offscreen --silent --clip 0:30 --warmup 5 --timings-only
```

This runs a short stationary sample. It starts a loopback authority and
four independent player processes on one machine. Each renders offscreen.
The runner requests 1280 × 720. Report the dimensions actually observed.
For an input trial, supply `--actions` with a recording made for the chosen
seed and four seats. Remove the clip limit for a full trial. The portable
journey's two-seat recording cannot drive four players.

`--timings-only` omits picture and stereo capture. Repeat the same inputs
separately with capture enabled to see the cost of readback, encoding and
recording. Exclude unrelated GPU work, compiles and other captures. Keep
the ARM64 Linux Studio, portable CPU studies, offscreen runs and validation
packages in separate result sets. None establishes release performance.

## Read the trace

[The evidence collector](../tools/player/evidence.py) uses monotonic
timestamps between seated render callbacks. These intervals can reveal a
stall. They cannot prove when a frame reached the display.

- Startup runs from process launch to detection of the readiness file,
  polled every 50 ms. Record creation, loading and reconnect delays separately.
- Default warm-up is five seconds for a voyage and zero for a clip. Record
  the chosen exclusion and the complete measured duration. Preserve the
  startup trace even when excluded from steady play.
- Report the frame count, nearest-rank p50, p95, p99 and maximum interval
  in milliseconds, intervals over 16.67 ms, stalls of at least 50 ms and
  the slowest complete five-second window. Keep its start time and frame
  count. Mark a missing full window or unavailable counter as unmeasured.
- Retain CPU and GPU spans separately with their timestamps. They can
  overlap and arrive late. Correlate a hitch with the view, contacts,
  allocation or collection work and authority tick. Check the 30 Hz
  simulation against its own 33.33 ms budget.

## Compare before and after

Record the exact revision, build and content identity, hardware, OS, power
and thermal conditions, display mode, refresh rate, physical pixel dimensions,
render scale, quality, Metal device and audio mode. Match the route, light,
weather, inputs, player count and distribution of clients and server.
Change one cause and repeat. Show differences and worst windows for both
runs, including failures and spikes.

For the scheduled release review use the actual optimized build, verify the
four seats, camera movement, physical return and at least six seconds after
banking. Check input response and presentation on the display. Report the
measurement method and any missing evidence alongside the numbers. Reducing
quality or shortening the route changes the comparison.

Consult Unity's [FrameTiming fields](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/frametiming)
and [profiler counters](https://docs.unity.com/en-us/engine/6000.7/manual/analysis/profiler/counters-reference)
when interpreting support, and Apple's [Metal guidance for Apple silicon](https://developer.apple.com/videos/play/wwdc2020/10632/?time=1187)
when investigating rendering cost.

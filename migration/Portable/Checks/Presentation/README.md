# Presentation checks

Run the portable runner's `presentation` command for deterministic pose,
fitting and stereo tests. To keep the synthetic mix, append `--wav path.wav`.
The writer requires a new file. Default checks work in memory and use no
audio device. The 16-second test gives each contact a turn, then leaves
six seconds after banking. It is a listening study, separate from a
recording of an actual trip.

## From a snapshot to a frame

| Source facts and units | Built once | Live owner and observation |
|---|---|---|
| Mounted island, vertices in metres, outward cross products, sRGB, material ID | DistrictView owns the uploaded meshes, light sources and shader materials | Each renderer has its own bounds, including wind and wave travel. Show receives the boat's XZ, clock in ticks, seconds, wind in m/s and rain fraction. Player owns immediate camera look. |
| WheelMount centre, shaft, axle Y, entry angle, measured paddle count | Absolute vertices are offset by the axle under one rotating parent | WheelAngle uses the mount's unwrapped radians. Feed the same angle and Entry to WheelSound. A stalled wheel emits no entries. |
| Portal centre, outward unit vector, floor and half width | Shutter, coffer and pan geometry | ShowMechanisms accepts four measured upward clearances in metres in entrance, lock, shortcut, sluice order. ShowChest receives lid ticks. Chest supplies the opening angle and the hinge opposite the approach. |
| Cargo bottom, radius, height and grip | One Tideglass mesh, bronze rail at 90% radius | ShowCargo places the one current object. Pass the actual bottom and carrier yaw to Handholds.Tideglass. ShowTrophies takes earlier ordered IDs or the full ordered hold with currentInCradle. Only four older mounts are visible. |
| Identity, height in metres, village, age, complexion and trade | BodyShape.Resident and Wardrobe.For supply a fitted skin with 21 joints | Per-person BodyMotion consumes support-relative velocity, one local plane per foot, wind, gaze direction, fatigue, load in kg and explicit handles. Step produces the cosmetic pose. Pressure is a relative share, never an authoritative impulse. |
| Confirmed contacts, listener, measured obstruction, local canopy and shelter | One bounded stereo bus and independent sound streams per world | SetScene supplies the listener. Emit carries a contact to the DSP clock. The gate and paddle helpers skip stale history. A confirmed latch, pickup, discovery and bank each have a separate cue. |

Keep one BodyMotion per visible identity. Reset it on a discontinuity.
Use a stable support ID, moving origin and yaw for a deck. On terrain the
ground helper estimates the slope over a 22 cm span. A resolved stair,
threshold or bridge contact takes precedence. A foot plant during a
holding animation is visual evidence only. Use one sound source per
actual strike, with the authority's contact taking priority if available.
Dispose body views and the sound bus before the district on a chart change.

The chamber ends of the lock leaves use fitted dimensions in metres.
Their art has no rigid bodies. A tangent plane can only approximate a
sharp stair edge. The skin uses one weight per vertex. The waist stays
on the torso while the two sides of a long hem follow their thighs.
The cloth has no collision solver, so examine deep bends at handoffs.
Lamp volumes come from runs of emissive facets. Local spill has no
secondary shadows. The analytic water reflection samples the sky.
The sound screen samples intervening roofs, wall footprints and at most
31 terrain points. It cannot resolve a slit or an open window. Prefer
measured obstruction for a moving door. A 343 m/s sound speed, equal-power
stereo gains and a bounded interaural delay approximate an open-air listener.
The score responds to distance from shelter and the outer works. It does
not reveal the prize.

## Evidence limits

The tests check independent outcomes after a changed cause, replay from
an in-memory pose, a 30/60/120 Hz turn, repeated load and release,
resting weight transfer, joint lengths, waist seams through a walking
turn, fitted triangle and pivot budgets,
swept lid vertices, signed paddle crossings, channel reversal,
propagation delay, occlusion, queue pressure, warmed managed allocations
and sample identity across different audio block sizes. Maximum budgets
are 9,000 triangles per skin, 25,000 triangles for the fitting sample,
32 active contact voices and 128 pending arrivals. The game-to-audio
queue reserves space for four crew actions and a bank strike. The test
compares its first 512 stereo frames after a burst of 300 distant steps
with the same strike in isolation.

These checks cannot certify a shader import, native rig deformation,
actual output routing, listening quality or sustained Metal frame time.
Review the same walking-height approach and return with live stereo audio
and four players. Inspect shadow placement, grip and contact timing in
motion and retain the worst run alongside the ordinary one.

## Methods

All shapes, dye recipes, sounds and music here were authored for Labyrinth.
No external meshes, recordings or scores are required.

- [Daniel Holden on foot locking](https://theorangeduck.com/page/inverse-kinematics-foot-locking) informed the support transition and bounded two-link reach.
- [Unity mesh winding](https://docs.unity.com/en-us/engine/6000.7/manual/assets-and-media/asset-types/mesh/get-started-with-meshes/anatomyofa/index-data) and [bind poses](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/mesh/bindposes) inform the import and joint conventions.
- [URP shadows](https://docs.unity.com/en-us/engine/6000.7/manual/materials-and-shaders/shaders/writing-custom-shaders-urp/use-built-in-shader-methods/shadows) and [additional lights](https://docs.unity.com/en-us/engine/6000.7/manual/lighting-overview/lighting/custom-lighting/use-built-in-shader-methods-additional-lights-fplus) describe the forward and clustered lighting APIs.
- Unity's [audio-thread callback](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/monobehaviour/onaudiofilterread), [DSP clock](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/audiosettings/dsptime) and [audio configuration event](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/audiosettings/onaudioconfigurationchanged) informed the stereo bus.
- [Julius O. Smith's Physical Audio Signal Processing](https://www.dsprelated.com/freebooks/pasp/) discusses resonant modes and feedback delay networks.

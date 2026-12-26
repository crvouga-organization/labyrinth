# The Tideglass

**Start and end at home on the ship.** Give the player the deck, the horizon
and control of the camera. Leave one empty cradle in view of the prizes earned
on earlier voyages. The smaller boat takes the crew ashore. On the way home
the bell and lighthouse should be recognizable long before the two hulls meet.

Player immersion comes first. **The Legend of Zelda: Twilight Princess** is the
sole minimum for graphics, animation, character quality, sound design, music
and overall fidelity. Keep the imagery, characters, architecture, melodies and
recordings original. Give movement, sound and life as much scrutiny as a still
image. The user is the creative director and approves references.

## Compose a walk

| Moment | What the player should notice | Look for a failure |
|---|---|---|
| Deck to landing | The scale of the ship, a reachable step down and a working harbor. The boat moves under the crew. | Feet slide, the pier cuts through the bank or the camera hides the transfer. |
| Market and mill | A turning wheel sounds before it comes into view. The load in a worker's hands explains the worn lane, door and counter. | Repeated fronts, silent machinery or people crossing a wall to do an errand. |
| Beyond the gardens | Open country gives way to a natural rise. Sun catches several courses of ancient stone at different heights. Cool cuts disappear into haze. | A sheer barrier behind the last house, symmetric terraces, an exposed solution or a marked summit. |
| Inside the works | Glimpse a place beyond reach. A scar in the stone, a cable taking weight and a change in sound suggest what can move. | A sign gives away the answer, a latch is inaudible or solving only opens another empty corridor. |
| Return under load | The shortcut saves real travel. Hands carry weight through turns and low openings. The secured cargo gives a distinct response at the cradle. | A grip sounds like victory, carrying clips through a lintel or the display loses its place on the next voyage. |

Keep one district compelling through a five-minute unprompted market watch and
a whole crossing in both directions before expanding the ring count. Let a
deserted port show the trades that sustained it. Supplies must still be usable.
Avoid objective markers, staged chases, forced nightfall and camera-triggered
reactions.

## Material, motion and sound

- Use metres, Y up, and the same measured thresholds for the eye, toes,
  hulls and props. Review at the usual 1.60 m eye height. Shape silhouettes
  in cool shadow. Reserve small bright accents for useful edges.
- Build from what the island has: field stone, lime, slate, split shakes,
  reed, tarred pine, hemp and iron. Palette anchors in sRGB are iron
  `#3b3e41`, tar `#2b2a28`, timber `#7b5b40`, lime wash `#ddd3bd` and linen
  `#dccfae`. The few paints are old and thin: red oxide `#82402f`, verdigris
  `#5f7f70`, ochre `#b58d50`.
- A recipe gives a surface its material and a dye. `Finishes.cs` turns those
  into one of the scans, and `LabyrinthBuilt.hlsl` adds dirt, moss, wear, rain
  and the tide mark from where the piece stands. Say how light or warm a thing
  is with the dye. Never paint dirt, joints or moss into it.
- Give each island one fictional people. Local materials, climate, food and
  trade should affect building, clothing and instruments. Keep faces, ages,
  voices and personalities individual. Complexion never decides occupation
  or status. Follow the same resident from a real bedroom to work and back.
- Let gaze lead the shoulders. Keep a planted foot fixed through a turn,
  shift the pelvis over support and let clothing follow the load. Inspect
  stopping on a slope, backing through a door, a cancelled reach and the
  instant both hands take weight. A reaching hand cannot award possession.
- Let the survey grow the ground cover. Trodden ground, fields, crown shade,
  moisture and slope decide between sod, tall grass, fern, reed and litter,
  so a new path clears its own grass. Rocks above a knee belong to the
  authority and the renderer draws them where it says. Run `./lab check cover`.
- Use the same gust for cloth, crown, water and wind. Let harbor music fade
  with shelter. Give the hollow a different acoustic space. Keep space for
  speech, silence and the mechanical response. Match a heard strike to a
  confirmed contact, allowing travel time to the listener.

## Water

`Contracts/Sea` owns the water. `Waters.At` gives level, bed, current, foam and
ice for a place, a second and the rain. The authority moves waders, cargo and
the launch by it. The picture works out the same from the same clock, so none
of it is sent. The lines between the `<twin>` marks in `Swell.cs` and
`LabyrinthSurf.hlsl` are the same words. `./lab check water` compares them,
measures how far the drawn sea is from the real one and floats a pack down the
brook.

The swell slows, bends and breaks by the surveyed depth. Headlands and the
landing shelter what lies behind them. A brook keeps to its surveyed channel
and only falls downstream. Its foam, stones and ice follow its speed and its
steps. On a frozen island quick water stays open between shelves of ice, and
only what `Waters.At` calls frozen bears a walker.

The cutter's planks set the waterline. At mount, `TenderWaterline` takes
sections through the same moulds that made the fitted hull. An earlier
cutter retains its finer bow, identified at the third seam beside the guide.
The starboard washboard closes the gap below the ship's boarding step.
A 384 × 64 map stores port and starboard half widths every 15.625 mm along
and 10 mm up, rounded to the nearest 1/240 m. A 14 mm inset puts the cut
inside the timber. Sea and spray within 3 m on each axis use the inverse
drawn pose to read the section. The first row starts 220 mm below the sole,
and unusually high crests use the last row at 415 mm above it. This is a
drawing approximation. It leaves the waves and the boat's bearing alone.
See [edge tests for rasterization](https://www.scratchapixel.com/lessons/3d-basic-rendering/rasterization-practical-implementation/rasterization-stage.html)
and [transforming points](https://www.pbr-book.org/4ed/Geometry_and_Transformations/Applying_Transformations).
`./lab ingredients test` checks the planks against the mesh and the moving
brow against the frame. `./lab check water marks` checks the bow, stern,
shutter and pose on both crossings.

The boat keeper takes the starboard loom to push off and the port one
before gathering the blades. His hands can rest on his thighs only while
the oars trail. Use [British Rowing's exercises](https://www.britishrowing.org/knowledge/rower-development/british-rowing-technique/rowing-exercises/)
for the order of recovery, feathering and the catch. Our fixed thwart
keeps the boots planted. `Tender.Oar` sets both the working interval and
the grip along the shaft. `Boatman` uses the cutter's full rotation to
place the palm, including the sideways shift when a wave rolls the boat.
Passengers sit square on the after plank and turn their heads to look
over the side. Turning the whole trunk can put a coat in the path of a
returning handle. `./lab check presentation day` compares the palm against
the moving shaft and samples the clothes of four passengers against the
rounded grips through both crossings.

The wind sea is a loop of 44 travelling waves of equal steepness, each at the
speed its length has in deep water, after
[Tessendorf](https://people.computing.clemson.edu/~jtessen/reports/papers_files/coursenotes2004.pdf).
Four sizes of the loop make the chop. What a pixel is too coarse to show widens
the glitter instead, after [Bruneton and colleagues](https://hal.inria.fr/inria-00443630)
and [Kaplanyan and colleagues](https://research.nvidia.com/publication/2016-06_filtering-distributions-normals-shading-antialiasing).
The swell grows towards the beach by Green's law.

## Make and review a change

Start with the [workshop recipes](../tools/ingredients/README.md) for reusable
parts, [district fitting](../tools/checks/District/README.md) for placement and
[the live mix](../Assets/Labyrinth/Audio/SoundMix.cs) for timing. Run
`./lab check presentation` for pose, fit and acoustic regressions. Check
[placement and lighting in motion](review.md) under matching conditions.
Repair the most distracting fault first. Retain the ordinary case, a rejected
treatment and the worst failure. Preserve [60 FPS on the M5 Air](performance.md).

The [workshop](../tools/ingredients/README.md) uses original Labyrinth recipes.
Keep the author, source URL, license, redistribution terms, exact version or
hash, modifications, credits and reproduction steps with each outside input.
Review code and rights before use. Make no purchases or account commitments.
Ship only the permitted fitted assets and required notices. Keep raw libraries
out of the build.

Useful method references include [Holden on foot locking](https://theorangeduck.com/page/inverse-kinematics-foot-locking),
[Müller and colleagues on façade grammars](https://www.peterwonka.net/Publications/pdfs/2006.SG.Mueller.ProceduralModelingOfBuildings.final.pdf),
[Dorsey and colleagues on weathering](https://graphics.stanford.edu/papers/flow/)
and [NVIDIA on wind response](https://developer.nvidia.com/gpugems/gpugems3/part-i-geometry/chapter-6-gpu-generated-procedural-wind-animations-trees).
Credit the method separately from the rights to any assets.

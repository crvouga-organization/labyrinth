# Following an animal from shelter to food

## What a walker should see

A wet track bends round a boulder and ends at a drinking place. A bee lands
on the flower its colony depends on. At dusk a bird folds its wings and
settles on a real support. Each scene needs a home, a usable route and
a reason to leave. If a wall cuts the route, the animal cannot pass through
the wall to complete the scene.

## Evidence and approximations

- [Cornell NestWatch](https://nestwatch.org/learn/how-to-nestwatch/identifying-nests-and-eggs/)
  uses a nest's support, materials and form to identify its inhabitants.
  [Utah State University](https://extension.usu.edu/planthealth/research/gardening-for-native-bees)
  distinguishes soil nests and reused wood tunnels.
  [Seeley and Morse](https://link.springer.com/article/10.1007/BF02223477)
  observed small, low entrances and worn bark at wild honeybee cavities.
  Use the actual support for a cup, a ledge, excavated spoil or a hollow
  trunk. A colony record alone cannot justify a hanging hive.
- [Glacier Bay's field signs](https://home.nps.gov/glba/learn/nature/bear-sign.htm)
  include tracks along banks, pressed vegetation and rubbed trees. Give
  repeated travel a footprint in the substrate. The 4 m survey measures
  passages. It cannot locate last night's individual prints.
- [Quadruped gait observations](https://pmc.ncbi.nlm.nih.gov/articles/PMC2658658/)
  distinguish speed, support time and phase. Match the loaded foot's
  backward travel to the body's actual advance. Bend the limb to lift
  the returning foot. For a [frog jump](https://pmc.ncbi.nlm.nih.gov/articles/PMC8216972/)
  separate the crouch, hind-foot push, flight and landing brace.
  [Lizards](https://pmc.ncbi.nlm.nih.gov/articles/PMC7217971/) also bend
  laterally as a sprawled leg advances.
- [Arthropod coordination](https://pmc.ncbi.nlm.nih.gov/articles/PMC8427173/)
  changes with travel speed. A fast [fly](https://pmc.ncbi.nlm.nih.gov/articles/PMC7932689/)
  can support the body on a front and rear leg and the opposite middle
  leg. At lower speeds allow overlap. Preserve the different leg counts
  and lateral stance of a spider and a [shore crab](https://pubmed.ncbi.nlm.nih.gov/18089130/).
- [Wings change shape with speed](https://pmc.ncbi.nlm.nih.gov/articles/PMC5493806/).
  Fold the wrist on recovery, extend it to glide and bring the feet down
  before contact. [Dragonflies](https://pmc.ncbi.nlm.nih.gov/articles/PMC9018384/)
  can phase their two wing pairs separately. At rates faster than a
  display can resolve, use the swept area of the stroke. Do not slow
  the flight path to make individual wingbeats visible.
- [Aquatic locomotion](https://journals.aps.org/prfluids/abstract/10.1103/PhysRevFluids.2.083102)
  relates tail frequency and excursion to length and cruising speed.
  Increase lateral amplitude toward the tail. A [snake](https://pmc.ncbi.nlm.nih.gov/articles/PMC2700932/)
  needs support along the bending body. A [snail](https://pmc.ncbi.nlm.nih.gov/articles/PMC6514465/)
  moves by waves in its foot. These are kinematic approximations.

## Trace and test

[FieldGuide](../../Assets/Labyrinth/Contracts/FieldGuide.cs) names the form,
adult length in metres, diet, activity and awake hours. [Atlas](../../Assets/Labyrinth/Contracts/Atlas.cs)
retains colony membership, range, support, food, water and prey. Natural
and renewed colonies have separate records. Use the renewed observations
for play. Convert geographic roots to the game's frame once, rotating
directions without translation. Keep all distances in metres, velocity in
metres per second, phase in cycles and angle in radians.

The route sampler needs the observed time from the room, independent of
how often a frame is drawn. An observer can enter halfway through a trip
and see the same animal and footing as a continuing observer. Mesh detail,
shadow range and camera direction may affect drawing cost only. The hunter,
grazer, farm and martins retain their existing authority, contacts and
interaction rules. Ordinary wildlife cannot change resources, payouts or
damage through a renderer.

Change the resource or close a passage on the same survey. Check the route,
feeding reach and contact. The home, geography and unrelated residents
should stay fixed. Observe dusk and dawn, skip frames, resume midway and
compare the same world time. Check every form for plausible dimensions,
ground or water contact, finite normals, valid indices, stable buffers
and zero pose allocations. Archived charts without an atlas keep their
existing inhabitants.

Run `./lab check presentation` and `./lab check world --epochs --seed 0 --count 20`
separately. Compare the busiest view at walking height and an unobstructed
approach to a colony. Report CPU, upload bytes, draw counts and browser
frame intervals on the same hardware as the four-player trip. An offline
skin study establishes neither the game's frame rate nor a successful
encounter.

# Wild beds after occupation

A lair is older than the village. Keep its species, population, historical root, food and water cells. After the last lot, tree and quarry cut, check sleeping places against surviving cover, the registered paths to work and the same door clearance as a farm hurdle. An animal may cross a lane during its day and still need to sleep away from it.

Try new beds at the current entrance first. A different entrance must fit the whole group, keep both original resources within reach over the actual ground, and leave neighbours in place. The town ledger records only successful changes as dated shelters. A record refers to its one-based colony site in the earlier animal map. The reader fits that choice, with no candidate search. Earlier charts have no such records and keep their previous routes. The log-crossing fixture removes the decisions for the original animals when it replaces those animals with its test walkers.

## Reproduce the cause

Run the fresh surveys and the separate walking check in this order.

```sh
./lab check world --epochs --seed 7 --count 4
./lab check maze --seed 7 --count 2 --only herds
```

For each recorded choice, `ShelterChecks` removes just the shelter records, keeps the occupied ground and journey geometry, and refits the original beds. It requires observed exposure before the change, full beds with both resources afterwards and identical historical colonies. It also checks a second independent fit against the ledger. The walking check disturbs real animals and follows their return. A nearby walker can cause a second real delay.

## Retained field observations

On the first page of seed 8, also the second page of seed 7, the eleven deer at colony 233 used the mill approach. In the matched historical survey the entrance was 20 m from the original root. Fitting beds to the remaining cover put it 12 m from that root, with a 12.29 m feed journey and a 25.75 m water journey. The authority watch left the crew at rest on deck and sampled each step until dawn. Over 28,106 steps the deer entered feeding or drinking 82 times, up from 34. All 24 hourly village observations matched.

For each animal and resident, measure the nearest point on the animal's supported horizontal body sweep. Count a pair for that tick only when heights overlap and the two radii overlap by more than 1 cm. On seed 8 resting overlaps went from 75 to zero. Moving and feeding overlaps fell from 3,050 to 576. A prolonged encounter contributes repeated observations. Keep the active crossing problem separate from the resting place.

The comparison over 41 retained chart pairs kept seven pairs unchanged and added a median 42 bytes per pair, at most 210. The measured median cost to fit both pages during creation was 438 ms on the Linux survey host, including the existing paths. This is separate from frame cost. Among 1,642 wild beds near surveyed journeys, 51 still lost local cover or faced heavy traffic and seven still overlapped a work route. On the first page of seed 1 the 21 hares in colony 272 had a dry drinking destination. Member 4 remained 0.64 m from the lane. Preserve that failed visit and its source even when a later survey can resolve it.

## When grading leaves a wet corner

Run `./lab check world --epochs --coast --seed 1 --count 2` to include both a filled centre and the projected water and ground meshes. The new shelter survey checks the four corners of the metre square carrying the old sounding only when that sounding has become dry. The remnant must be fresh, still in the recorded water cell and deep enough to drink at both the source and the fitted mouth. The ordinary walk checks the ground, grade, width and obstacles. The jaw fit must reach the same pool. The mesh uses that wet source too. Lowering the remnant below the soil in the cause check leaves the original food journey in place, loses the sip and prevents this shelter from being accepted.

On seed 1 the occupation raised the centre of cell 52507 by 22.04 cm over the original bed of a 13 cm pool. At 2.5 cm sample intervals, 0.160 m² remained wet in the same cell. The deepest measured point held 6.69 cm. The new entrance put all 21 beds at least 2.34 m from the work lane. The inward jaw contact at (131.919, −524.218) held 10.2 mm of fresh water. The original and revised watches each took 30,394 authority steps to the next dawn. The first recorded seven fruitless searches and no drinks. The second recorded 39 drinks with contact through all 1,595 full-sip ticks. All 24 hourly village states matched. Of 41 compared chart pairs only seed 1 added this decision. The two remaining work-lane overlaps in that set belonged to boars in group 301 of seed 8104.

# From catchment to town

## Common brief for the island teams

The browser game must remain playable throughout. Work on `overhaul`. Keep private trials and generated outputs outside commits. Start with the real principles and links to the sources you actually used in `docs/epochs/<owner>.md`. Identify quantities, how each is measured, model limitations, a changed cause and an unrelated invariant. Read [the project rules](../AGENTS.md), [owners](owners.md) and [art](art.md). Never use test routes, cameras, elapsed playing time, settlement or any other later state to create earlier facts. No stochastic placement, density lottery, salt-dependent scatter, seed exceptions, forward reads or silent changes. A seed can vary an input inside a physical rule. Trace every placement to the support and resource that made it possible. Reject conflicts. Use distinct streams for incidental variation.

[Atlas](../Assets/Labyrinth/Contracts/Atlas.cs) and [the field guide](../Assets/Labyrinth/Contracts/FieldGuide.cs) define values, [Chronology](../Assets/Labyrinth/World/Chronology.cs) defines order. Each stage takes immutable maps. Array construction transfers ownership once. Keep a pristine survey and each change as separate records. Survey coordinates are metres east and north. Convert game coordinates with `plan.Site.Frame.ToGeographic`, directions without the translation. Terrain, plots, animal routes and proof measurements retain their existing owners. All grid values are node-centred, north is +Z, cells in increasing Z then X. Sample metres at 4 m spacing, first and last nodes −704 to 704. A 64 m geographic chunk has 16×16 intervals, half-open with shared borders. Use `SurveyGrid.Owner` on the actual geographic root once. A neighbour or streaming order cannot move it. A map value covers causes for continuous features. For each discrete site retain its location, support height, physical extent, orientation, type, reason and source cell in the predecessor. Direction is a geographic unit vector when meaningful. The optional parent is a **one-based** site in the earlier layer. For the second growth pass use the ruin surface and the prior plant communities. Colony references are one based, zero when absent. Natural and renewed populations are separate.

## Owners

| Chapters | Production files relative to Assets/Labyrinth | Focused check in tools/checks/World | Notes owner |
|---|---|---|---|
| Geology and water | World/Watershed, Geology, supporting new files | CheckLand | land |
| Plant succession | World/Succession, Woodland and supporting files | CheckPlants | plants |
| Communities and ranges | World/FoodWeb, supporting files | CheckAnimals | animals |
| Ancient works | World/BeforeTime, Masonry, Reservation and their proofs | CheckAncients | ancients |
| Decay and access | World/AfterTime and supporting files | CheckRuins | ruins |
| Founding and recovery | World/Landfall, Settlement, Holding, Households, Travel, ProofSettlement | CheckTown | town |
| Flora and fauna traits | Contracts/FieldGuide and species data files | guide invariants | species |
| Fine ecology | Art plant models and placement | presentation | undergrowth |
| Land and water art | Art surface fitting, rock, water, sky | presentation | coast |
| Living animals | Rendering/Animals and its companions: forms, movement, places, what they notice | animals | wildlife |
| Inspect and compare | new debug inspector and map export files | export checks | maps |
| Cost, order and integrity | independent measurement tools | cold and repeat | budget |
| Integration | Contracts/Atlas, World/Surveyor, Chronology, Terrain, SurveyedIsland, Coast, chart codec, launch, proof coordination, capture | shared checks | lead |

Add the named partial method from `tools/checks/World/Epochs.cs` in a new file. Use `./lab check world --epochs --seed 0 --count 20`. Keep private reproductions in `.local/<owner>/`. Build in an ignored independent export when testing concurrently. Stick to C# 9 and existing Unity assembly boundaries, include .meta for every new Unity asset, avoid dependency and settings changes. Keep shared files compiling. Coordinate new contract fields with the lead before editing them. Name production paths in each scoped commit.

Every stage is provisional until its upstream stages have passed. Acceptance requires the first 20 consecutive seeds, known counterexamples, unseen seeds, day and night motion, real visual inspection by an independent critic, and published evidence on five seeds. Secondary observers audit actual island output beyond the design examples. The lead maintains the failure log, updates the PR, and verifies packaged browser gameplay with sound, persistence and the M5 four-player trip. The creation ceiling is 20 seconds including both landfalls. The frame target is 60 FPS. Keep computation in the creation worker, bound installed content and leave existing charts alone.

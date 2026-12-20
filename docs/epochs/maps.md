# Read the survey

The map is a read-only observation of the admitted chart. The workshop
and the player share the projection, legend and explanations. Neither
uses a validation walk, a solution, elapsed time or camera placement to
generate a fact. Work began at `7b176e2` on `overhaul`.

## Measurements and provenance

* [GDAL's pixel convention](https://gdal.org/en/stable/tutorials/geotransforms_tut.html)
  places the first sample at the middle of the first pixel. Here that is
  704 m west and 704 m north. One step right adds 4 m east. One step down
  subtracts 4 m north. All six maps use the same 353 by 353 nodes. Rotate
  a world hit back with `IIsland.Frame.ToGeographic` before indexing.
* Following [Brewer's distinction between ordered and nominal data](https://colorbrewer2.org/learnmore/schemes_full.html),
  use lightness for magnitude, different hues for different processes and
  the same thresholds on every seed. Exact values accompany the colours.
  The map records original bed and water levels, plant strata and yield,
  animal use and colonies, intact construction, decay and settlement.
  Keep first growth and animal ranges separate from the returns after decay.
* [Atlas](../../Assets/Labyrinth/Contracts/Atlas.cs) owns cell values, site
  reasons, source cells and one-based support and colony references.
  [FieldGuide](../../Assets/Labyrinth/Contracts/FieldGuide.cs) owns species
  traits. Cells are zero-based. Heights, ranges and radii are metres,
  current is east and north in m/s, temperature is Celsius, grade is
  rise/run and byte fractions are measured against 255. A spatial match
  is evidence of proximity only. Follow recorded links for provenance.
  A missing parent, missing species or older chart must stay missing.
* Only an explicit inspection reads the rendered surface. The player owns
  selection and input focus. The session continues with neutral commands.
  Do not create colliders, keep a second district in memory or change
  simulation, room traffic, saves, route visibility or the camera.

## Reproduce

In play press **Shift + I** to open the inspector. Use the map to select
a sample or switch to the scene and click a visible surface. Escape
returns to play. During a hosted expedition protect the puzzle layout
and any concealed sites. A chart without the survey reports that fact
and never triggers a new survey.

From the project root export the five consecutive workshop surveys with

```sh
./lab check world --maps .local/atlas-tools/maps --seed 0 --count 5
```

Keep the output private. These are offline observations of
`Chronology.Survey`. A failed survey belongs with the batch. Never replace
it with a more attractive seed. Change one donor or measured input in the
fixture and check the matching explanation changes while the original
coast, orientation and unrelated plant pass stay fixed. Check both corners,
off-chart clicks, one-based links and an absent atlas. Review the packaged
browser separately for focus, moving objects, occlusion and room secrecy.

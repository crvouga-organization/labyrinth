# Foundation checks

Run from the repository root. This offline test samples the mounted island directly.
It reconstructs the half-metre triangles used by the contact mesh, without loading
the Editor or measuring Unity collision response.

```sh
dotnet run --project migration/Portable -c Release -- foundations
dotnet run --project migration/Portable -c Release -- foundations --seed 7
dotnet run --project migration/Portable -c Release -- foundations \
  --index "content/islands/$(cat migration/catalogue/islands.sha256)"
```

The default survey covers both islands of five pairs beginning at 7, 0,
the largest unsigned 64-bit ID and two recorded first draws. The wrap pair
revisits 0. Use `--extended` for two additional pairs or `--seed` for one
arbitrary input. `--index` checks the existing collection and accepts a
single `--seed` filter.

## Matched comparison

For a change in the sample rule, freeze the original paired charts under an
unused local path. Each report and each captured chart is created once. A
failed grade or uneven support still leaves an observation report for comparison.

```sh
dotnet run --project migration/Portable -c Release -- foundations --extended \
  --freeze .local/foundation-pairs --report .local/foundation-before.json
# After changing the sample rule, mount the same bytes.
dotnet run --project migration/Portable -c Release -- foundations --extended \
  --charts .local/foundation-pairs --compare .local/foundation-before.json \
  --report .local/foundation-after.json
```

Use the same seed selection for both checks. The SHA-256 of the supplied pair
or index and the island ID identify each observation. The control digest
covers the placement, dimensions, reference elevations, sampled water, flow,
moisture, fertility, flood, cover, wear and independent heights on the coast
and away from the fittings. A changed control or missing case fails the run.

## Measurements

* Contact heights use the NW–SE split, with absolute coordinates even across
  tile boundaries. Each rectangle includes its corners, all internal ground
  vertices, edge intersections with the grid and diagonals, and a 41 by 41
  skim. The coffer also has a separate measurement inside its walls.
* The datum is the supported base. Signed extremes are relative to that
  plane. A positive `AboveTopMm` means terrain penetrates the coffer floor or
  exceeds a plate lip. The level tolerance is 0.1 mm.
* The six-metre margin checks the two face gradients in every half-metre
  cell. `MaxGrade` is rise over run. The near-boundary probe reports the
  largest absolute height change across 1/2048 m, with a 2 mm limit.
  The comparison rejects new faces at or below the 0.85 vertical normal
  threshold used for bearings. Existing steep terrain is reported separately.
  The coffer interior reuses the exterior transition, so it contributes no
  additional slope tests.

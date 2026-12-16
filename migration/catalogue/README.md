# Offline build inputs

The staging tool uses the .NET 10 SDK, the current chart reader and a pinned
collection of product data. NuGet package sources are disabled for this
project. No simulation, seed creation or network fetch runs during staging.

Run from the repository root with an absolute path to an empty
`StreamingAssets` directory in an isolated build.

```sh
dotnet run --project migration/catalogue -c Release -- verify
dotnet run --project migration/catalogue -c Release -- test
dotnet run --project migration/catalogue -c Release -- stage "$ASSETS/StreamingAssets"
```

The one-line lowercase SHA-256 in `migration/catalogue/islands.sha256` names
`content/islands/<hash>/`. That folder contains a 43,140-byte `islands.index`
and 38 separate Brotli streams named `<decimal seed>.island.br`. The hash
covers the entire index, which binds every expanded page by ID, byte size and
SHA-256. The authenticated build identity must include this index hash. Each
page is independently replaceable in a new collection. A change of compression
alone leaves its expanded identity intact.

The index also binds the operating wheel, surveyed dwellings, counter staff
and rural approaches. A mounted page exposes these through `ISettlement`.
Read at most `IslandIndex.Limit` bytes for the index and use its
`PageSize(seed)` for each expanded page. `IslandIndex.Mount` binds them
together. Opening a geometry page alone omits the settlement records.

Staging checks the pin, decodes each stream with its exact output limit,
rejects trailing bytes, verifies membership and opens each page through the
production reader. Files are written to a unique sibling, flushed and checked
before a directory rename makes the complete set visible. An occupied
destination is an error. An interrupted attempt leaves a disposable staging
directory and cannot replace another collection. The output is exactly
`StreamingAssets/Labyrinth/islands.index` plus the 38 `<seed>.island` files.
The runtime needs no compression tool or seed compiler to mount them.

The test command runs the same staging path in a temporary directory. It
checks the file list, reopens the collection, refuses an occupied destination,
introduces a missing page and an unrelated page after the first valid write,
and tests damage, truncated and oversized frames, trailing data and an
otherwise valid replacement page for the same ID.

## Produce a new collection

Only an explicit content build uses the encoder. Its input is a verified,
uncompressed collection in a directory named by the SHA-256 of its index.
Keep the current pin and collection intact until the candidate passes all
content and compatibility checks.

```sh
dotnet run --project migration/catalogue -c Release -- pack "$SOURCE/$INDEX_HASH" "$CANDIDATES"
```

Packing checks canonical page re-encoding, encodes one page per stream with
Brotli quality 5 and window 22, verifies exact decompression, then publishes
`$CANDIDATES/$INDEX_HASH/`. The command cannot change the trusted pin.
The selected 38-page collection measures 29,765,827 bytes compressed and
178,622,080 bytes expanded, plus its index. The largest compressed file is
933,811 bytes. The reader may select an individual page without loading
the complete expanded collection.

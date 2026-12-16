# Merged authority observations

These schema 1 fixtures come from the Linux x64 release-mode simulation at
`4df38544ff5f5e661dcd310b4c503804f9bf8c7c`. The replay uses public inputs
from the scenario bot. No editor, renderer, installed profile, external room,
speaker or credentials participate. These observations establish baseline
behavior only. Unity parity and installed play remain separate tests.

Run `python3 migration/reference/capture.py extract` from the checkout to
obtain 20 original-format checkpoint samples under a private, fresh directory.
This command verifies every size and SHA-256 and works without Git or Cargo.
The xz stream contains consecutive samples in lexical order of the keys of
`history-v1.json`. Names, sizes and boundaries are fixture metadata only.
A converter must read the format without consulting sample offsets.

## Reproduce the baseline

Run `./lab verify --baseline` for the integrated checks against the frozen
observations. The commands below run the original version separately.

Use Python 3.12 or newer on Linux, the pinned Git object and the repository
Rust toolchain. Each command verifies the archived input tree, uses a single
build worker, writes private evidence under `.local/reference`, and compares
the observations against checked-in data. Only an explicit `--record`
refreshes an observation. No normal build, test or game should call these
temporary tools. Remove the observers and original-format files once the
isolated converter has been verified and current-format fixtures replace them.

| Argument to `python3 migration/reference/capture.py` | Evidence |
|---|---|
| `golden` | Initial deck state, fresh, duplicate and late commands, clamped voice level and empty-room pause |
| `landing` | All 551 commands and resulting positions and angles through the first dry landing |
| `survey` | Compare the 38 original surveys, terrain vertices, occupied sites, groves and tread samples |
| `survey --room PATH` | Compare the same facts on a private copy of either verified room chart |
| `voyage` | Record the bot's two voyages and check all 27 restored checkpoints and all inputs |
| `replay` | Run the frozen inputs against a new expedition without asking the bot for any decisions |
| `life` | Observe from dawn to dawn, obstruct the farmer's walk, restore under load and replay |
| `chart` | Create the 1082 and 1083 survey twice, reopen, validate all banks and reject truncated and damaged charts |
| `wrap` | Create the maximum u64 and zero pair twice, checking the requested ID separately from catalogue order |
| `history` | Measure save fields, test the original reader and check the frozen samples |

Each object in the gzipped NDJSON is one operation. The initial state has
seat 0 aboard the home ship on bundled island 7. An input consumes one
simulation step. A `reload`, `leave` or `join` changes the lifecycle without
advancing time. The key of each reload in `voyage-v1.json` starts with the
voyage number. In the bundled collection the next draw is 12. Seeded room
creation instead draws the requested seed and its wrapping successor.
All seed IDs are decimal strings. Small sequence and tick values here are
exact integers. Positions denote feet in metres with positive Z towards
shore. Walk vectors are in world axes. Yaw and pitch are radians.

The merged run secured at ticks 13,592 and 13,950 respectively. The first
grip in each voyage and both stowing checkpoints precede payout. The saved
trace includes duplicate use and next-voyage requests. On both landfalls the
carrier and the item crossed the shortcut and exited the outer gate. The
two final display IDs and complete checkpoint BLAKE3 hashes must reproduce
exactly in the baseline. These hashes measure the original solver, including
its internal state. New physics needs independent contact and pose tests.

The field fixture measures the ordinary midpoint of the first farmer's
walk, reserves an offline obstruction there at setup and keeps a stationary
observer aboard. At tick 1,658 it reloads identical bytes in both branches.
In one branch the reserved player connects. The nearest passing distance
becomes 0.839 m, feeding is 46 ticks later and harvest 49 ticks later.
The shelter, rows, pasture and drinking place remain unchanged. All twelve
residents were observed sleeping at home and all three sheep resting in
shelter. The next dawn is tick 33,090 in each run. The load replay checks
60 further ticks from the first 1 kg bundle. This is a single island.

## Original survey observations

`survey-v1.json` follows the ordered ID list of the installed collection.
The combined source SHA-256 covers the consecutive binary SHA-256 values
for worlds, inlet, town, commerce, grove, husbandry, valley, biome, basin,
tracks and haven in that order. A second digest covers the millrace and
lanes sources. Room fixtures use the digest of their complete chart.
The observer calls the original public
survey APIs. Its private intermediate files contain little-endian float32
coordinates and heights. The tracked fixture keeps their SHA-256 values.

- `natural` covers all 577 × 577 original elevations, scanning X within Z.
  `land` counts the vertices strictly above sea level. `occupied` covers
  the same grid after settlement, excluding the fine works where the
  trigonometric model is compared by distance tolerance.
- `geometry` binds the frame, addresses, farm and works positions, bridge,
  plots with doors and trades, district masonry and connected inland walk.
  `trees` binds every stem position, height and u64 growth identity in the
  order of the tile survey. `next` records the draw after runs 0, 1 and
  the maximum u64 from each of the original 38 IDs.
- `settlement` binds wheel drive dimensions, phase and flow, six grazing
  sites and farm trailhead, all twelve assigned dwellings and household
  records, the seller assignment and each point of the counter walk.
  `wheel` compares the absolute rotation, entry phase and lift phase at
  0, 3.25 and 180 seconds.
- A sample stores X, Z, occupied elevation, water level, moisture,
  fertility, flood risk, potential cover, historical wear and horizontal
  flow X and Z. Water is the highest applicable natural river, pond or
  sea level. A dry sample can have a water level below its surface.
  `trade` stores channel, stock, price and the abandonment flag.
  `climate` stores month-zero rain in millimetres, latitude in radians,
  daylight hours, humidity and air temperature in Celsius.

See the [conversion checks](../Portable/Conversion/README.md) for the
current-format reader, independent comparisons and unsupported data.
`conversion-v1.json` binds the measured source commitments to the
normalized index, page counts and lengths, and both complete room chart
digests. Those are post-conversion receipts. Changing the observer never
refreshes them. Verify the three independently reconstructed outputs
before promoting a new pin.

## Save boundaries

The history command temporarily registers one unit test in the private
archived simulation to access its existing historical writers. It restores
the original file after the command. All other observers run as a standalone
example on the unchanged archive. The samples contain the inner expedition
only. The envelope, generations, claims and tickets have separate tests in
the delivery folder.

- `historical` is the actual sanitized four-seat v7 payload in
  `tools/fixtures/authority-v7.gz`. The other numbered samples are synthetic
  legacy shapes emitted by the merged code. They do not establish coverage
  of every historical build. Draw 39 maps to 7 only before v12. Early v4
  ends immediately after residents, while a partial flock fails.
- `stowing` and `banked` come from a legal voyage. `paid-12` serializes the
  same successful voyage using the v12 writer and checks the restored display.
  The synthetic v7 flag preserves the individual trophy without creating a
  new physical award.
- `passenger` records seat 1 disconnected during crossing. The reserved
  position moves with the launch. Reload and reconnect reached the quay.
  `outcrop` uses a test start near a surveyed rock to exercise the
  `LROCK001` compression envelope.
- Ranges are half-open byte offsets after terrain expansion. The original
  bytes and their digest remain separate. `online`, `trophies` and
  `participants` are bit masks with seat 0 at the low bit. The recorded
  restored and next-step hashes follow an exact save/reload. Every sample
  also rejected one-byte truncation and a trailing byte.

Each chart stores 24 ordered little-endian length-prefixed banks, each with
its own 32-byte BLAKE3 footer. Its header is `MILLc101`, a u32 revision and
a u64 requested seed. The outer BLAKE3 footer and the 88-byte room signature
are separate from the SHA-256 of the complete file. The 21,619,042-byte
1082 chart and 21,747,012-byte upper-bound chart remain private.
The two independent creations of each chart had identical bytes.

# Measured behavior

The motion and village observations come from local Linux x64 simulation
runs with a bot and a fixed 30 Hz step. The room constants describe the
public invitation and storage contract. No player profile, ticket, save,
room history or chart is required. The build pins the SHA-256 of each
file in `Checks.csproj`. Change expectations only with independently
measured evidence.

Schema 1 uses decimal strings for unsigned island IDs. Input sequence
numbers, acknowledgments, slots, clock units and ticks are integers.
Positions are in metres, with Y up and +Z toward shore on the landing.
Walk vectors use world X and Z. Yaw and pitch are radians, with positive
yaw from +Z toward +X. Voice is a level, with an admitted maximum of 100.

| Observation | Behavior checked |
|---|---|
| `admission-v1.json` | Seat 0 starts on the deck at island 7. Five inputs arrive in sequence order 1, 1, 3, 2, 4. Repeated and late commands leave the accepted look, slot and clamped voice unchanged. Leaving the room stops its clock. The level-deck check allows 1 mm horizontal and 25 mm vertical drift. |
| `landing-v1.json` | Each of 551 commands has an observed tick, clock, acknowledgment, look, foot position, launch phase and boat position. The phase and command schedule must match. Boat drift stays below 1 mm. The open-loop foot limits are 450 mm horizontal, 25 mm on deck and under 40 mm on the pier. |
| `inputs-v1.ndjson.gz` | The gzip stream contains 27,547 input rows, 27 reload markers, two departures and two joins. Inputs include three duplicate sequences. The last accepted sequence is 27,544. Each reload names an observation in the voyage file. A lifecycle row consumes no game step. |
| `voyage-v1.json` | Every named checkpoint gives the expected acknowledgment. Each start gives the seat coordinates, island and supply count. Each banking gives the win, trophy, hold count, display order and grip. This recorded pair visits 7 and 12. Generated pairs use the unsigned successor rule, including wrap to zero. |
| `life-v1.json` | The field rows, pasture, shelter, water and obstacle are measured in metres. At tick 1,658 the same save branches into an ordinary walk and a blocked one. The test compares the first loaded return, delivery, harvest, passing clearance, walking distance, twelve bed times, three sheep rests and dawn. The loaded replay includes a check after 60 ticks. Synthetic streets allow 10 seconds for farm arrivals, under 45 seconds for sheep rest, under 20 cm for passing clearance and under 12% for distance. Bed and dawn ticks are exact. |
| `room-v1.json` | The origin strings, TCP port, seats, timeouts in seconds, byte ceilings, chunk window and maximum generation constrain admission and storage. A rejected greeting contributed its protocol number and 108-byte length. The check changes only the protocol of a current greeting, then also pads it to the measured length. Neither attempt may acquire a seat. |

The following SHA-256 digests identify the measurement inputs before field
selection. The compressed command stream is identical to the measurement.

| Observation | Input SHA-256 |
|---|---|
| Admission | `1a96272478df9fe540542138273062f2cd50d0ac1a544cb4833759541ee6f25f` |
| Landing | `758664adab3e087812772057a4c3c0af646ad1b774e311374b4db0173afeb851` |
| Inputs | `bbac918eeb0e7134299f34e7309da380bd30ad16d7a15c42f630f406419d8e9c` |
| Voyage | `0485a45875d3b072936d6e896dbb9446515b6b18b60a1367044fc54ce7c30e8d` |
| Life | `360af5d428af4dd08f53146d3f13eceaf63933ebf9f5f33832aa7dbb53c51160` |
| Room | `9c4c6c8f3dc32bfc987aab9d4f7c700a5580ab862b308702da7cd147a60dd341` |

# The home schooner

The ship travels with the crew. Its oak deck, reefed gaff sails, vermilion
deckhouse, cargo and port-side cabinet are one reusable kit. The only input
to the variation in timber wear and stave colour is the shipwright's seed
in `recipe.json`. Changing island moves the entire kit to the anchorage.
It does not grant a trophy or pick a different hull.

## Deck and keel

[The survey](../../../wire/src/flagship.rs) owns the dimensions. The local
origin is the deck centre and +Z points from stern to land. The 21 m hull
spans 6.50 m amidships. Its 2.30 m bow opening meets the 9 m launch at the
outer end of the same approach the harbour survey used. Both walking decks
are at `harbor::DECK`. Planking is flush across the seam. The outer hull,
rails and boarding cut use the same table of stations as the side colliders.
Each rectangular collision strip includes the small triangle outside the
rail and conservatively takes the narrower end of its span. The largest
such inward allowance is 26 cm at the transom.

The keel reaches 1.20 m below the still sea. Check the vertices of every
two-metre seabed triangle touched by the rectangular envelope, including
the corners outside the cutwater. Require 20 cm of spare depth. In the
first 38-island basin survey the median minimum depth was 4.422 m. World 9
was shallowest at 1.56 m on the vertex (-30, -428), leaving 36 cm beneath
the keel. The wire test repeats the clearance check on the actual ground
with habitat adjustments. If a future coast fails, extend the offline
approach search for the whole ship. Never shift one island's anchorage.

The cargo cradle sits 1.62 m to starboard and 3.05 m forward. The bronze
jaws enclose the current Tideglass above `harbor::LIP`. The gameplay owner
resolves stowing and the moving clasp. The cabinet across the aisle holds
the four most recently recorded treasures in order, with the oldest on the
left as seen from the gangway. When a new win is credited, the four earlier
pieces stay on their mounts while the current item is still in the cradle.
The fifth entry joins the shelf only after departure. The inlaid numeral
beneath them shows the full count. Each recovered piece uses the [same original brass cage and
pearl](../harbor/tideglass.rs) as the carried Tideglass. Seal colour and
orientation use the recorded 64-bit island identity directly. The seal is
decorative and can repeat. Viewing a trophy never requires an old terrain
page to be installed.

## Workshop and checks

The kit uses Labyrinth's original geometry and existing [timber and woven
cloth studies](../pigments/README.md). The shared [wind shader](../../assets/wind.wgsl)
bends the middle of each sail while leaving the attachment points fixed.
Pennants bend more towards their free ends. The [harbour water](../harbor/README.md)
provides the moving waterline. The walking deck stays at the physical deck
height. Ropes use a parabolic sag approximation and the sail belly is a
pre-shaped cloth surface with wind weights. This is an anchored vessel,
without simulated sail loads or wave motion of the rigid deck.

Run the compiler explicitly. The kit has a 6,000,000 byte ceiling and a
46,000 triangle workshop budget. The first bake contained 22 pieces,
27,384 triangles and 3,162,104 bytes. Repeat the carrying clearance checks
under three timber variations. Test the display at zero, the transition
from nine to ten, the maximum count, and a prior island with a high ID.

```sh
python3 tools/content.py bake flagship
cargo test --locked -p wire --lib flagship::
cargo test --locked -p lab-paint --example flagship
cargo test --locked -p client flagship::
```

These checks cover geometry, placement and public observations. Visual
acceptance and sustained performance need a separate native voyage with
four players and the live mix on the target hardware.

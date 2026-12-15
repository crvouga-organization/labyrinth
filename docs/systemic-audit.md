# The Haven and its enclosing labyrinth

The town and working land lie inside the maze. Four entrances connect them to
the surrounding passages. Escaping through the outermost wall wins. The northern
yard's seal is optional. A visitor can wait, turn back or find another way.
Use these gaps to scope work in the existing district. Each row names a cause
to change and a consequence to verify.

| Domain and shared facts | Working today | Next change and proof |
|---|---|---|
| Land, water and soil · `wire::basin`, `region` | The 32 basin pages supply elevation, scour, grass and footfalls. The same climate index continues beyond the baked grid. Site weights and the pond's outline come from the Haven bank. Terrain outside the grid still uses a live survey. | Bake the remaining valley and gate cuts in tiles. Check seams against Rapier and change upstream flow to test a downstream bank. |
| Enclosure and goals · `wire::valley`, `physics::perimeter`, `sim` | Four inner gates and two outer shutters share a clock. The third outer break has no shutter. Collision and drawing use the same wall survey and actual lift. The five regions affect branching and wall height. Escape is verified on each page through player inputs. | Vary the cost of exploring remote passages through persistent local conditions. Check the same detour on consecutive days. Preserve shortcuts and allow a player to bypass regions. |
| Settlement, farms and mill · `terrain::homes`, `houses`, `client::hamlet` | Shared house lots and foundations, baked facades and a farm chosen for soil, grade and access. The miller harvests ripe grain. Buildings, yards and fittings largely follow fixed plans. The wheel has no water budget. | Derive plots from water and grade, paths from service trips and wheel speed from flow. Bake fittings, interiors and clearance together. Check doors, stairs, support and reachable handles. |
| Ecology, materials and light · `haven`, `grove`, `leafage`, `cumulus` | Compiled trunks and radii feed Rapier and rendering. Crown and cloud textures ship with mip levels. Branch geometry, grass and much surface wear still run during play. | Bake the remaining branch and ground cover meshes against trunk bounds, soil, age and use. Keep wind and cloud travel live. Compare silhouettes and shade across tile changes. |
| Residents and wildlife · `domain::village`, `flock`, `sim::inhabitants` | Work, grain, disturbances, fear and flock state survive checkpoints. The potter and courier respond differently to arrivals. The four residents have fixed homes and trades. No generational histories, food stores or pond wildlife yet. | Bake households, history and needs against real addresses. Replace location cutoffs with perception. Compare five quiet minutes with one interrupted visit and trace who could sense it. |
| Yard and carrying · `domain::forage`, `physics::mechanism` | Scent draws a grazer. Supported mass drives the guided lift. The fixed plate sums direct supporting contacts. Carrying uses a velocity target. | Bake the remaining `domain::layout` placements and validate reach. Test stacked loads and grip obstruction. Remove scent, call, animal or barrel independently and resume during travel. |
| Character motion, camera and sound · `client` | Poses, the mix and gate cues follow replicated movement and events. Much geometry, orchestration and occlusion is still computed live. | Bake body variations, rest poses, sockets, samples and acoustic zones. Validate a shared grip, feet on uneven ground, camera clearance and one audible impact per actual stop. |
| Network, saves and delivery · `wire`, `net`, `server`, `platform/cloudflare` | Rust owns the clock, physics and outcomes. Native and browser clients consume snapshots. Collision banks are pinned to compatible builds. | Verify a four-seat reconnection during obstruction. Bind save and handshake compatibility to the physical content digest before allowing independent collision releases. |

## Reproduce and extend

- Run `python3 -m unittest discover -s tools -p test_systemic.py` and
  `python3 tools/content.py check` first. Cargo metadata and rustfmt check
  local dependency paths, module ownership and compiler entry points without
  building the game. Review macro-generated inclusions and build script
  behavior separately. A clean graph cannot detect a generator rewritten inside a renderer.
- Use `cargo test --locked -p physics`, `cargo test --locked -p sim --test interactions`
  and `cargo test --locked -p sim --test yard -- --nocapture` for contact, changed causes
  and ordinary input. The authority uses `scenario` only in development tests.
- Run `python3 tools/content.py test valley` for the compiler. The Expedition
  sweep uses `cargo test --locked -p sim --test escape -- --ignored --nocapture`
  for every page. Review the live walk, mix and matched frame measurements under
  [review practice](review.md) before requesting artistic acceptance.

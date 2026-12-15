# The enclosing valley

Compare the production collision survey at the same scale. No game, browser
server or optional Python packages are needed.

```sh
python3 tools/content.py check valley
python3 wire/generators/valley/gallery.py 7 8
```

Open `.local/valley/gallery.html` offline. Choose a seed to inspect the
stone footprints. The five colours show increasing walking distance and height. The centre pin marks the town
start, amber diamonds mark dusk gates, teal arrows mark outer openings and
each circle adds 100 m. **Changes** compares the first two seeds. Grey walls
share a footprint even when their heights differ. Amber belongs to the first
survey and teal to the second. The four fixed gates turn ivory.

This is a developer survey. The 752 × 704 m Haven sits 64–160 m off
centre on each axis inside 1,648 × 1,600 m of enclosing works. The outer
footprint moves around the town so existing place coordinates stay local.
The older centred survey had a 448 m belt on all four sides. To compare
with an archived MILLv001 file use `--centered PATH`.

[Randomized Kruskal](https://weblog.jamisbuck.org/2011/1/3/maze-generation-kruskal-s-algorithm)
joins the cells. A [breadth-first flood](https://www.redblobgames.com/pathfinding/a-star/introduction.html)
from every gate ranks travel distance. Additional openings break more
walls near home than in remote spurs. Recompute distances after this erosion.
Each fifth of the ranked cells raises the local skyline. Proximity through
stone has no effect. These regions influence architecture and branching.
No progression counter or solution path is stored.

Three outer breaks vary in width and placement. A candidate must reach at least
the third distance band after erosion. The unguarded breach uses the deepest
band available on its face. This constrains distance without enforcing a
sequence of visits. In descending width order
the first opens by day, the second by night and the third has lost its
shutter. Independent force-limited Rapier motors share the daylight signal.
Test obstruction and escape through normal controls. No timer grants a win.

World seeds select a page modulo 32. Try `7 39` to check a repeated page.
To review a new bake without changing the bundled survey, run

```sh
python3 tools/content.py test valley
python3 tools/content.py bake valley --out .local/valley/trial --rebuild
python3 wire/generators/valley/gallery.py --bank .local/valley/trial 7 8
```

The gallery checks the recipe, SHA-256 receipt, size, record boundaries,
heights and outer openings of all 32 pages. The [runtime reader](../../src/valley.rs)
also checks the BLAKE3 trailer. The [recipe](recipe.json) caps the complete
bank at 820,000 bytes. Keep generated galleries local.

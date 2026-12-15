"""Compare three offline RG8 bakes with a fixed seed outside the game."""
import argparse
import base64
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[2]


def gallery(domain, seed):
    folder = ROOT / ".local" / domain
    folder.mkdir(exist_ok=True, parents=True)
    recipe = json.loads((Path(__file__).parent / domain / "recipe.json").read_text())
    default_seed, default_amount = recipe["args"]
    if seed is None:
        seed = default_seed
    leaves = domain == "leafage"
    amounts = (104, default_amount, 172) if leaves else (25, default_amount, 62)
    parts = [f'<!doctype html><meta charset=utf-8><title>{domain}</title><body class="{domain}">',
             """<style>
body{display:flex;flex-wrap:wrap;font:16px system-ui}figure{margin:10px}
canvas{width:min(460px,90vw);display:block}figcaption{margin:.4em 0}
</style>"""]
    for amount in amounts:
        bank = folder / f"{seed}-{amount}.pack"
        subprocess.run(["cargo", "run", "--quiet", "--locked", "-p", recipe["package"],
                        "--example", recipe["example"], "--", bank, str(seed), str(amount)],
                       check=True, cwd=ROOT)
        pixels = bank.read_bytes()[8:8 + 512*512*2]
        data = base64.b64encode(pixels).decode()
        coverage = round(sum(p >= 128 for p in pixels[::2]) * 100 / (512 * 512))
        label = f"{amount} shoots" if leaves else f"{amount}% requested"
        parts.append(f"""<figure><figcaption>Seed {seed} · {label} · {coverage}% cover</figcaption>
<canvas width="512" height="512" data-tile="{data}"></canvas></figure>""")
    parts.append("""<script>
for(const tile of document.querySelectorAll('canvas')){
  const data=atob(tile.dataset.tile), ctx=tile.getContext('2d'), img=ctx.createImageData(512,512);
  for(let i=0;i<data.length;i+=2){
    const k=data.charCodeAt(i+1)/255;
    const on = data.charCodeAt(i) >= 128;
    const leaf = on ? [18+194*k,57+171*k,47+46*k,255] : [11,53,53,255];
    const sky = on ? [101+154*k,129+117*k,163+70*k,255] : [64,143,197,255];
    img.data.set(document.body.className === 'leafage' ? leaf : sky, 2*i);
  }
  ctx.putImageData(img,0,0);
}
</script>""")
    page = folder / f"{seed}.html"
    page.write_text("\n".join(parts), encoding="utf-8")
    print(page)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("domain", choices=["leafage", "cumulus"])
    parser.add_argument("seed", type=int, nargs="?")
    args = parser.parse_args()
    gallery(args.domain, args.seed)

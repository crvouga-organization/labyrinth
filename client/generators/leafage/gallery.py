"""Compare prefiltered branch coverage at three densities outside the client."""
import base64
from pathlib import Path
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[3]


def gallery(seed, folder):
    folder.mkdir(exist_ok=True, parents=True)
    parts = ["""<!doctype html><meta charset=utf-8>
<title>Leaf wash</title><style>
body{display:flex;flex-wrap:wrap;font:16px system-ui}figure{margin:10px}
canvas{width:min(460px,90vw);display:block}figcaption{margin:.4em 0}
</style>"""]
    for shoots in [104, 148, 172]:
        bank = folder / f"{seed}-{shoots}.pack"
        subprocess.run(["cargo", "run", "--quiet", "--locked", "-p", "wire", "--example", "leafage",
                        "--", bank, str(seed), str(shoots)], check=True, cwd=ROOT)
        pixels = bank.read_bytes()[8:8 + 512*512*2]
        data = base64.b64encode(pixels).decode()
        coverage = round(pixels[::2].count(255) * 100 / (512 * 512))
        parts.append(f"""<figure><figcaption>Seed {seed} · {shoots} shoots · {coverage}% cover</figcaption>
<canvas width="512" height="512" data-tile="{data}"></canvas></figure>""")
    parts.append("""<script>
for(const tile of document.querySelectorAll('canvas')){
  const data=atob(tile.dataset.tile), ctx=tile.getContext('2d'), img=ctx.createImageData(512,512);
  for(let i=0;i<data.length;i+=2){
    const k=data.charCodeAt(i+1)/255;
    img.data.set(data.charCodeAt(i)?[18+194*k,57+171*k,47+46*k,255]:[11,53,53,255],2*i);
  }
  ctx.putImageData(img,0,0);
}
</script>""")
    page = folder / f"{seed}.html"
    page.write_text("\n".join(parts), encoding="utf-8")
    print(page)


if __name__ == "__main__":
    gallery(int(sys.argv[1]) if len(sys.argv) > 1 else 7143, ROOT / ".local/leafage")

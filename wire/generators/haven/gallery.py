"""Render the committed land-use masks without starting the game."""
import argparse
import base64
import json
from pathlib import Path
import struct
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "tools"))
import content


def compare(folder, seeds):
    content.check(content.recipes()["haven"], folder)
    data = (folder / "haven.pack").read_bytes()[8:-32]
    if len(data) != 8853 * 32:
        raise ValueError("Incorrect MILLn001 page size")
    for seed in seeds:
        page = data[8853 * (seed % 32):][:8853]
        yield [str(seed), *struct.unpack_from("<10f", page),
               base64.b64encode(page[40:2778] + page[2780::3]).decode()]


HTML = """<!doctype html><meta charset="utf-8"><title>Haven · Land use</title>
<meta name="viewport" content="width=device-width,initial-scale=1">
<style>
body{max-width:728px;margin:auto;font:14px/1.5 var(--font-sans,system-ui)}
header,nav{display:flex;align-items:center;justify-content:space-between;flex-wrap:wrap;gap:6px}
button{cursor:pointer;border:1px solid var(--border,#7f8c93);border-radius:6px;color:inherit;
background:transparent;font:inherit;padding:4px 12px}
button[aria-pressed=true]{background:var(--primary,#143341);color:var(--primary-foreground,white)}
canvas{display:block;margin:9px 0;width:100%;border-radius:8px}
</style>
<header><strong>Haven · Land use</strong><nav></nav></header>
<canvas width="1504" height="1408" aria-label="Survey of the 752 by 704 metre central valley"></canvas>
<div aria-live="polite"></div>
<small>Offline land suitability · 100 m grid · North up · Habitat weights and shore moisture</small>
<script>
const plans=__PLANS__, ctx=document.querySelector("canvas").getContext("2d");
ctx.scale(2,2);ctx.translate(376,8);
function label(x,z,text){
  ctx.textAlign="center";ctx.font="bold 17px system-ui";ctx.lineWidth=5;
  ctx.strokeStyle="#102b33";ctx.strokeText(text,x,-z);
  ctx.fillStyle="#fff0ce";ctx.fillText(text,x,-z);
}
function show(i){
  const [seed,px,pz,y,r,fx,fz,gx,gz,x,z,encoded]=plans[i], a=atob(encoded);
  document.querySelectorAll("button").forEach((b,j)=>b.setAttribute("aria-pressed",i===j));
  ctx.fillStyle="#132d36";ctx.fillRect(-376,-8,752,704);
  ctx.fillStyle="#23424b";
  for(let j=-3;j<=3;j++){
    ctx.fillRect(j*100,-8,1,704);ctx.fillRect(-376,344+j*100,752,1);
  }
  function patch(x,z,start,size,step,tint){
    const center=(size-1)/2;
    let total=0;
    for(let k=0;k<size*size;k++){
      const w=a.charCodeAt(start+k)/255;
      ctx.globalAlpha=w;ctx.fillStyle=tint;
      ctx.fillRect(x+(k%size-center)*step-step/2,-z+(center-Math.floor(k/size))*step-step/2,step,step);
      total+=w;
    }
    ctx.globalAlpha=1;
    return (total*step*step/10000).toFixed(1);
  }
  const woods=patch(fx,fz,0,37,8,"#377962"), grass=patch(gx,gz,1369,37,8,"#b59f62");
  patch(px,pz,2738,45,2,"#69c5ca");
  ctx.fillStyle="#c49145";ctx.fillRect(x-34,-z-20,68,40);
  ctx.fillStyle="#d5cdb1";ctx.fillRect(-365,300,730,2);
  ctx.fillRect(-9,352,10,10);
  for(const [u,v] of [[0,0],[0,691],[-370,344],[370,344]]){
    ctx.fillStyle="#ffb645";ctx.fillRect(u-5,v-5,10,10);
  }
  label(-4,-383,"Saffron Mill");label(x,z-6,"Farm");
  label(fx,fz,"Forest"); label(gx,gz,"Plain");label(px,pz-58,"Pond");
  document.querySelector("div").textContent="Weighted extent • Forest "+woods+" ha · Plain "+grass+" ha · Water at "+y.toFixed(2)+" m";
}
plans.forEach(([seed],i)=>{
  const b=document.createElement("button");b.textContent="Seed "+seed;b.onclick=()=>show(i);
  document.querySelector("nav").append(b);
});
show(0);
</script>"""


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("seeds", type=int, nargs="*", default=[7, 8])
    parser.add_argument("--bank", type=Path, default=content.BUNDLED)
    args = parser.parse_args()
    if any(not 0 <= seed < 2**64 for seed in args.seeds):
        parser.error("Use unsigned 64-bit seeds.")
    try:
        plans = list(compare(args.bank, args.seeds))
    except (OSError, ValueError) as exc:
        parser.error(f"{exc}. Run python3 tools/content.py check haven")
    out = ROOT / ".local/haven/gallery.html"
    content.write(out, HTML.replace("__PLANS__", json.dumps(plans)).encode())
    print(out)

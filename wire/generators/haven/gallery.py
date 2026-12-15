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
    count, mask, step, bank, spacing = struct.unpack_from("<H4B", data)
    shore = 48 + 2 * mask**2
    stride = shore + 3 * bank**2
    if len(data) != 8 + stride * count:
        raise ValueError("Incorrect MILLn003 habitat directory")
    pages = {struct.unpack_from("<Q", data, i)[0]: data[i:i+stride]
             for i in range(8, len(data), stride)}
    if len(pages) != count:
        raise ValueError("Repeated habitat ID")
    for seed in seeds or pages:
        if seed not in pages:
            raise ValueError(f"World {seed} is absent from this release")
        page = pages[seed]
        yield [str(seed), mask, step, bank, spacing, *struct.unpack_from("<10f", page, 8),
               base64.b64encode(page[48:shore] + page[shore+2::3]).decode()]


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
<canvas width="1792" height="1792" aria-label="Island habitat weights"></canvas>
<div aria-live="polite"></div>
<small>Offline land suitability · 100 m grid · North up · Habitat weights and shore moisture</small>
<script>
const plans=__PLANS__, ctx=document.querySelector("canvas").getContext("2d");
const radius=Math.ceil(Math.max(...plans.map(([,m,step,b,s,x,z,,,fx,fz,gx,gz,ax,az])=>
  Math.max(Math.abs(x)+b*s/2,Math.abs(z)+b*s/2,Math.abs(ax)+34,Math.abs(az)+20,
    Math.max(Math.abs(fx),Math.abs(fz),Math.abs(gx),Math.abs(gz))+m*step/2)))/100)*100;
ctx.translate(896,896);ctx.scale(896/radius,896/radius);
function label(x,z,text){
  ctx.textAlign="center";ctx.font="bold 17px system-ui";ctx.lineWidth=5;
  ctx.strokeStyle="#102b33";ctx.strokeText(text,x,-z);
  ctx.fillStyle="#fff0ce";ctx.fillText(text,x,-z);
}
function show(i){
  const [seed,m,step,b,spacing,px,pz,y,r,fx,fz,gx,gz,x,z,encoded]=plans[i], a=atob(encoded);
  document.querySelectorAll("button").forEach((b,j)=>b.setAttribute("aria-pressed",i===j));
  ctx.fillStyle="#132d36";ctx.fillRect(-radius,-radius,radius*2,radius*2);
  ctx.fillStyle="#23424b";
  for(let j=-radius;j<=radius;j+=100){
    ctx.fillRect(j,-radius,1,radius*2);ctx.fillRect(-radius,j,radius*2,1);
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
  const woods=patch(fx,fz,0,m,step,"#377962"), grass=patch(gx,gz,m*m,m,step,"#b59f62");
  patch(px,pz,2*m*m,b,spacing,"#69c5ca");
  ctx.fillStyle="#c49145";ctx.fillRect(x-34,-z-20,68,40);
  label(x,z-6,"Farm");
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
    parser.add_argument("seeds", type=int, nargs="*", help="Exact installed IDs, or all if omitted")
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

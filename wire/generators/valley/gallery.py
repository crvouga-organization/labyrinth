"""Compare compiled collision surveys. Add --centered after the seeds for the old first seed."""
import argparse
import base64
import json
from pathlib import Path
import struct
import sys

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / "tools"))
import content

CENTERED = ROOT / ".local/valley/centered.pack"


def read_pages(raw, seeds, old=False):
    version = b"MILLv001" if old else b"MILLv002"
    if raw[:8] != version:
        raise ValueError(f"Expected {version.decode()} survey")
    pages, offset = {}, 8
    wanted = {seed % 32 for seed in seeds}
    for page in range(32):
        if old:
            *coords, count = struct.unpack_from("<7h", raw, offset)
            offset += 14
            bounds = (-824, -1144, 824, 456)
            exits = [(x, z, 5) for x, z in zip(coords[::2], coords[1::2])]
        else:
            *header, count = struct.unpack_from("<14h", raw, offset)
            offset += 28
            bounds = header[:4]
            exits = [header[k:k + 3] for k in (4, 7, 10)]
        west, south, east, north = bounds
        if not (west < -376 and south < -696 and east > 376 and north > 72
                and 1 <= count <= 2500):
            raise ValueError(f"Invalid bounds or wall count on page {page}")
        walls = list(struct.iter_unpack("<5h", raw[offset:offset + count * 10]))
        offset += count * 10
        # Survey bounds run along the centre of the six-metre outer wall.
        if (len(walls) != count or min(a for a, *_ in walls) != west - 3
                or min(w[1] for w in walls) != south - 3
                or max(w[2] for w in walls) != east + 3
                or max(w[3] for w in walls) != north + 3):
            raise ValueError(f"Footprint and outer bounds disagree on page {page}")
        for a, b, c, d, h in walls:
            valid_height = 36 <= h <= 150 if old else 54 <= h < 139
            if not (a < c and b < d and valid_height):
                raise ValueError(f"Invalid wall on page {page}")
        faces = set()
        for x, z, width in exits:
            vertical = x in (west, east) and south < z < north
            horizontal = z in (south, north) and west < x < east
            if not (vertical or horizontal) or not 2 <= width <= 6:
                raise ValueError(f"Invalid outer opening on page {page}")
            faces.add(("x", x) if vertical else ("z", z))
            # Check the entire aperture, allowing the jambs to touch its ends.
            runs = ([(b, d) for a, b, c, d, _ in walls if a <= x <= c] if vertical else
                    [(a, c) for a, b, c, d, _ in walls if b <= z <= d])
            mid = z if vertical else x
            if (any(lo < mid + width and hi > mid - width for lo, hi in runs)
                    or not any(hi == mid - width for _, hi in runs)
                    or not any(lo == mid + width for lo, _ in runs)):
                raise ValueError(f"Outer opening does not match its jambs on page {page}")
        if len(faces) != 3:
            raise ValueError(f"Repeated outer face on page {page}")
        if page in wanted:
            pages[page] = dict(bounds=bounds, walls=walls, exits=exits, old=old)
    if offset + 32 != len(raw):
        raise ValueError(f"Unexpected length for {version.decode()}")
    return [dict(seed=str(seed), **pages[seed % 32]) for seed in seeds]


def survey(folder, seeds, centered=None):
    specs = content.recipes()
    content.check(specs["valley"], folder)
    plans = read_pages((folder / "valley.pack").read_bytes(), seeds)
    if centered:
        plans.extend(read_pages(centered.read_bytes(), seeds[:1], old=True))
    # Standalone trial bakes need no habitat pack. Never borrow another
    # release's land use or project today's farm onto a historical survey.
    if (folder / "haven.pack").exists():
        content.check(specs["haven"], folder, current=False)
        raw = (folder / "haven.pack").read_bytes()
        if raw[:8] != b"MILLn001" or len(raw) != 40 + 32 * 8853:
            raise ValueError("Incorrect MILLn001 habitat bank")
        for seed, plan in zip(seeds, plans):
            offset = 8 + (seed % 32) * 8853
            page = raw[offset:offset + 8853]
            masks = base64.b64encode(page[40:2778] + page[2780::3]).decode()
            plan["site"] = [*struct.unpack_from("<10f", page), masks]
    return plans


HTML = """<!doctype html><html lang="en"><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1">
<title>Haven · Survey of the surrounding labyrinth</title>
<style>
*{box-sizing:border-box}body{margin:auto;padding:12px;max-width:1160px;font:14px/1.5 var(--font-sans,system-ui);
background:#0d1c25;color:#f5edd6}header,nav,footer,#layers{display:flex;flex-wrap:wrap;align-items:center;gap:6px}
header,footer{justify-content:space-between}strong{font:600 22px Georgia,serif}
button{border:1px solid #577276;padding:5px 10px;background:transparent;color:inherit;border-radius:5px;cursor:pointer;font:inherit}
button[aria-pressed=true]{background:#ffda90;border-color:#ffda90;color:#152939}
main{max-width:720px;margin:10px auto;display:grid;gap:10px}main.compare{max-width:none;grid-template-columns:repeat(auto-fit,minmax(min(310px,100%),1fr))}
figure{margin:0}canvas{width:100%;display:block;background:#08151e;border-radius:6px}
figcaption{margin-top:4px;text-align:center}#layers{gap:11px;margin:8px 0}
i{display:inline-block;width:15px;height:10px;border-radius:2px;margin-right:5px}
footer,small{color:#b6c9c7}small{display:block;font-size:13px}
</style>
<header><strong>Haven &amp; the labyrinth</strong><nav aria-label="Choose surveys"></nav></header>
<div id="layers"></div>
<main aria-live="polite"></main>
<footer><span>◆ Dusk gates &nbsp; ● Town &nbsp; ▲ Exits &nbsp; ↑ North</span><span>100 m rings · Haven measures 752 × 704 m</span></footer>
<small id="note"></small>
<script>
const plans=__PLANS__, main=document.querySelector("main"), keys=document.querySelector("#layers");
const shades=["#ffcf77","#87dbad","#58badd","#929cea","#db84c6"];
const amber="#ffba5a", ice="#7fe9da", ivory="#ffefd0", ink="#08151e";
const title=p=>(p.old?"Centered · ":"Seed ")+p.seed;
const footprint=w=>w.slice(0,4).join();
const overlap=new Set(plans[1].walls.map(footprint));
const shared=new Set(plans[0].walls.map(footprint).filter(w=>overlap.has(w)));
const bounds=[Math.min(...plans.map(p=>p.bounds[0])),Math.min(...plans.map(p=>p.bounds[1])),
              Math.max(...plans.map(p=>p.bounds[2])),Math.max(...plans.map(p=>p.bounds[3]))];
const size=Math.max(bounds[2]-bounds[0],bounds[3]-bounds[1])+134;
function map(plan,diff=false){
  const fig=document.createElement("figure"), canvas=document.createElement("canvas");
  const g=canvas.getContext("2d"), caption=document.createElement("figcaption");
  const [w,s,e,n]=diff?bounds:plan.bounds, cx=(w+e)/2, cz=(s+n)/2;
  canvas.width=canvas.height=size;
  canvas.setAttribute("aria-label",diff?"Changed wall footprints":title(plan)+" surrounding Haven");
  main.append(fig);fig.append(canvas,caption);
  g.translate(size/2-cx,size/2+cz);
  const box=(x,y,width,height,c)=>{g.fillStyle=c;g.fillRect(x,y,width,height)};
  function dot(x,y,r,c){
    g.fillStyle=c;g.beginPath();g.arc(x,y,r,0,Math.PI*2);g.fill();
  }
  function label(x,y,text,h,c=ivory){
    g.font="bold "+h+"px system-ui";g.textAlign="center";g.lineJoin="round";
    g.lineWidth=8;g.strokeStyle="#122a30";g.strokeText(text,x,y);g.fillStyle=c;g.fillText(text,x,y);
  }
  box(-376,-8,752,704,"#193e3f");
  box(-152,-72,304,64,"#334650");
  for(const [i,p] of (diff?plans.slice(0,2):[plan]).entries()){
    for(const wall of p.walls){
      const [a,b,c,d,h]=wall;
      const color=diff?(shared.has(footprint(wall))?"#41575f":i?ice:amber):
                  p.old?"#acbebb":shades[Math.floor((h-54)/17)];
      box(a,-d,c-a,d-b,color);
    }
    for(const [x,z,width] of p.exits){
      const [west,south,east,north]=p.bounds;
      const tone=diff&&!i?amber:ice;
      g.save();g.translate(x,-z);g.rotate(x===west?-Math.PI/2:x===east?Math.PI/2:z===south?Math.PI:0);
      box(-width,-5,2*width,10,tone);
      g.fillStyle=tone;g.beginPath();g.moveTo(-19,-13);g.lineTo(19,-13);g.lineTo(0,-46);g.fill();g.restore();
    }
  }
  if(plan.site&&!diff){
    const [px,pz,y,r,fx,fz,gx,gz,x,z,encoded]=plan.site, mask=atob(encoded);
    function patch(x,z,start,side,step,tint){
      for(let k=0;k<side*side;k++){
        g.globalAlpha=mask.charCodeAt(start+k)/255;
        box(x+(k%side-side/2)*step,-z+(side/2-1-Math.floor(k/side))*step,step,step,tint);
      }
      g.globalAlpha=1;
    }
    patch(fx,fz,0,37,8,"#39815c");patch(gx,gz,1369,37,8,"#979a52");patch(px,pz,2738,45,2,"#468f9c");
    dot(px,-pz,r,"#82dce2");box(x-34,-z-20,68,40,"#efac60");
    label(fx,-fz+10,"Forest",33);label(gx,-gz+10,"Plain",33);
    label(px,-pz+70,"Pond",32);label(x,-z-38,"Farm",32);
  }
  g.strokeStyle="#afd9bf45";g.lineWidth=2;
  for(const r of [100,200,300]){g.beginPath();g.arc(-4,357,r,0,2*Math.PI);g.stroke()}
  label(0,197,"Haven",64);
  dot(-4,357,25,ink);dot(-4,357,15,ivory);dot(-4,357,6,ink);
  for(const [x,z] of [[0,8.9],[376,-344],[0,-696],[-376,-344]]){
    g.save();g.translate(x,-z);g.rotate(Math.PI/4);
    box(-24,-24,48,48,ink);box(-16,-16,32,32,diff?ivory:amber);g.restore();
  }
  const offset=plan.old?"centered":Math.abs(cx)+" m "+(cx>0?"west":"east")+" · "+Math.abs(cz+344)+" m "+(cz>-344?"south":"north");
  caption.textContent=diff?shared.size+" shared footprints · aligned by town":
      title(plan)+" · Haven "+offset+" · "+plan.walls.length+" walls";
}
const buttons=[];
function show(choice){
  main.replaceChildren();keys.replaceChildren();main.className=choice==="all"?"compare":"";
  buttons.forEach(([b,id])=>b.setAttribute("aria-pressed",id===choice));
  const one=plans[choice], diff=choice==="changes", note=document.querySelector("#note");
  const key=(c,name)=>{const span=document.createElement("span"), chip=document.createElement("i");
    chip.style.background=c;span.append(chip,name);keys.append(span)};
  if(diff){
    key(amber,"Seed "+plans[0].seed);key(ice,"Seed "+plans[1].seed);key("#41575f","Shared");
    map(plans[0],true);note.textContent="Only wall footprints are compared. Heights and habitat masks are omitted.";
    return;
  }
  if(!one?.old)shades.forEach((c,i)=>key(c,""+(54+17*i)+"–"+(70+17*i)+" m"));
  if(one?.old||(!one&&plans.some(p=>p.old)))key("#acbebb","Earlier layout");
  for(const p of one?[one]:plans)map(p);
  note.textContent=one?.old?"The earlier centered survey predates distance layers and habitat masks.":
    "Each color covers a fifth of the maze cells ranked by passage distance from the nearest dusk gate. Walls grow taller with distance. This study adds no route markers in play.";
}
for(const [name,id] of [...plans.map((p,i)=>[title(p),i]),["Compare","all"],["Changes","changes"]]){
  const button=document.createElement("button");button.textContent=name;button.onclick=()=>show(id);
  document.querySelector("nav").append(button);buttons.push([button,id]);
}
show(0);
</script></html>"""


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("seeds", type=int, nargs="*", default=[7, 8])
    parser.add_argument("--bank", type=Path, default=content.BUNDLED)
    parser.add_argument("--centered", type=Path, nargs="?", const=CENTERED,
                        help="compare first seed with MILLv001 (default .local/valley/centered.pack)")
    args = parser.parse_args()
    if len(args.seeds) < 2 or any(not 0 <= s < 2**64 for s in args.seeds):
        parser.error("Provide at least two unsigned 64-bit seeds")
    try:
        data = survey(args.bank, args.seeds, args.centered)
    except (OSError, ValueError, struct.error) as exc:
        parser.error(f"{exc}. Run python3 tools/content.py check valley")
    path = ROOT / ".local/valley/gallery.html"
    content.write(path, HTML.replace("__PLANS__", json.dumps(data, separators=(",", ":"))).encode())
    print(path)

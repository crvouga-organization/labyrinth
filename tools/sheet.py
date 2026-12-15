"""Print a local comparison sheet with links to full-size, unmodified gameplay frames."""
from pathlib import Path
import html
import json
import os
import platform
import re
import subprocess as sp
from record import keep_previous

ROOT=Path(__file__).resolve().parents[1]
os.chdir(ROOT)
out=ROOT/".local"/"review"
out.mkdir(parents=True, exist_ok=True)
env=dict(os.environ, LAB_CLIENT_PREBUILT="1")
if not os.getenv("LAB_CLIENT_PREBUILT"):
    for package in ["tools","client"]:
        sp.run(["cargo","build","--locked","-p",package],check=True)
exe=ROOT/"target/debug"/("tools.exe" if os.name=="nt" else "tools")
commit=sp.check_output(["git","rev-parse","HEAD"],text=True).strip()
if sp.check_output(["git","status","--porcelain"]):
    commit += " (local edits)"
for suffix in [".html",".json"]:
    keep_previous(out/f"sheet{suffix}")
rows=[]
reports=[]
for seed in (7,118,241):
    for pose in ("entry","market","mill","edge","road","ridge","trail","threshold","inside","bend","yard","return"):
        pair=[]
        reference=None
        for light in ("day","night"):
            command=[str(exe),"still",str(seed),pose,light]
            shot=ROOT/".local"/"photos"/f"{seed}-{pose}-{light}.png"
            keep_previous(shot)
            run=sp.run(command,env=env,stdout=sp.PIPE,stderr=sp.STDOUT,text=True)
            if run.returncode:
                raise RuntimeError(f"{command} failed\n{run.stdout}")
            if not shot.exists():
                raise RuntimeError(f"No screenshot. Repeat cargo xtask still {seed} {pose} {light}")
            data=json.loads(next(l for l in run.stdout.splitlines() if l.startswith("{")))
            if reference is not None and data!=reference:
                raise RuntimeError(f"Unmatched viewpoints {reference}, {data}")
            reference=data
            timing=next(l.split("tick=")[0] for l in run.stdout.splitlines() if l.startswith("frames="))
            hardware=re.search(r'AdapterInfo .*?name: "([^"]+)"',run.stdout)
            gpu=hardware.group(1) if hardware else "See log"
            href="../photos/"+shot.name
            pair.append(f'<a href="{href}"><img src="{href}" alt="{pose}, {light}">{light} / {html.escape(timing)}</a>')
            reports.append(dict(data,light=light,gpu=gpu,timing=timing,build=commit))
            print(seed,pose,light,timing,flush=True)
        title=f"Seed {seed} / {pose} / tick {reference['tick']}"
        rows.append(f'<h2>{title}</h2><div>{"".join(pair)}</div>')
        summary=f'{commit[:10]}{commit[40:]} / {platform.system()} / {html.escape(gpu)} / Native 1280 × 720 / synthetic inputs'
        (out/"sheet.html").write_text(f"""<!doctype html><meta charset=utf-8><title>Saffron Mill studies</title>
        <style>body{{max-width:1440px;margin:auto;padding:3vw;background:#15242b;color:#f8e6c4;font:16px system-ui}}h1,h2{{font:32px Georgia}}h2{{margin-top:50px;font-size:23px}}div{{display:grid;grid-template-columns:1fr 1fr;gap:14px}}img{{width:100%;display:block;margin-bottom:10px}}a{{font:12px monospace;color:#dfbd8c;text-decoration:none}}</style>
        <h1>The Saffron Mill</h1><p>{summary}</p><p>Select a view for the original frame. Timings include PNG capture.</p>{"".join(rows)}""")
        (out/"sheet.json").write_text(json.dumps(reports, indent=2))

"""Translate the game's new shaders to GLSL ES 3 for the offline viewer."""
import json, os, re, subprocess, sys
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
FROM = Path(os.environ.get('LOOK_FROM') or ROOT)   # another checkout's shaders
SOURCE = FROM / 'Assets/Labyrinth/Rendering/Resources'
OUT = Path(os.environ.get('LOOK_OUT') or ROOT / '.local/studio/look')
TOOLS = ROOT / '.local/studio/tools/usr/bin'
PATCH = json.loads(os.environ.get('LOOK_PATCH') or '[]')   # pairs of exact text, to try a cheaper line
applied = set()


def read(path):
    text = path.read_text()
    for i, (old, new) in enumerate(PATCH):
        if old in text:
            applied.add(i)
            text = text.replace(old, new)
    return text


PROXY = read(FROM / 'tools/studio/look/studio.hlsl')


def expand(code, seen):
    def take(match):
        name = match.group(1)
        path = SOURCE / name
        if name.startswith('Packages/') or name in seen:
            return ''
        seen.add(name)
        return expand(read(path), seen)
    return re.sub(r'^[ \t]*#include "([^"]+)".*$', take, code, flags=re.M)


def frame_first(code):
    # The proxy reads the frame block, so the block goes ahead of it.
    block = re.search(r'^FRAME_START$.*?^FRAME_END$', code, re.S | re.M)
    if not block:
        return PROXY + code
    head, tail = PROXY.split('struct Light', 1)
    return head + block.group(0) + '\nstruct Light' + tail + code.replace(block.group(0), '')


def translate(job):
    code, stage, entry, name, defines = job
    code = ''.join(f'#define {d} 1\n' for d in defines) + frame_first(expand(code, set()))
    code = re.sub(r'^[ \t]*#pragma .*$', '', code, flags=re.M)
    source, binary, shader = (OUT / f'{name}.{stage}{x}' for x in ('.hlsl', '.spv', ''))
    source.write_text(code)
    for command in (
            [TOOLS / 'glslangValidator', '-D', '-S', stage, '-e', entry, '--auto-map-locations', '--auto-map-bindings', '-V', source, '-o', binary],
            [TOOLS / 'spirv-cross', binary, '--es', '--version', '300', '--output', shader]):
        run = subprocess.run(command, capture_output=True, text=True)
        if run.returncode:
            found = [re.sub(r'^.*?\.hlsl[:(]', '', l) for l in (run.stdout + run.stderr).splitlines() if 'rror' in l]
            line = re.match(r'(\d+)', found[0]) if found else None
            text = code.splitlines()[int(line.group(1)) - 1].strip() if line else ''
            return f'{name}.{stage}: {found[0] if found else run.stderr[:300]}\n    {text}'
    text = shader.read_text()
    text = text.replace('_entryPointOutput_', '').replace('out_var_', '')
    if stage == 'frag':
        # Match the vertex stage's names, whatever the parameter was called.
        text = re.sub(r'\bin (highp |mediump )?(\w+) (?:i|input)_(\w+);', lambda m: f'in {m.group(1) or ""}{m.group(2)} {m.group(3)};', text)
        text = re.sub(r'\b(flat )?(?:i|input)_(clip|world|normal|facts|more|still|flow|uv|ray|local|card|albedo|coating|tint|leaf|depth|extra|rise|side|above)\b', r'\1\2', text)
    shader.write_text(text)
    source.unlink(); binary.unlink()
    return None


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    jobs, programs = [], {}
    for path in sorted(SOURCE.glob('Labyrinth*.shader')):
        text = read(path)
        if 'LabyrinthFrame.hlsl' not in text:
            continue
        shared = ''.join(re.findall(r'HLSLINCLUDE(.*?)ENDHLSL', text, re.S))
        for body in re.findall(r'Pass\s*\{(.*?ENDHLSL)', text, re.S):
            title = re.search(r'Name "(\w+)"', body).group(1)
            part = body.split('HLSLPROGRAM')[1].split('ENDHLSL')[0]
            variants = [()]
            local = re.search(r'#pragma multi_compile_local _ (.*)', part)
            if local:
                variants += [(v,) for v in local.group(1).split()]
            for variant in variants:
                name = path.stem.replace('Labyrinth', '') + '.' + title + ''.join(variant)
                programs[name] = True
                for stage, pragma in (('vert', 'vertex'), ('frag', 'fragment')):
                    entry = re.search(rf'#pragma {pragma} (\w+)', part).group(1)
                    jobs.append((shared + part, stage, entry, name, variant + ('_ADDITIONAL_LIGHTS', '_STUDIO_' + title.upper())))
    with ThreadPoolExecutor(8) as pool:
        errors = [e for e in pool.map(translate, jobs) if e]
    (OUT / 'programs.json').write_text(json.dumps(sorted(programs)))
    errors += [f'patch {i} matches nothing' for i in range(len(PATCH)) if i not in applied]
    if errors:
        print('\n'.join(errors[:12]))
        sys.exit(1)


if __name__ == '__main__':
    main()

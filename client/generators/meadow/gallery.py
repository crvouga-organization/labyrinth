"""Compare existing meadow banks in one self-contained local gallery."""
import argparse
import base64
from hashlib import sha256
import json
from pathlib import Path
import struct


def bank(path):
    data = path.read_bytes()
    if data[:8] not in (b"MILLm001", b"MILLm002") or not 48 <= len(data) <= 30_000_000:
        raise ValueError(f"Invalid meadow pack {path}. Run python3 tools/content.py check meadow")
    width, rows, pages, size, library = struct.unpack_from("<BBBBI", data, 8)
    start = 16 + library
    n = width * rows * pages
    indexed = data.startswith(b"MILLm002")
    blocks = 2 * n + (12 * pages if indexed else 0)
    if not n or size != 16 or start + blocks + 32 > len(data):
        raise ValueError(f"Invalid meadow directory in {path}")
    directory = struct.unpack_from(f"<{n}H", data, start)
    worlds = {}
    for slot in range(pages):
        if indexed:
            seed, colors = struct.unpack_from("<QI", data, start + 2 * n + 12 * slot)
            if not 1 <= colors <= 65536:
                raise ValueError(f"Invalid palette for world {seed} in {path}")
        else:
            seed, colors = slot, 0
        # IDs are u64. Pass decimal strings through JSON without rounding.
        if str(seed) in worlds:
            raise ValueError(f"Repeated world {seed} in {path}")
        worlds[str(seed)] = dict(slot=slot, palette=blocks if indexed else None)
        blocks += 4 * colors
    stride = 2 if indexed else 4
    block = stride * (size + 1) ** 2 + 2 * size ** 2
    if start + blocks + max(directory) * block + 32 != len(data):
        raise ValueError(f"Wrong meadow extent in {path}")
    return dict(label=path.parent.name, key=sha256(data).hexdigest()[:12],
                w=width, h=rows, worlds=worlds, blocks=blocks, stride=stride, s=size,
                bytes=base64.b64encode(data[start:-32]).decode("ascii"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("packs", nargs="*", type=Path,
                        default=[Path("content/current/meadow.pack")])
    parser.add_argument("--out", type=Path, default=Path(".local/review/meadow.html"))
    args = parser.parse_args()
    candidates = [bank(p) for p in args.packs]
    payload = json.dumps(candidates, separators=(",", ":")).replace("<", r"\u003c")
    args.out.parent.mkdir(exist_ok=True, parents=True)
    args.out.write_text(Path(__file__).with_name("gallery.html").read_text().replace(
        "/*BANKS*/[]", payload))
    print(args.out.resolve())


if __name__ == "__main__":
    main()

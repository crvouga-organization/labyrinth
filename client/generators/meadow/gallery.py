"""Compare existing meadow banks in one self-contained local gallery."""
import argparse
import base64
from hashlib import sha256
import json
from pathlib import Path
import struct


def bank(path):
    data = path.read_bytes()
    if not data.startswith(b"MILLm001") or len(data) > 30_000_000:
        raise ValueError(f"Invalid meadow pack {path}. Run python3 tools/content.py check meadow")
    width, rows, pages, size, library = struct.unpack_from("<BBBBI", data, 8)
    start = 16 + library
    n = width * rows * pages
    directory = struct.unpack_from(f"<{n}H", data, start)
    block = 4 * (size + 1) ** 2 + 2 * size ** 2
    if start + 2 * n + max(directory) * block + 32 != len(data):
        raise ValueError(f"Wrong meadow extent in {path}")
    return dict(label=path.parent.name, key=sha256(data).hexdigest()[:12],
                w=width, h=rows, pages=pages, s=size,
                bytes=base64.b64encode(data[start:-32]).decode("ascii"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("packs", nargs="*", type=Path,
                        default=[Path("content/current/meadow.pack")])
    parser.add_argument("--out", type=Path, default=Path(".local/review/meadow.html"))
    args = parser.parse_args()
    candidates = [bank(p) for p in args.packs]
    if len({x["pages"] for x in candidates}) != 1:
        raise ValueError("Compare banks with the same number of pages")
    payload = json.dumps(candidates, separators=(",", ":")).replace("<", r"\u003c")
    args.out.parent.mkdir(exist_ok=True, parents=True)
    args.out.write_text(Path(__file__).with_name("gallery.html").read_text().replace(
        "/*BANKS*/[]", payload))
    print(args.out.resolve())


if __name__ == "__main__":
    main()

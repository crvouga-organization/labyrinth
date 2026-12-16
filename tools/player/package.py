"""Content identity shared by the builder and the local player launcher."""

import hashlib
import os
from pathlib import Path
import stat


def file_digest(path: Path) -> str:
    result = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            result.update(block)
    return result.hexdigest()


def package_digest(directory: Path, *, expected_files=None) -> str:
    """Bind names, kinds, executable bits, link targets and all file bytes.

    Each record has three NUL-terminated fields in UTF-8 path order. Framework
    links must resolve within the package. Check any required regular files
    (absolute paths mapped to SHA-256) while reading their bytes for the tree.
    """
    if directory.is_symlink() or not directory.is_dir():
        raise ValueError("Expected a packaged build directory")
    root = directory.resolve(strict=True)
    digest = hashlib.sha256(b"Labyrinth package 1\0")
    pending = dict(expected_files or {})
    files = 0
    entries = []
    # scandir propagates permission and I/O errors, unlike a recursive glob.
    def visit(folder):
        with os.scandir(folder) as children:
            for entry in children:
                path = Path(entry.path)
                entries.append((path.relative_to(root).as_posix().encode("utf-8"), path))
                if entry.is_dir(follow_symlinks=False):
                    visit(path)

    visit(root)
    for name, path in sorted(entries):
        mode = path.lstat().st_mode
        if stat.S_ISREG(mode):
            kind = b"x" if mode & 0o111 else b"f"
            actual = file_digest(path)
            if path in pending and actual != pending.pop(path):
                raise ValueError(f"Packaged file digest mismatch for {path.name}")
            value = actual.encode("ascii")
            files += 1
        elif stat.S_ISDIR(mode):
            kind, value = b"d", b""
        elif stat.S_ISLNK(mode):
            target = path.readlink()
            if target.is_absolute() or not path.resolve(strict=True).is_relative_to(root):
                raise ValueError("Build link leaves the package")
            kind, value = b"l", os.readlink(path).encode("utf-8")
        else:
            raise ValueError("Unexpected object in package")
        digest.update(b"\0".join((name, kind, value, b"")))
    if not files:
        raise ValueError("Empty package")
    if pending:
        raise ValueError(f"Missing regular file {next(iter(pending)).name} in package")
    return digest.hexdigest()

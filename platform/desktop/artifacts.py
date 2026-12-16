"""Regular files and deterministic ZIP entries for Bootstrap/Channel.cs format 2."""

from hashlib import sha256
from io import BufferedWriter, FileIO
import json
import os
from pathlib import Path
import re
import stat
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo


CHUNK = 1 << 20
MAX_PROOF, MAX_ARCHIVE, MAX_EXPANDED, MAX_FILES = 2 << 20, 768 << 20, 2 << 30, 4096


def require(condition, message):
    if not condition:
        raise ValueError(message)


def regular(path, limit):
    info = path.lstat()
    require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1 and
            0 < info.st_size <= limit and not info.st_mode & 0o7000,
            "Expected a bounded, nonempty regular file without links")
    return info


def files(root):
    """Check before copying, hashing or opening any component of the tree."""
    require(root.resolve(strict=True) == root and root.is_dir(), "Expected a canonical directory")
    result, names = {}, set()
    remaining = MAX_EXPANDED

    def visit(directory):
        nonlocal remaining
        with os.scandir(directory) as children:
            for child in children:
                path = Path(child.path)
                name = path.relative_to(root).as_posix()
                require(len(name) <= 512 and len(child.name) <= 255 and
                        re.fullmatch(r"[A-Za-z0-9_+-][A-Za-z0-9_+. -]*", child.name) and
                        child.name[-1] not in ". " and name.lower() not in names,
                        "Unsafe or colliding desktop path")
                names.add(name.lower())
                require(len(names) <= 2 * MAX_FILES, "Too many bundle entries")
                if child.is_dir(follow_symlinks=False):
                    visit(path)
                else:
                    require(len(result) < MAX_FILES, "Too many files in bundle")
                    info = regular(path, remaining)
                    remaining -= info.st_size
                    result[name] = info

    visit(root)
    require(result, "Empty bundle")
    return dict(sorted(result.items()))


def transfer(path, info, output):
    # A replaced FIFO must never stall a build. Copy only the advertised bytes.
    flags = os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK
    digest = sha256()
    with os.fdopen(os.open(path, flags), "rb") as source:
        require(os.path.samestat(info, os.fstat(source.fileno())), "File changed before transfer")
        left = info.st_size
        while left:
            data = source.read(min(left, CHUNK))
            require(data, "Truncated artifact")
            digest.update(data)
            output.write(data)
            left -= len(data)
        require(not source.read(1), "Artifact grew during transfer")
    return digest.hexdigest()


def copy(source, target, inventory):
    hashes = {}
    for name, info in inventory.items():
        destination = target / name
        destination.parent.mkdir(parents=True, exist_ok=True)
        with destination.open("xb") as stream:
            hashes[name] = transfer(source / name, info, stream)
        destination.chmod(0o755 if info.st_mode & 0o111 else 0o644)
    return hashes


class ArchiveWriter(BufferedWriter):
    def write(self, block):
        require(self.tell() + len(block) <= MAX_ARCHIVE, "Archive exceeds the channel limit")
        return super().write(block)


def archive(root, path, identity, platform, minimum):
    require(type(identity.get("id")) is int and 0 <= identity["id"] < 2**63 and
            type(identity.get("generator")) is int and 0 < identity["generator"] < 2**31,
            "Build or generator outside the shared player range")
    entries = {}
    with ArchiveWriter(FileIO(path, "x")) as raw, ZipFile(raw, "w") as package:
        for name, info in files(root).items():
            executable = bool(info.st_mode & 0o111)
            item = ZipInfo(name)  # Fixed epoch, no host timestamps or directories.
            item.create_system = 3
            item.external_attr = (stat.S_IFREG | (0o755 if executable else 0o644)) << 16
            item.compress_type = ZIP_DEFLATED
            item.file_size = info.st_size
            with package.open(item, "w") as output:
                digest = transfer(root / name, info, output)
            entries[name] = {"file": {"bytes": info.st_size, "sha256": digest},
                             "executable": executable}
    size = regular(path, MAX_ARCHIVE).st_size
    chunks, digest = [], sha256()
    with path.open("rb") as stream:
        while block := stream.read(CHUNK):
            digest.update(block)
            chunks.append(sha256(block).hexdigest())
    product = {"minimumOs": minimum, "archive": {"bytes": size, "sha256": digest.hexdigest()},
               "chunks": chunks, "files": entries}
    manifest = {"format": 2, **identity, "platforms": {platform: product}}
    message = json.dumps(manifest, separators=(",", ":"), sort_keys=True)
    require(len(json.dumps({"manifest": message, "bundle": {}})) < MAX_PROOF,
            "Manifest alone exceeds the channel proof limit")
    return message.encode("ascii")

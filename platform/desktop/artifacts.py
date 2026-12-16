"""Regular files and deterministic ZIP entries for Bootstrap/Channel.cs format 2."""

from dataclasses import dataclass
from hashlib import sha256
from io import BufferedWriter, BytesIO, FileIO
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


def files(root, directories=None):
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
                    if directories is not None:
                        directories.append(name)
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
    def unchanged(stream):
        current = os.fstat(stream.fileno())
        require(os.path.samestat(info, current) and current.st_mode == info.st_mode and
                current.st_nlink == 1 and current.st_size == info.st_size and
                current.st_ctime_ns == info.st_ctime_ns and current.st_mtime_ns == info.st_mtime_ns,
                "File changed during transfer")

    flags = os.O_RDONLY | os.O_NOFOLLOW | os.O_NONBLOCK
    digest = sha256()
    with os.fdopen(os.open(path, flags), "rb") as source:
        unchanged(source)
        left = info.st_size
        while left:
            data = source.read(min(left, CHUNK))
            require(data, "Truncated artifact")
            digest.update(data)
            output.write(data)
            left -= len(data)
        require(not source.read(1), "Artifact grew during transfer")
        unchanged(source)
    return digest.hexdigest()


def read(path, limit):
    require(path.resolve(strict=True) == path, "Expected a canonical artifact path")
    data = BytesIO()
    transfer(path, regular(path, limit), data)
    return data.getvalue()


def document(data):
    def unique(pairs):
        result = dict(pairs)
        require(len(result) == len(pairs), "Duplicate JSON field")
        return result

    def invalid(_):
        raise ValueError("Non-finite JSON number")

    value = json.loads(data.decode("utf-8"), object_pairs_hook=unique, parse_constant=invalid)
    require(isinstance(value, dict), "Expected a JSON object")
    return value


def entry(info, digest):
    return {"file": {"bytes": info.st_size, "sha256": digest}, "executable": bool(info.st_mode & 0o111)}


def copy(source, target, inventory, *, directories=()):
    # Build receipts also cover empty directories. ZIP entries are files only.
    for name in directories:
        (target / name).mkdir()
    entries = {}
    for name, info in inventory.items():
        destination = target / name
        destination.parent.mkdir(parents=True, exist_ok=True)
        with destination.open("xb") as stream:
            entries[name] = entry(info, transfer(source / name, info, stream))
        destination.chmod(0o755 if info.st_mode & 0o111 else 0o644)
    return entries


class ArchiveWriter(BufferedWriter):
    def write(self, block):
        require(self.tell() + len(block) <= MAX_ARCHIVE, "Archive exceeds the channel limit")
        return super().write(block)


@dataclass(frozen=True)
class CheckedFiles:
    # The copy fixes bytes and modes. Preflight fixes the local file identities.
    entries: dict
    stats: dict


def archive(root, path, identity, platform, minimum, *, expected=None):
    require(type(identity.get("id")) is int and 0 <= identity["id"] < 2**63 and
            type(identity.get("generator")) is int and 0 < identity["generator"] < 2**31,
            "Build or generator outside the shared player range")
    inventory = files(root)
    if expected is not None:
        require(inventory.keys() == expected.entries.keys() == expected.stats.keys(),
                "Desktop inventory changed before archiving")
        inventory = expected.stats
    entries = {}
    with ArchiveWriter(FileIO(path, "x")) as raw, ZipFile(raw, "w") as package:
        for name, info in inventory.items():
            executable = bool(info.st_mode & 0o111)
            item = ZipInfo(name)  # Fixed epoch, no host timestamps or directories.
            item.create_system = 3
            item.external_attr = (stat.S_IFREG | (0o755 if executable else 0o644)) << 16
            item.compress_type = ZIP_DEFLATED
            item.file_size = info.st_size
            with package.open(item, "w") as output:
                digest = transfer(root / name, info, output)
            entries[name] = entry(info, digest)
            if expected is not None:
                require(entries[name] == expected.entries[name], "Desktop file changed before archiving")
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
    empty = {"manifest": message, "bundle": {}, "archiveBundle": {}}
    require(len(json.dumps(empty, separators=(",", ":"))) < MAX_PROOF,
            "Manifest alone exceeds the channel proof limit")
    return message.encode("ascii")

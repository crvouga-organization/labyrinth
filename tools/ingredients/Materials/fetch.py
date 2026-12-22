"""Download the pinned material sources. Usage: fetch.py TABLE NEW_OR_EXISTING_DIRECTORY [--pin]

Every file is checked against the SHA-256 in the table. --pin records the hash
of a source that has none yet. The archives stay outside Git."""
import concurrent.futures
import hashlib
import json
from pathlib import Path
import sys
import urllib.request

LIMIT = 128 << 20


def main():
    table, folder, pin = Path(sys.argv[1]), Path(sys.argv[2]), '--pin' in sys.argv[3:]
    folder.mkdir(parents=True, exist_ok=True)
    rows = json.loads(table.read_text())

    def fetch(row, item):
        assert item['url'].startswith(('https://ambientcg.com/', 'https://dl.polyhaven.org/', 'https://acg-'))
        suffix = '.zip' if item['map'] == 'zip' else '.jpg'
        target = folder / (row['asset'] + ('' if item['map'] == 'zip' else '_' + item['map']) + suffix)
        if not target.exists():
            request = urllib.request.Request(item['url'], headers={'User-Agent': 'material-import/1.0'})
            with urllib.request.urlopen(request, timeout=120) as reply:
                data = reply.read(LIMIT + 1)
            if len(data) > LIMIT:
                raise ValueError('Oversized source ' + target.name)
            target.write_bytes(data)
        digest = hashlib.sha256(target.read_bytes()).hexdigest()
        if item.setdefault('sha256', digest if pin else None) != digest:
            raise ValueError('Unexpected source ' + target.name)
        return target.name

    with concurrent.futures.ThreadPoolExecutor(8) as pool:
        jobs = [pool.submit(fetch, row, item) for row in rows for item in row['files']]
        failed = [str(job.exception()) for job in concurrent.futures.as_completed(jobs) if job.exception()]
    if pin:
        table.write_text(json.dumps(rows, indent=1, ensure_ascii=False) + '\n')
    print(json.dumps(dict(files=len(jobs), failed=failed)))
    return bool(failed)


if __name__ == '__main__':
    sys.exit(main())

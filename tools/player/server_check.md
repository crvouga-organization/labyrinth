# Dedicated server check

After a validation build on Linux x86-64, use the same checkout and a Node.js
runtime with built-in WebSocket support, such as Node.js 26.

```sh
python3 -IB tools/player/server_check.py
```

Local validation also accepts the exact [native Editor pin](build.py) in
`nativeEditor` in place of `image` for Linux server build ID zero. This
receipt stays in the checkout. GitHub Actions and artifact handoffs require
an image receipt.

The checker verifies the server receipt, package and checkout before it
runs a private copy. It opens a fresh room on an ephemeral IPv4 loopback
port. Explicit seed 7 requests a survey, so the authority must publish a
chart and checkpoint before writing its endpoint. Startup has 180 seconds.

The [diagnostic guest](../../platform/cloudflare/room-probe.mjs) at the
same commit verifies the chart offer and transfer, confirms the first seat
and sends a neutral input. It has 35 seconds to acknowledge the first command
on a live tick. The checker then requests a graceful stop through the server's
stop file. Failure to exit cleanly within 30 seconds fails the check.

The final chart must match the guest's SHA-256. The checkpoint checksum must
pass and the generation must advance through admission and departure. The
checker verifies the package again and prints a JSON summary. The private
copy, room, logs and working files are discarded. The summary excludes tickets.

Run the command and file fixtures without launching Unity or opening a socket.

```sh
python3 -B -m unittest discover -s tools/player -t tools -p test_server_check.py
node --test platform/cloudflare/room-probe.offline.test.mjs
```

These fixtures cannot establish native server startup. A successful package
check covers one local guest. Hosted rooms, recovery after restart and the
full voyage have separate tests.

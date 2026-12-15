# Secure room joins

Run `python3 tools/play.py online` from a graphical session. It uses
`LABYRINTH_JOIN` or a one-line WSS invitation in the ignored
`.local/hosted-room` file. The invitation stays off the command line.
Treat it as private. A room name limits discovery but anyone with the link
can try to join. The participant's saved ticket is separate. For the operator
workflow see [deployment access](../docs/deployment.md).

Build the native client with the optional remote transport. From the checkout
root, substitute an authorized room URL for the example below.

```sh
cargo run --locked -p client --features remote -- wss://HOST/rooms/brook/join
```

Use a DNS name and a room name of 1–32 lowercase letters, digits, underscores
or hyphens. An explicit TLS port is optional. No redirects, URL credentials,
query strings or raw remote ticket arguments are accepted. Ordinary local
play continues to use a loopback address and the launcher's own ticket file.
The dedicated server and default development client build without TLS.

The first join saves a private binary ticket under `.local/remote/` in this
worktree. The filename hashes the host, effective port, room and profile.
Run the same command from this checkout to rejoin. Do not copy, publish or
attach tickets to reviews. A corrupted or rejected ticket stops the join.
After a room reset, archive the matching ticket privately before deliberately
claiming a new seat. Retry after an interrupted first join. The process lock
expires on exit. A complete `.pending` ticket is recovered automatically.
An incomplete write stays private as `.partial` while the game retries.
If no usable bytes reached disk, the server may already have reserved a
seat that the client cannot recover without an imported ticket. Leave
the empty `.lease` file in place so two clients cannot claim the same seat.

## Headless probe

Use a disposable room with a free seat. The probe claims a separate player,
sends 30 idle inputs, closes the socket and reconnects to the same seat for
30 more inputs. It advances the world. It reports handshake and exchange
times, ticks and payload bytes. Exchange time includes the server's tick wait.

```sh
cargo run --locked -p net --features remote --example remote -- wss://HOST/rooms/brook/join
```

## Local verification

Run the last test with OpenSSL available. It generates a temporary localhost
certificate, starts the Rust server, verifies rejection of an untrusted issuer
and a mismatched hostname, then uses a test-only trust store to exercise WSS
join, binary input, close and reconnect. No hosted account is needed.

```sh
cargo test --locked -p net --features remote -j2
cargo build --locked -p server -j2
LABYRINTH_SERVER="$PWD/target/debug/server" cargo test --locked -p net --features remote -j2 secure_join_and_reconnect -- --ignored
```

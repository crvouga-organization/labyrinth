//! Exercise the production transport with a separate, worktree-local probe seat.
use std::{env, time::Instant};
use wire::*;

fn main() -> Result<()> {
    let mut args = env::args().skip(1);
    let usage = "cargo run -p net --features remote --example remote -- wss://HOST/rooms/ROOM/join";
    let url = args.next().ok_or(usage)?;
    if args.next().is_some() {
        return Err(usage.into());
    }

    let mut first = None;
    for attempt in ["join", "reconnect"] {
        let start = Instant::now();
        let mut peer = net::remote::join_saved(&url, "probe")?;
        let join_ms = start.elapsed().as_millis();
        if first.get_or_insert((peer.id, peer.token)) != &(peer.id, peer.token) {
            return Err("reconnect did not reclaim the original seat".into());
        }
        let start_tick = peer.view.tick;
        let mut round_trips = Vec::new();
        for _ in 0..30 {
            let player = peer.view.players[peer.id];
            let input = Input {
                seq: player.ack + 1,
                yaw: player.body.yaw,
                pitch: player.pitch,
                slot: player.selected,
                ..Input::default()
            };
            let sent = Instant::now();
            peer.exchange(input)?;
            round_trips.push(sent.elapsed().as_micros());
            if peer.view.players[peer.id].ack != input.seq {
                return Err("server did not acknowledge the probe input".into());
            }
        }
        round_trips.sort_unstable();
        println!(
            "{attempt} slot={} join_ms={join_ms} ticks={start_tick}..{} exchanges={} p50_us={} p95_us={} payload_bytes={}",
            peer.id,
            peer.view.tick,
            round_trips.len(),
            round_trips[14],
            round_trips[28],
            peer.bytes
        );
        peer.close()?;
    }
    Ok(())
}

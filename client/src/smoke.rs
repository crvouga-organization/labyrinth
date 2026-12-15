//! Packaged launch check. Runs on CI hosts without a window or audio device.
use std::{fs, net::SocketAddr};
use wire::{Input, Result, VERSION};

pub(super) fn check(addr: &str) -> Result<()> {
    if !addr.parse::<SocketAddr>()?.ip().is_loopback() {
        return Err("smoke is restricted to the packaged loopback authority".into());
    }
    let mut peer = net::Client::join(addr, 0)?;
    let _ = crate::quay::for_seed(peer.map.seed)?;
    let _ = crate::daylight::image(peer.map.seed);
    let _ = crate::mill::build(peer.map.seed);
    let well = wire::terrain::town::well_side(peer.map.seed);
    let ground = wire::region::sample(peer.map.seed, well.x, well.z);
    let _ = crate::wild::pigment(peer.map.seed, well.x, well.z, ground);
    let _ = crate::locals::read(peer.map.seed)?;
    crate::flagship::check()?;
    let _ = wire::commerce::site(peer.map.seed);
    let _ = wire::husbandry::site(peer.map.seed);
    let _ = wire::lanes::streets(peer.map.seed);
    let _ = crate::paint::leafage();
    let _ = crate::paint::pigments();
    let _ = crate::paint::glazes();
    let _ = crate::skerries::load();
    let _ = crate::bower::load();
    let _ = wire::regrowth::all(peer.map.seed);
    let _ = crate::climbers::read(peer.map.seed)?;
    let _ = crate::hamlet::bank()?;
    let _ = crate::hamlet::build(peer.map.seed)?;
    let _ = crate::haven::build(&peer.map);
    let _ = crate::counterpoise::build(peer.map.seed);
    let _ = crate::rampart::kit()?;
    let mut stones = 0;
    crate::rampart::batches(&peer.map, |_, _, _| stones += 1);
    if stones == 0 {
        return Err("missing labyrinth masonry".into());
    }
    let here = peer.view.players[peer.id].body.pos;
    if !wire::region::height(peer.map.seed, here.x, here.z).is_finite() {
        return Err("missing ground survey".into());
    }
    for path in [
        "client/assets/gouache.wgsl",
        "client/assets/sky.wgsl",
        "client/assets/wind.wgsl",
        "client/assets/leaf.wgsl",
        "client/assets/pigments.wgsl",
    ] {
        if fs::read(path)?.is_empty() {
            return Err(format!("missing {path}").into());
        }
    }
    for _ in 0..4 {
        let seq = peer.view.players[peer.id].ack + 1;
        peer.exchange(Input {
            seq,
            ..Default::default()
        })?;
        if peer.view.players[peer.id].ack != seq {
            return Err("the packaged authority did not acknowledge input".into());
        }
    }
    peer.close()?;
    println!("protocol={VERSION}");
    Ok(())
}

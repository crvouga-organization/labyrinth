mod bower;
mod climbers;
mod coffer;
mod counterpoise;
mod craft;
mod daylight;
mod depth;
mod entrance_garden;
mod entrance_swifts;
mod exhibit;
mod figures;
mod flagship;
mod frame_cost;
mod gear;
mod hamlet;
mod haven;
mod hoist;
mod landscape;
mod light;
mod locals;
mod masonry;
mod meadow;
mod mill;
mod orchard;
mod paint;
mod quay;
mod rampart;
mod regrowth;
mod skerries;
mod sky;
mod smoke;
mod sound;
mod stock;
mod swallows;
mod thicket;
mod thresholds;
mod trade;
mod undercroft;
mod wicket;
mod wild;
mod woodland;
use bevy::{
    core_pipeline::tonemapping::Tonemapping,
    input::mouse::AccumulatedMouseMotion,
    light::CascadeShadowConfigBuilder,
    prelude::*,
    window::{CursorGrabMode, CursorOptions},
};
use paint::*;
use std::sync::Mutex;
use std::{env, sync::mpsc};
use wire::*;
use {
    bevy::render::view::screenshot::{Screenshot, ScreenshotCaptured, save_to_disk},
    std::time::Instant,
};
#[derive(Resource)]
struct Game {
    birds: [Bird; BIRDS],
    sheep: wire::stock::Flock,
    fodder_grams: u16,
    residents: [Resident; RESIDENTS],
    id: usize,
    map: Layout,
    view: View,
    tx: mpsc::SyncSender<Input>,
    rx: Mutex<mpsc::Receiver<wire::Update>>,
    yaw: f32,
    pitch: f32,
    action: Action,
    slot: u8,
    mode: String,
    start: Instant,
    received: Instant,
    frames: Vec<f32>,
    duration: f32,
    photo_tick: u64,
    photo_written: Option<bool>,
    last: u64,
    eye: Vec3,
}
#[derive(Component)]
enum Thing {
    Wicket(usize, usize),
    Counterpoise(counterpoise::Part),
    Door(usize, Vec3),
    Harvest,
    Gate,
    Weight,
    Boat,
    Clasp,
    Prize,
    Fruit,
    Hand,
    Palm,
    Vane,
    Mill(mill::Part),
    Latch,
    Showcase,
}
#[derive(Component)]
struct Lantern;
#[derive(Component)]
struct GateLamp(usize);
#[derive(Component)]
struct Hint;

fn main() -> wire::Result<()> {
    let mut args = env::args().skip(1);
    let addr = args.next().ok_or(
        "usage: client HOST:PORT|wss://HOST/rooms/ROOM/join|--online [mode] [local-ticket-file]",
    )?;
    if addr == "--check-build" {
        let stamp = option_env!("LAB_CLIENT_BUILD").ok_or("unstamped client")?;
        return (args.next().as_deref() == Some(stamp))
            .then_some(())
            .ok_or_else(|| "different client build".into());
    }
    if addr == "--smoke" {
        return smoke::check(&args.next().ok_or("--smoke requires a loopback room")?);
    }
    let addr = if addr == "--online" {
        let endpoint = env::var("LABYRINTH_JOIN")
            .ok()
            .or_else(|| std::fs::read_to_string(".local/hosted-room").ok())
            .ok_or("Set LABYRINTH_JOIN or install a room invitation. See net/README.md.")?;
        let endpoint = endpoint.trim();
        if !endpoint.starts_with("wss://") {
            return Err("Online play needs a secure room invitation".into());
        }
        endpoint.to_owned()
    } else {
        addr
    };
    let mode = args.next().unwrap_or_default();
    let ticket = args.next();
    let mut peer = match net::Client::join_saved(&addr, ticket.as_deref()) {
        Ok(peer) => peer,
        Err(error) if addr.starts_with("wss://") && env::var_os("LAB_READY_FILE").is_some() => {
            eprintln!("Could not join the hosted room ({error})");
            // A full room or an expired invite says nothing about build health.
            std::process::exit(75);
        }
        Err(error) => return Err(error),
    };
    let (tx, inputs) = mpsc::sync_channel::<Input>(1);
    let (views, rx) = mpsc::channel();
    let id = peer.id;
    let map = peer.map.clone();
    let view = peer.view.clone();
    let previous = view.players[id];
    let photo_tick = if mode == "photo-witness" {
        view.tick + 15
    } else {
        view.tick + 70
    };
    println!(
        "joined at tick={} x={:.3} z={:.3}",
        view.tick, previous.body.pos.x, previous.body.pos.z
    );
    let auto = mode.contains("walk");
    let crew = mode.contains("crew");
    let seats = if crew {
        MAX - 1
    } else {
        usize::from(mode.contains("friend"))
    };
    for _ in 0..seats {
        // Use independent sockets. Observers never get a simulation handle.
        if !auto || addr.starts_with("wss://") {
            return Err("crew walks require a private loopback review".into());
        }
        let mut companion = net::Client::join(&addr, 0)?;
        std::thread::spawn(move || {
            let mut walk = if crew {
                scenario::Walk::escort(&companion.map, companion.id)
            } else {
                scenario::Walk::scout(&companion.map)
            };
            loop {
                let input = if !crew && companion.view.tick < 122 {
                    Input {
                        seq: companion.view.tick + 1,
                        ..default()
                    }
                } else {
                    walk.next(&companion.view, companion.id)
                };
                if companion.exchange(input).is_err() {
                    break;
                }
            }
        });
    }
    let call = mode.contains("call");
    let observe = mode.contains("watch");
    let ramble = mode.contains("ramble");
    let fruit = mode.contains("fruit");
    let freeze = mode.contains("sill");
    let follow_farmer = mode == "walk-sill-farmer-film";
    let resume = mode.contains("return");
    let trace_walk = auto && env::var_os("LAB_TRACE_WALK").is_some();
    std::thread::spawn(move || {
        let mut stage = sound::Sound::start();
        // Ordinary play never requests the review walker's routes.
        let mut bot = if !auto {
            scenario::Walk::default()
        } else if resume {
            let index = env::var("LAB_REVIEW_STEP")
                .ok()
                .and_then(|s| s.parse().ok())
                .unwrap_or(0);
            scenario::Walk::resume_return(&peer.map, index, &peer.view)
        } else if observe {
            scenario::Walk::watch(&peer.map, call)
        } else if ramble {
            scenario::Walk::excursion(&peer.map, fruit)
        } else {
            scenario::Walk::tour(&peer.map, fruit)
        };
        let mut waiting = 0;
        let mut observed = None;
        let mut c = Input {
            yaw: previous.body.yaw,
            pitch: previous.pitch,
            slot: previous.selected.min(3),
            ..default()
        };
        loop {
            if let Ok(input) = inputs.try_recv() {
                c = input;
            }
            if auto && !freeze && waiting >= scenario::SETTLE_TICKS && !bot.done() {
                c = bot.next(&peer.view, id)
            } else if follow_farmer {
                // A stationary review visitor turns only their own head.
                // Use the connected player's observations, including the
                // actual transfer tick, independently of the rehearsal.
                let eye = peer.view.players[id].body;
                let worker = peer.residents[husbandry::site(peer.map.seed).farmer];
                let body = worker.body;
                let d = body.pos - eye.pos;
                if body.alive
                    && d.len() < 16.
                    && peer.map.visible(eye.pos, body.pos, &peer.view, 1.2)
                    && scenario::country::clear(peer.map.seed, eye.pos, body.pos, 0.)
                {
                    let turn = d.yaw() - c.yaw;
                    c.yaw += turn.sin().atan2(turn.cos()).clamp(-0.1, 0.1);
                    let pitch = (body.y + 0.93 - eye.y - 1.6).atan2(d.len());
                    c.pitch += (pitch - c.pitch).clamp(-0.05, 0.05);
                    let crop = peer.view.crop;
                    let grams = peer.fodder_grams;
                    if let Some((last_crop, last_grams)) = observed.replace((crop, grams))
                        && worker.job == Job::Tend
                        && ((last_crop == DAY as u16 && crop < last_crop)
                            || (last_grams == 0 && grams > 0))
                    {
                        println!(
                            "farm witness tick={} resident={} crop={crop} fodder_grams={grams}",
                            peer.view.tick, worker.id
                        );
                    }
                }
            }
            waiting += 1;
            c.seq = peer.view.players[id].ack + 1;
            if auto && c.action != Action::None {
                println!("input tick={} action={:?}", peer.view.tick, c.action);
            }
            let run = peer.view.run;
            if let Err(e) = peer.exchange(c) {
                eprintln!("connection ended: {e}");
                break;
            }
            if auto && waiting % 30 == 0 {
                let pl = peer.view.players[id].body;
                if trace_walk {
                    let crew = peer.view.players.map(|p| p.body.pos);
                    let nearby: Vec<_> = peer
                        .residents
                        .iter()
                        .filter(|r| r.body.pos.dist(pl.pos) < 1.75)
                        .map(|r| (r.id, r.body.pos))
                        .collect();
                    println!(
                        "walk trace tick={} target={} command={:?} crew={crew:?} locals={nearby:?}",
                        peer.view.tick,
                        bot.pending(),
                        c.walk
                    );
                }
                println!(
                    "walk tick={} x={:.2} z={:.2} y={:.2} yaw={:.2} gate={:.2} won={} load={:.1} caught={} shortcut={:.2} carrying={}",
                    peer.view.tick,
                    pl.pos.x,
                    pl.pos.z,
                    pl.y,
                    pl.yaw,
                    peer.view.gate,
                    peer.view.won,
                    peer.view.lock.load,
                    peer.view.lock.caught,
                    peer.view.lock.shortcut_lift,
                    peer.view.cargo.grip.held_by(id)
                );
            }
            stage.update(
                &peer.map,
                &peer.view,
                id,
                c.yaw,
                &peer.residents,
                &peer.birds,
                &peer.sheep,
            );
            c.action = Action::None;
            if views
                .send(wire::Update {
                    birds: peer.birds,
                    sheep: peer.sheep,
                    fodder_grams: peer.fodder_grams,
                    banked: None, // the local View already contains the complete hold
                    residents: peer.residents,
                    map: (peer.view.run != run).then(|| peer.map.clone()),
                    view: peer.view.clone(),
                })
                .is_err()
            {
                break;
            }
        }
    });
    play(Game {
        birds: Default::default(),
        sheep: Default::default(),
        fodder_grams: 0,
        residents: Default::default(),
        id,
        map,
        view,
        tx,
        rx: Mutex::new(rx),
        yaw: previous.body.yaw,
        pitch: previous.pitch,
        action: Action::None,
        slot: previous.selected.min(3),
        mode,
        start: Instant::now(),
        received: Instant::now(),
        frames: vec![],
        duration: env::var("LAB_SECONDS")
            .ok()
            .and_then(|s| s.parse().ok())
            .unwrap_or(if observe {
                335.
            } else {
                scenario::VOYAGE_TICKS as f32 / HZ as f32 + 15.
            }),
        photo_tick,
        photo_written: None,
        last: 0,
        eye: Vec3::ZERO,
    })
}

fn play(game: Game) -> wire::Result<()> {
    let assets = AssetPlugin {
        file_path: std::env::current_dir()?
            .join("client/assets")
            .to_string_lossy()
            .into_owned(),
        ..default()
    };
    App::new()
        .insert_resource(game)
        .add_plugins(frame_cost::plugins(DefaultPlugins.set(assets).set(
            WindowPlugin {
                primary_window: Some(Window {
                    title: "Labyrinth  •  The Saffron Mill".into(),
                    resolution: (1280, 720).into(),
                    present_mode: bevy::window::PresentMode::AutoNoVsync,
                    ..default()
                }),
                ..default()
            },
        )))
        .insert_resource(ClearColor(Color::srgb_u8(156, 208, 221)))
        .insert_resource(bevy::light::DirectionalLightShadowMap { size: 1024 })
        .insert_resource(AmbientLight {
            color: Color::srgb_u8(182, 210, 252),
            brightness: 870.,
            ..default()
        })
        .add_plugins(depth::OcclusionPlugin)
        .add_plugins(frame_cost::FrameCost)
        .add_plugins(sky::SkyPlugin)
        .add_plugins(MaterialPlugin::<Surface>::default())
        .init_resource::<light::Lighting>()
        .init_resource::<light::Contacts>()
        .add_systems(Startup, (setup, build, exhibit::hang))
        .add_systems(
            Update,
            (
                control,
                animate,
                pose_figures,
                locals::animate,
                trade::animate,
                thresholds::update,
                coffer::update,
                flagship::update,
                stock::animate,
                wild::update,
                swallows::animate,
                hoist::animate,
                exhibit::wind,
                light::update,
                report,
            )
                .chain(),
        )
        .run();
    Ok(())
}
fn at(p: P, y: f32) -> Vec3 {
    v(p.x, y, -p.z)
}
fn setup(
    mut c: Commands,
    cursor: Option<Single<&mut CursorOptions>>,
    g: Res<Game>,
    depth: Res<depth::Mode>,
) {
    if g.mode.is_empty()
        && let Some(mut cursor) = cursor
    {
        cursor.grab_mode = CursorGrabMode::Locked;
        cursor.visible = false;
    }
    let mut camera = c.spawn((
        Camera3d::default(),
        Projection::Perspective(PerspectiveProjection {
            fov: 1.17,
            near: 0.035,
            ..default()
        }),
        Msaa::Off,
        bevy::anti_alias::fxaa::Fxaa::default(),
        Tonemapping::TonyMcMapface,
        DistanceFog {
            color: Color::srgb_u8(171, 204, 222),
            falloff: FogFalloff::ExponentialSquared { density: 0.018 },
            ..default()
        },
    ));
    if *depth != depth::Mode::Off {
        camera.insert(bevy::core_pipeline::prepass::DepthPrepass);
    }
    c.spawn((
        DirectionalLight {
            color: Color::srgb_u8(255, 222, 167),
            illuminance: 13300.,
            shadows_enabled: true,
            ..default()
        },
        CascadeShadowConfigBuilder {
            num_cascades: 2,
            minimum_distance: 0.1,
            maximum_distance: 36.,
            first_cascade_far_bound: 9.,
            ..default()
        }
        .build(),
        Transform::from_translation(daylight::direction()).looking_at(Vec3::ZERO, Y),
    ));
    c.spawn((
        Lantern,
        PointLight {
            color: Color::srgb_u8(255, 165, 75),
            intensity: 0.,
            range: 10.,
            ..default()
        },
    ));
    c.spawn((
        Text::new(""),
        Hint,
        TextFont {
            font_size: 16.,
            ..default()
        },
        TextColor(Color::srgb_u8(255, 242, 198)),
        TextShadow::default(),
        Node {
            position_type: PositionType::Absolute,
            bottom: px(34),
            justify_self: JustifySelf::Center,
            ..default()
        },
    ));
    c.spawn((
        Node {
            position_type: PositionType::Absolute,
            left: percent(50),
            top: percent(50),
            width: px(4),
            height: px(4),
            ..default()
        },
        BackgroundColor(Color::srgba(1., 0.97, 0.8, 0.8)),
    ));
}
#[derive(Component)]
struct District;
fn district_lights(c: &mut Commands, seed: u64) {
    let west = undercroft::lamp_center(seed, -1.);
    let east = undercroft::lamp_center(seed, 1.);
    let site = inlet::site(seed);
    let lantern = |where_: P, lift| (where_.x, port::floor(seed, where_) + lift, where_.z);
    let mill = terrain::door(seed, terrain::MILL);
    let inn = terrain::door(seed, terrain::INN);
    for (x, y, z) in [
        lantern(terrain::town::stall(seed), 2.28),
        lantern(terrain::town::well_side(seed), 2.15),
        lantern(inn, 2.48),
        lantern(mill, 2.37),
        lantern(site.bridge, 2.92),
        lantern(site.landing, 2.41),
        (1.2, height(seed, 14.5) + 1.4, 14.5),
        (2.1, height(seed, 38.44) + 2.55, 38.44),
        (west.x, west.y, west.z),
        (east.x, east.y, east.z),
    ] {
        c.spawn((
            District,
            PointLight {
                color: Color::srgb_u8(255, 165, 69),
                intensity: 0.,
                range: 5.,
                ..default()
            },
            Transform::from_xyz(x, y, -z),
        ));
    }
    for (i, gate) in valley::gates(seed).iter().enumerate() {
        for face in [-1., 1.] {
            let lens = rampart::lamp_center(seed, i, face);
            // Put the light just below the shade so the glass and sill catch it.
            let spill = p(lens.x, lens.z) + gate.outward * (face * 0.39);
            c.spawn((
                District,
                GateLamp(i),
                PointLight {
                    color: Color::srgb_u8(255, 171, 90),
                    intensity: 0.,
                    range: 9.5,
                    radius: 0.32,
                    ..default()
                },
                Transform::from_translation(at(spill, lens.y - 0.46)),
            ));
        }
    }
}
fn build(
    mut commands: Commands,
    g: Res<Game>,
    mut meshes: ResMut<Assets<Mesh>>,
    mut poses: ResMut<Assets<bevy::mesh::skinning::SkinnedMeshInverseBindposes>>,
    mut mats: ResMut<Assets<Surface>>,
    mut standard: ResMut<Assets<StandardMaterial>>,
    mut images: ResMut<Assets<Image>>,
    clouds: Res<sky::CloudMap>,
    assets: Res<AssetServer>,
) {
    let m = &g.map;
    district_lights(&mut commands, m.seed);
    paint::prepare_motion(&assets);
    let surface = mats.add(Surface {
        extension: Gouache {
            leafage: images.add(leafage()),
            pigments: images.add(pigments()),
            glazes: images.add(glazes()),
            daylight: images.add(daylight::image(m.seed)),
            survey: daylight::origin(m.seed),
            clouds: clouds.0.clone(),
            ..default()
        },
        base: StandardMaterial {
            perceptual_roughness: 0.92,
            cull_mode: None,
            double_sided: true,
            ..default()
        },
    });
    let crowns = wild::crowns(&mut mats, &surface);
    regrowth::spawn(&mut commands, &mut meshes, &surface, &crowns, m.seed);
    climbers::spawn(&mut commands, &mut meshes, &surface, m.seed);
    commands.insert_resource(wild::Cover(surface.clone(), crowns));
    commands.spawn((
        District,
        Mesh3d(meshes.add(landscape::trees(m).mesh())),
        MeshMaterial3d(surface.clone()),
    ));
    hoist::spawn(&mut commands, &mut meshes, &surface, m);
    swallows::spawn(&mut commands, &mut meshes, &surface);
    stock::spawn(&mut commands, &mut meshes, &surface, m.seed);
    flagship::spawn(&mut commands, &mut meshes, &surface, m.seed);
    coffer::spawn(&mut commands, &mut meshes, &surface, m);
    let mut port = hamlet::build(m.seed).expect("python3 tools/content.py bake estuary");
    mill::riverbanks(m.seed, &mut port);
    masonry::spawn(
        &mut commands,
        &mut meshes,
        &surface,
        &mut standard,
        m,
        &port.houses,
    );
    let leaf = [0, 1].map(|i| meshes.add(wicket::leaf(i).mesh()));
    for (site, &w) in valley::wicket::sites(m.seed).iter().enumerate() {
        commands.spawn((
            District,
            Mesh3d(meshes.add(wicket::frame(w).mesh())),
            MeshMaterial3d(surface.clone()),
        ));
        for (side, handle) in leaf.iter().enumerate() {
            commands.spawn((
                District,
                Thing::Wicket(site, side),
                Mesh3d(handle.clone()),
                MeshMaterial3d(surface.clone()),
            ));
        }
    }
    haven::spawn(&mut commands, &mut meshes, &surface, m);
    let mut draw = |mesh: Paint, kind: Option<Thing>| {
        let mut entity = commands.spawn((
            District,
            Mesh3d(meshes.add(mesh.mesh())),
            MeshMaterial3d(surface.clone()),
        ));
        if let Some(k) = kind {
            entity.insert(k);
        }
    };
    for (mesh, part) in counterpoise::build(m.seed) {
        draw(mesh, Some(Thing::Counterpoise(part)));
    }
    let mut fruit = Paint::default();
    gear::apple(&mut fruit);
    draw(fruit, Some(Thing::Fruit));
    draw(gear::grip(true), Some(Thing::Hand));
    draw(gear::grip(false), Some(Thing::Palm));
    let [pier, boat, light, relic, clasp, glass, water] =
        quay::for_seed(m.seed).expect("python3 tools/content.py bake harbor");
    draw(pier, None);
    draw(light, None);
    draw(boat, Some(Thing::Boat));
    draw(relic, Some(Thing::Prize));
    draw(clasp, Some(Thing::Clasp));
    draw(orchard::landmarks(m), None);
    draw(landscape::terrain(m), None);
    draw(meadow::build(m), None);
    draw(port.soil, None);
    draw(port.village, None);
    for (i, gate) in valley::gates(m.seed).iter().enumerate() {
        let origin = at(gate.center, gate.base);
        draw(rampart::door(i, gate), Some(Thing::Door(i, origin)));
    }
    draw(craft::buildings(m), None);
    for (mesh, part) in mill::build(m.seed) {
        draw(mesh, part.map(Thing::Mill));
    }
    draw(undercroft::build(m), None);
    draw(thicket::build(m), None);
    match env::var("LAB_ENTRANCE").as_deref() {
        Ok("garden") => draw(entrance_garden::build(m), None),
        Ok("swifts") => draw(entrance_swifts::build(m), None),
        _ => (),
    };

    for (shape, kind) in craft::moving(m) {
        draw(shape, Some(kind))
    }
    commands.spawn((
        District,
        light::BeaconGlass,
        Mesh3d(meshes.add(glass.mesh())),
        MeshMaterial3d(standard.add(StandardMaterial {
            // The pane luminance is scene-referred, like the sun and porch lights.
            emissive_exposure_weight: 1.,
            perceptual_roughness: 0.24,
            double_sided: true,
            cull_mode: None,
            ..default()
        })),
    ));
    // The displaced inlet receives the wharf's shadow. A flat depth
    // surrogate of the waves would instead paint bands across the sea.
    for plane in [water, port.water] {
        commands.spawn((
            District,
            Mesh3d(meshes.add(plane.mesh())),
            MeshMaterial3d(surface.clone()),
            bevy::light::NotShadowCaster,
        ));
    }
    locals::spawn(&mut commands, &mut meshes, &surface, &mut poses, m.seed);
    trade::spawn(&mut commands, &mut meshes, &surface, m.seed);
    for (mesh, figure) in figures::models() {
        commands.spawn((
            District,
            Mesh3d(meshes.add(mesh.mesh())),
            MeshMaterial3d(surface.clone()),
            figure,
        ));
    }
}
fn pose_figures(
    g: Res<Game>,
    time: Res<Time>,
    mut contacts: ResMut<light::Contacts>,
    mut animals: Local<figures::AnimalMotion>,
    mut parts: Query<(&figures::Figure, &mut Transform, &mut Visibility)>,
) {
    contacts.begin(g.eye);
    animals.update(&g.view, time.elapsed_secs(), g.map.seed);
    for (part, mut transform, mut visibility) in &mut parts {
        let visible = figures::pose(
            part,
            &g.view,
            g.id,
            time.elapsed_secs(),
            &mut transform,
            g.map.seed,
            &animals,
        );
        *visibility = if visible {
            part.contact(&mut contacts, &transform);
            Visibility::Inherited
        } else {
            Visibility::Hidden
        };
    }
}
fn control(
    mut g: ResMut<Game>,
    keys: Res<ButtonInput<KeyCode>>,
    motion: Res<AccumulatedMouseMotion>,
    mut exit: MessageWriter<AppExit>,
    mut c: Commands,
    old: Query<Entity, With<District>>,
    mut rebuild: Local<Option<bevy::ecs::system::SystemId>>,
) {
    use KeyCode::*;
    if keys.just_pressed(Escape)
        || env::var_os("LAB_STOP").is_some_and(|f| std::path::Path::new(&f).is_file())
    {
        exit.write(AppExit::Success);
    }
    loop {
        if g.mode.starts_with("photo") && g.view.tick >= g.photo_tick {
            break;
        }
        let packet = g.rx.lock().unwrap().try_recv();
        match packet {
            Ok(u) => {
                if let Some(map) = u.map {
                    g.map = map;
                    for e in &old {
                        c.entity(e).despawn()
                    }
                    let system = *rebuild.get_or_insert_with(|| c.register_system(build));
                    c.run_system(system);
                }
                g.birds = u.birds;
                g.sheep = u.sheep;
                g.fodder_grams = u.fodder_grams;
                g.residents = u.residents;
                g.view = u.view;
                g.received = Instant::now();
            }
            Err(mpsc::TryRecvError::Empty) => break,
            Err(_) => {
                exit.write(AppExit::Success);
                break;
            }
        }
    }
    if g.mode.contains("walk") {
        let pl = g.view.players[g.id];
        g.yaw = pl.body.yaw;
        g.pitch = pl.pitch;
        return;
    }
    g.yaw += motion.delta.x * 0.0024;
    g.pitch = (g.pitch - motion.delta.y * 0.0024).clamp(-1.48, 1.48);
    let f = forward(g.yaw);
    let key = |k| if keys.pressed(k) { 1. } else { 0. };
    let walk = (f * (key(KeyW) - key(KeyS)) + p(f.z, -f.x) * (key(KeyD) - key(KeyA))).unit();
    for (k, a) in [
        (KeyE, Action::Use),
        (KeyQ, Action::Drop),
        (KeyF, Action::Call),
        (KeyR, Action::ResetWeight),
        (KeyZ, Action::Sleep),
        (KeyN, Action::New),
    ] {
        if keys.just_pressed(k) {
            g.action = a;
        }
    }
    for (i, k) in [Digit1, Digit2, Digit3, Digit4].into_iter().enumerate() {
        if keys.just_pressed(k) {
            g.slot = i as u8;
        }
    }
    let input = Input {
        walk,
        yaw: g.yaw,
        pitch: g.pitch,
        action: g.action,
        slot: g.slot,
        ..default()
    };
    let sent = g.tx.try_send(input).is_ok();
    if sent {
        g.action = Action::None
    }
}
fn animate(
    mut g: ResMut<Game>,
    time: Res<Time>,
    mut cam: Single<&mut Transform, With<Camera3d>>,
    mut things: Query<(&Thing, &mut Transform, &mut Visibility), Without<Camera3d>>,
    mut text: Single<&mut Text, With<Hint>>,
) {
    let pl = g.view.players[g.id];
    let mut body = pl.body;
    if pl.life == Life::Dead
        && let Some(other) = g
            .view
            .players
            .iter()
            .find(|p| p.online && p.life == Life::Awake)
    {
        body = other.body
    }
    let eye = at(
        body.pos,
        body.y + if pl.life == Life::Down { 0.56 } else { 1.6 },
    );
    if g.eye.distance(eye) > 1. || g.eye == Vec3::ZERO {
        g.eye = eye
    }
    g.eye = g.eye.lerp(eye, 1. - (-time.delta_secs() * 31.).exp());
    cam.translation = g.eye;
    let facing = Quat::from_rotation_y(-g.yaw) * Quat::from_rotation_x(g.pitch);
    cam.rotation = if g.mode.contains("walk") {
        cam.rotation
            .slerp(facing, 1. - (-time.delta_secs() * 19.).exp())
    } else {
        facing
    };
    if g.mode == "photo-overview" {
        let center = inlet::site(g.map.seed).origin;
        **cam = Transform::from_translation(at(center + p(-46., -93.), 72.))
            .looking_at(at(center, port::floor(g.map.seed, center)), Y);
    }
    if g.mode == "photo-basin" {
        **cam = Transform::from_xyz(-73., 352., 370.).looking_at(v(0., 0., 180.), Y);
    }
    if g.mode == "photo-plan" {
        **cam = Transform::from_xyz(0., 520., 166.).looking_at(v(0., 0., 146.), Y);
    }
    let fraction = if g.mode.starts_with("photo") {
        0.
    } else {
        (g.received.elapsed().as_secs_f32() * HZ as f32).min(1.)
    };
    let t = (g.view.tick as f32 + fraction) / HZ as f32;
    let m = &g.map;
    let a = &g.view;
    // The same body is visible at rest, in transit and after delivery.
    for (k, mut tr, mut vis) in &mut things {
        let mut on = true;
        let mut rot = Quat::IDENTITY;
        let pos = match *k {
            Thing::Harvest => {
                let growth = a.crop as f32 / DAY as f32;
                on = growth > 0.01;
                Y * ((growth - 1.) * 1.30)
            }
            Thing::Door(i, origin) => origin + Y * a.doors[i],
            Thing::Counterpoise(part) => {
                let at = part.pose(m.seed, &a.lock);
                tr.scale = at.scale;
                rot = at.rotation;
                at.translation
            }
            Thing::Wicket(i, side) => {
                let w = valley::wicket::sites(m.seed)[i];
                let pin = w.hinge(side);
                let edge = w.tip(side, a.wickets[i][side]) - pin;
                rot = Quat::from_rotation_y(edge.z.atan2(edge.x));
                at(pin, w.base)
            }
            Thing::Gate => at(p(0., GATE), height(m.seed, GATE) + a.gate * 3.5),
            Thing::Weight => at(a.barrel.pos, a.barrel.y),
            Thing::Boat => at(a.crossing.boat(m.seed), harbor::DECK),
            Thing::Prize => {
                let item = a.cargo.item;
                on = item.alive;
                at(item.pos, item.y)
            }
            Thing::Clasp => {
                on = a.won;
                at(harbor::cradle(m.seed, a.tick), harbor::DECK + harbor::LIP)
            }
            Thing::Palm => {
                on = a.cargo.grip.held_by(g.id);
                rot = Quat::from_rotation_y(-g.yaw);
                at(a.cargo.item.pos, a.cargo.item.y) + rot * v(0.21, 0.018, 0.11)
            }
            Thing::Showcase => {
                on = pl.trophy;
                let base = inlet::site(m.seed).market;
                at(base, port::floor(m.seed, base) + 1.05)
            }
            Thing::Fruit => {
                on = a.apple.is_some();
                let q = a.apple.unwrap_or_default();
                at(q, region::height(m.seed, q.x, q.z) + 0.12)
            }
            Thing::Hand => {
                on = pl.slots[g.slot as usize]
                    && pl.life == Life::Awake
                    && a.holder.is_none()
                    && !a.cargo.grip.held_by(g.id);
                rot = cam.rotation;
                g.eye + rot * v(0.32, -0.235 + 0.006 * (t * 2.6).sin(), -0.57)
            }
            Thing::Vane => {
                let post = craft::line(m.seed, -2.64);
                let q = p(post.x, post.z);
                rot = Quat::from_rotation_y(0.4 + gust(q, t) * 0.39);
                at(q, post.y + 1.22)
            }
            Thing::Mill(part) => {
                let at = part.pose(t);
                tr.scale = at.scale;
                rot = at.rotation;
                at.translation
            }
            Thing::Latch => {
                rot = if a.latched {
                    tr.rotation.slerp(
                        Quat::from_rotation_z(
                            0.44 + 0.56 * (a.gate * std::f32::consts::TAU * 7.).cos(),
                        ),
                        1. - (-time.delta_secs() * 33.).exp(),
                    )
                } else {
                    Quat::from_rotation_z(-1.)
                };
                at(m.latch, height(m.seed, m.latch.z) + 1.2)
            }
        };
        tr.translation = pos;
        tr.rotation = rot;
        *vis = if on {
            Visibility::Inherited
        } else {
            Visibility::Hidden
        }
    }
    let near = |q: P| pl.body.pos.dist(q) < 2.05 && m.visible(pl.body.pos, q, a, 1.6);
    let visible = |q: P| near(q) && forward(g.yaw).dot((q - pl.body.pos).unit()) > 0.42;
    let message_text;
    let hint = if a.wipe {
        "Expedition lost    /    N   Begin again"
    } else if a.won {
        let count = a.hold.count();
        let noun = if count == 1 { "treasure" } else { "treasures" };
        message_text = format!("{count} {noun} aboard    /    N   Sail to the next island");
        &message_text
    } else if pl.life == Life::Down {
        "Down    /    A friend can help"
    } else if a.holder == Some(g.id as u8) {
        "E   Let go"
    } else if pl.life == Life::Dead {
        "Watching a survivor until dawn"
    } else if pl.life == Life::Asleep {
        "Resting / Waiting for your party"
    } else if let Some(trip) = a.cast_off(m, g.id) {
        match trip {
            voyage::Passage::Ashore => "E   Take the launch ashore",
            voyage::Passage::Home => "E   Return to your ship",
            voyage::Passage::Call => "E   Call the launch",
        }
    } else if let Some(action) = a.handling(m, g.id) {
        use harbor::Handling::*;
        match action {
            Unseal => "E   Open the chest",
            Opening => "Unlocking the chest",
            Lift => "E   Lift the Tideglass",
            Reclaim => "E   Take back the Tideglass",
            Pass(_) => "E   Pass to crewmate     Q   Set down",
            Land => "E   Secure aboard",
            Lowering => "Lowering into the cradle",
            Occupied => "Q   Set down the Tideglass",
        }
    } else if a
        .players
        .iter()
        .any(|p| p.online && p.life == Life::Down && near(p.body.pos))
    {
        "E   Help up"
    } else if let Some(offer) = a.offer(m, g.id) {
        let money = a.crossing.purse[g.id];
        let food = offer.food();
        message_text = if a.crossing.provisions[g.id] > 0 {
            format!(
                "Packed {food}    /    {} s of easier carrying",
                a.crossing.provisions[g.id]
            )
        } else if a.crossing.stores == 0 {
            "No more provisions today".to_owned()
        } else if money < offer.price {
            format!("Not enough coins for {food}")
        } else {
            let unit = if offer.price == 1 { "coin" } else { "coins" };
            format!(
                "E   Buy {food} for {} {unit}    /    Carry faster    /    Purse  {money}",
                offer.price
            )
        };
        &message_text
    } else if visible(m.latch) && pl.body.pos.z > GATE + 0.3 && a.gate < 1. {
        "E   Pump the return lever"
    } else if visible(m.latch) && pl.body.pos.z > GATE + 0.3 && !a.latched {
        "E   Secure the latch"
    } else if a.clock >= DUSK
        && a.clock < NIGHT
        && valley::depth_at(m.seed, pl.body.pos).abs() < 60.
    {
        "Night approaches    /    The doors will close"
    } else if near(m.refuge) && (a.clock > DUSK || visible(m.refuge)) {
        "Z   Rest until dawn"
    } else if !pl.slots[g.slot as usize] && a.apple.is_some_and(visible) {
        "E   Take apple"
    } else if visible(a.barrel.pos) && a.holder.is_none() {
        "E   Grip barrel"
    } else if near(m.barrel) && a.holder.is_none() && a.barrel.pos.dist(m.barrel) > 3. {
        "R   Recover barrel"
    } else if pl.slots[g.slot as usize] {
        "Q   Set down apple"
    } else if !a.found
        && wire::flagship::aboard(m.seed, pl.body.pos)
        && pl.body.pos.dist(harbor::cradle(m.seed, a.tick)) < 5.6
        && g.pitch < -0.18
        && forward(g.yaw).dot((harbor::cradle(m.seed, a.tick) - pl.body.pos).unit()) > 0.62
    {
        "Empty cradle    /    Bring the Tideglass here"
    } else if !a.found && wire::flagship::aboard(m.seed, pl.body.pos) {
        "Take the small boat ashore. Bring the Tideglass back to this ship."
    } else if a.crossing.moving()
        && harbor::aboard(pl.body.pos, a.crossing.boat(m.seed))
        && !a.found
    {
        "Find the treasure at the heart of the labyrinth."
    } else if !a.found && near(harbor::cradle(m.seed, a.tick)) {
        "The Tideglass belongs in this cradle"
    } else {
        ""
    };
    let mut message = hint.to_owned();
    if pl.slots.iter().any(|s| *s) {
        let slots = (0..4)
            .map(|i| {
                let item = if pl.slots[i] { "apple" } else { "-" };
                if g.slot as usize == i {
                    format!("[{} {item}]", i + 1)
                } else {
                    format!("{} {item}", i + 1)
                }
            })
            .collect::<Vec<_>>()
            .join("    ");
        message = format!("{slots}        {hint}");
    }
    if matches!(
        g.mode.as_str(),
        "photo-overview" | "photo-basin" | "photo-plan"
    ) {
        message.clear();
    }
    if text.0 != message {
        text.0 = message;
    }
}

fn report(
    mut g: ResMut<Game>,
    ready: Option<Res<wild::Ready>>,
    time: Res<Time<Real>>,
    keys: Res<ButtonInput<KeyCode>>,
    mut c: Commands,
    mut exit: MessageWriter<AppExit>,
    camera: Single<&Camera, With<Camera3d>>,
    mut startup: Local<u8>,
) {
    // Confirm both a live room and a running window. A process that dies
    // before this point has never demonstrated a playable launch.
    if *startup < 20 && g.view.players[g.id].ack > 0 {
        *startup += 1;
        if *startup == 20
            && let Some(path) = env::var_os("LAB_READY_FILE")
        {
            if let Err(error) = std::fs::write(path, b"ready") {
                eprintln!("Could not acknowledge desktop startup ({error})");
            }
        }
    }
    let elapsed = g.start.elapsed().as_secs_f32();
    if elapsed > 2. && !g.mode.is_empty() {
        let ms = time.delta_secs() * 1000.;
        g.frames.push(ms);
        if g.mode.contains("film") && ms > 50. {
            let q = g.view.players[g.id].body.pos;
            println!(
                "slow tick={} x={:.2} z={:.2} ms={:.2}",
                g.view.tick, q.x, q.z, ms
            );
        }
    }
    let tick = g.view.tick;
    // Close a voyage recording only after the real payoff. Timed performance
    // trials retain their requested duration, including the return to port.
    if g.view.won && g.mode.contains("record") {
        g.duration = g.duration.min(elapsed + 6.);
    }
    if keys.just_pressed(KeyCode::F12)
        || (g.mode.contains("photo")
            && ready.is_some()
            && tick >= g.photo_tick
            && g.frames.len() >= 12
            && g.last == 0)
        || (g.mode.contains("walk") && !g.mode.contains("film") && tick >= g.last + 60)
    {
        let path = env::var("LAB_STILL").unwrap_or_else(|_| {
            format!(
                ".local/photos/s{}-{}-{tick:05}.png",
                g.map.seed,
                if g.view.clock >= NIGHT {
                    "night"
                } else {
                    "day"
                }
            )
        });
        let mut photo = c.spawn(Screenshot(camera.target.clone()));
        if g.mode.contains("photo") {
            // Render readback is asynchronous. Never leave before the pixels
            // have reached disk, even if the system missed its target tick.
            photo.observe(
                move |capture: On<ScreenshotCaptured>, mut state: ResMut<Game>| {
                    let result = capture
                        .image
                        .clone()
                        .try_into_dynamic()
                        .map_err(|e| format!("{e:?}"))
                        .and_then(|img| img.to_rgb8().save(&path).map_err(|e| e.to_string()));
                    if let Err(ref error) = result {
                        eprintln!("Cannot write {path}: {error}");
                    }
                    state.photo_written = Some(result.is_ok());
                },
            );
        } else {
            photo.observe(save_to_disk(path));
        }
        g.last = tick;
    }
    if g.mode.contains("photo")
        && (g.photo_written == Some(false) || (elapsed > 20. && g.photo_written.is_none()))
    {
        eprintln!("Photo capture did not complete in the allotted time");
        exit.write(AppExit::error());
        return;
    }
    if (g.mode.contains("photo") && g.photo_written == Some(true))
        || (g.mode.contains("walk") && elapsed > g.duration)
        || keys.just_pressed(KeyCode::Escape)
    {
        g.frames.sort_by(f32::total_cmp);
        let n = g.frames.len();
        if n > 0 {
            if g.mode.contains("walk") {
                println!(
                    "voyage players={} secured={} aboard={}",
                    g.view.players.iter().filter(|p| p.online).count(),
                    g.view.cargo.grip == harbor::Grip::Secured,
                    wire::flagship::aboard(g.map.seed, g.view.players[g.id].body.pos)
                );
            }
            println!(
                "frames={n} ms p50={} p95={} p99={} max={} over50={} tick={tick} won={} found={}",
                g.frames[n / 2],
                g.frames[n * 95 / 100],
                g.frames[n * 99 / 100],
                g.frames[n - 1],
                g.frames.iter().filter(|x| **x > 50.).count(),
                g.view.won,
                g.view.found
            );
        }
        exit.write(AppExit::Success);
    }
}

//! One owner for the look in both play and capture. Bad edits leave the last good values active.
use super::*;
mod air;
mod contacts;
pub use contacts::Contacts;

#[derive(Component)]
pub(super) struct BeaconGlass;

// The opaque panes keep the depth of the baked lantern. The ironwork,
// intervening hills and sea haze all stand between the eye and the flame.
fn beacon_emission(amber: f32, dark: f32) -> LinearRgba {
    let flame = (amber + dark).clamp(0., 1.);
    LinearRgba::rgb(2600. * flame, 1210. * flame, 335. * flame)
}

#[derive(serde::Deserialize)]
#[serde(deny_unknown_fields)]
struct Look {
    sun_lux: f32,
    sky_fill: f32,
    haze: f32,
    roughness: f32,
    lantern_lumens: f32,
}
impl Look {
    fn valid(&self) -> bool {
        (100.0..=50000.).contains(&self.sun_lux)
            && (1.0..=5000.).contains(&self.sky_fill)
            && (0.001..=0.1).contains(&self.haze)
            && (0.05..=1.).contains(&self.roughness)
            && (0.0..=500000.).contains(&self.lantern_lumens)
    }
}
#[derive(Resource)]
pub struct Lighting {
    look: Look,
    pub(super) sky: sky::SkyLight,
    next: f32,
    source: String,
    previous: Option<(u64, valley::Lifts)>,
    drive: [f32; valley::DRIVES],
}
impl Default for Lighting {
    fn default() -> Self {
        Self {
            look: serde_json::from_str(include_str!("../look.json")).unwrap(),
            sky: sky::SkyLight::default(),
            next: 0.,
            source: String::new(),
            previous: None,
            drive: [0.; valley::DRIVES],
        }
    }
}
impl Lighting {
    // Hold between network updates. A jammed gate loses its extra light even
    // halfway down, and reconnects never produce a false flash of movement.
    fn observe_lifts(&mut self, view: &View) {
        let Some((tick, lifts)) = self.previous.replace((view.tick, view.doors)) else {
            return;
        };
        if tick == view.tick {
            return;
        }
        let elapsed = view.tick.saturating_sub(tick) as f32 / HZ as f32;
        if elapsed == 0. || elapsed > 0.5 {
            self.drive.fill(0.);
            return;
        }
        for (i, drive) in self.drive.iter_mut().enumerate() {
            let speed = (view.doors[i] - lifts[i]) / elapsed;
            let target = (speed / 0.72).clamp(-1., 1.);
            *drive += (target - *drive) * (elapsed * 6.).min(1.);
        }
    }
}
/// Windows, lighthouse and sky experience the same twilight.
pub(super) fn day_phase(clock: u32) -> (f32, f32) {
    let clock = clock as f32;
    let dusk = smooth((clock - DUSK as f32 + 1800.) / 1800.);
    let dark = smooth((clock - DUSK as f32) / ((NIGHT - DUSK) as f32))
        * (1. - smooth((clock - DAY as f32 + 1200.) / 1200.));
    let amber = dusk * (1. - dark) * (1. - smooth((clock - DAY as f32 + 1800.) / 1800.));
    (amber, dark)
}

fn smooth(t: f32) -> f32 {
    let x = t.clamp(0., 1.);
    x * x * (3. - 2. * x)
}

// Blend the four nearest bay centres. A binary works test would change
// the colour of the entire view with one footstep across a survey line.
fn enclosure(seed: u64, eye: P) -> f32 {
    use valley::grid::{EAST, NORTH, SOUTH, SPAN, WEST};
    // The gate overhangs the approach, including when the outermost
    // surveyed bay holds the doorway. Only the bank ends at the grid.
    let gate = valley::gates(seed)[0];
    let distance = gate.center.dist(eye);
    let (_, side) = gate.offset(eye);
    let throat = 0.62 * smooth((18. - side) / 14.) * smooth((18. - distance) / 12.);
    let rim = (eye.x - WEST)
        .min(EAST - eye.x)
        .min(eye.z - SOUTH)
        .min(NORTH - eye.z);
    if rim <= 0. {
        return throat;
    }
    let axis = |v: f32, edge: f32| {
        let u = (v - edge) / SPAN - 0.5;
        (edge + (u.floor() + 0.5) * SPAN, smooth(u - u.floor()))
    };
    let (x, tx) = axis(eye.x, WEST);
    let (z, tz) = axis(eye.z, SOUTH);
    let row = |z| {
        let bay = |x| u8::from(valley::works(seed, p(x, z))) as f32;
        bay(x) * (1. - tx) + bay(x + SPAN) * tx
    };
    let stone = row(z) * (1. - tz) + row(z + SPAN) * tz;
    // Signed depth flips at an outer wall, even far from the door.
    // Blend the two sides with the same survey weight as the masonry.
    let outside = smooth((5. - distance) / 18.);
    let inside = smooth((5. + distance) / 18.);
    let bank = stone * (0.15 + 0.23 * (outside + (inside - outside) * stone));
    (smooth(rim / SPAN) * bank).max(throat)
}

// Cool spray stays in the low waterworks. The hilltops behind them must
// remain readable in daylight, including from within the stepped maze.
fn spray(eye: P) -> f32 {
    smooth((14. - eye.x.abs()) / 6.) * smooth((eye.z - 8.) / 8.) * smooth((56. - eye.z) / 12.)
}

pub fn update(
    g: Res<Game>,
    contacts: Res<Contacts>,
    time: Res<Time>,
    mut state: ResMut<Lighting>,
    mut sun: Single<&mut DirectionalLight>,
    mut porch: Query<(&mut PointLight, Option<&GateLamp>), Without<Lantern>>,
    mut lamp: Single<(&mut PointLight, &mut Transform), With<Lantern>>,
    mut ambient: ResMut<AmbientLight>,
    mut sky: ResMut<ClearColor>,
    fog: Single<(&mut DistanceFog, &Transform), (With<Camera3d>, Without<Lantern>)>,
    panes: Query<&MeshMaterial3d<StandardMaterial>, With<BeaconGlass>>,
    mut standard: ResMut<Assets<StandardMaterial>>,
    mut materials: ResMut<Assets<Surface>>,
    assets: Res<AssetServer>,
    mut modified: Local<[Option<std::time::SystemTime>; 5]>,
) {
    let t = time.elapsed_secs();
    if t >= state.next {
        state.next = t + 0.5;
        for (stamp, shader) in modified.iter_mut().zip([
            "gouache.wgsl",
            "sky.wgsl",
            "wind.wgsl",
            "pigments.wgsl",
            "leaf.wgsl",
        ]) {
            if let Ok(next) =
                std::fs::metadata(format!("client/assets/{shader}")).and_then(|f| f.modified())
                && stamp.replace(next).is_some_and(|prev| prev != next)
            {
                assets.reload(shader);
                info!("reloaded {shader}");
            }
        }
        if let Ok(raw) = std::fs::read_to_string("client/look.json")
            && state.source != raw
        {
            match serde_json::from_str::<Look>(&raw) {
                Ok(config) if config.valid() => {
                    for (_, mat) in materials.iter_mut() {
                        if !mat.base.unlit {
                            mat.base.perceptual_roughness = config.roughness;
                        }
                    }
                    state.look = config;
                    info!("applied client/look.json");
                }
                _ => warn!("client/look.json invalid or out of range, keeping previous look"),
            }
            state.source = raw;
        }
    }
    // The same 30 Hz source drives cloth, grass, wheel, water and spatial audio.
    // Keep the simulation and render clocks aligned across reconnects.
    let clock = g.view.tick as f32 / HZ as f32;
    // Assets::iter_mut marks every yielded material modified. Only upload
    // fresh wind and cloud uniforms when the server advances or a new
    // material arrives, even if several frames show the same tick.
    let weather = wire::weather::at(g.map.seed, &g.view);
    let air = air::Air::new(&g.view, &weather);
    state.sky = air.sky;
    let front = air.sky.front;
    if materials
        .iter()
        .any(|(_, s)| s.extension.world_seconds != clock || s.extension.front != front)
    {
        for (_, surface) in materials.iter_mut() {
            surface.extension.world_seconds = clock;
            surface.extension.front = front;
            surface.extension.contacts = contacts.clone();
        }
    }
    let l = &state.look;
    let (amber, dark) = (air.amber, air.dark);
    let emission = beacon_emission(amber, dark);
    for pane in &panes {
        if standard
            .get(&pane.0)
            .is_some_and(|m| m.emissive != emission)
            && let Some(material) = standard.get_mut(&pane.0)
        {
            material.emissive = emission;
        }
    }
    let rgb = |a: [u8; 3]| Srgba::rgb_u8(a[0], a[1], a[2]);
    let blend = |a, b, c| Color::from(rgb(a).mix(&rgb(b), air.gold).mix(&rgb(c), dark));
    let mix_color =
        |a: Color, b: Color, amount: f32| Color::from(a.to_srgba().mix(&b.to_srgba(), amount));
    let overcast = (0.35 * weather.cloud + 0.35 * weather.rain) * (1. - dark);
    sun.color = mix_color(
        blend([255, 222, 169], [255, 144, 78], [150, 177, 255]),
        Color::srgb_u8(225, 231, 242),
        overcast,
    );
    sun.illuminance = l.sun_lux * air.direct;
    ambient.color = mix_color(
        blend([151, 196, 238], [190, 157, 225], [130, 159, 228]),
        Color::srgb_u8(188, 205, 227),
        overcast,
    );
    ambient.brightness = l.sky_fill * air.fill;
    sky.0 = blend([126, 201, 230], [253, 168, 123], [32, 45, 80]);
    let (mut fog, camera) = fog.into_inner();
    fog.color = mix_color(
        blend([137, 174, 198], [234, 164, 129], [47, 62, 101]),
        Color::srgb_u8(157, 173, 183),
        overcast,
    );
    let eye = p(camera.translation.x, -camera.translation.z);
    let clearance = camera.translation.y - region::height(g.map.seed, eye.x, eye.z);
    let low = 1. - smooth((clearance - 8.) / 20.);
    let interior = spray(eye) * low;
    let shadow = interior.max(enclosure(g.map.seed, eye) * low);
    fog.color = mix_color(
        fog.color,
        Color::srgb_u8(65, 90, 96),
        shadow * (0.84 - 0.36 * dark),
    );
    sun.color = mix_color(sun.color, Color::srgb_u8(175, 203, 196), shadow * 0.76);
    sun.illuminance *= 1. - 0.44 * shadow;
    ambient.brightness *= 1. + 0.21 * interior;
    // A constant extinction per metre separates successive courses even
    // at walking distances while keeping a silhouette on the far ridge.
    fog.falloff = FogFalloff::Exponential {
        density: air.density(l.haze, camera.translation.y, clearance, interior),
    };
    let (light, tr) = &mut *lamp;
    tr.translation = g.eye + v(0.14, -0.26, 0.);
    light.intensity = l.lantern_lumens * dark;
    state.observe_lifts(&g.view);
    for (mut bulb, gate) in &mut porch {
        if let Some(GateLamp(i)) = gate {
            let drive = state.drive[*i];
            bulb.color = mix_color(
                Color::srgb_u8(255, 171, 90),
                Color::srgb_u8(255, 100, 48),
                (-drive).max(0.),
            );
            bulb.intensity = 265000. * (dark + amber * 0.76) + 215000. * drive.abs();
        } else {
            bulb.intensity = 83000. * (dark + amber * 0.4);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn spray_does_not_follow_the_player_onto_the_hills() {
        assert_eq!(spray(p(0., 21.)), 1.);
        for pos in [p(-14., 21.), p(14., 21.), p(0., 8.), p(0., 56.)] {
            assert_eq!(spray(pos), 0.);
        }
    }

    #[test]
    fn survey_shade_blends_at_the_mouth_and_across_the_gate_axis() {
        use valley::grid::{EAST, NORTH, ROWS, SOUTH, SPAN, WEST, WIDTH};
        for &seed in wire::worlds::installed() {
            let gate = valley::gates(seed)[0];
            assert_eq!(enclosure(seed, harbor::berth(seed)), 0.);
            let a = gate.offset(p(WEST, SOUTH)).0;
            let b = gate.offset(p(EAST, NORTH)).0;
            let shade = |distance| enclosure(seed, gate.along(distance));
            assert_eq!(shade(a.min(b) - 18.), 0.);
            assert_eq!(shade(a.max(b) + 18.), 0.);
            assert!(shade(0.) > 0.5, "unshaded gate on {seed}");
            let bays = if gate.outward.x == 0. { ROWS } else { WIDTH };
            for bay in 0..=bays {
                let m = a.min(b) + bay as f32 * SPAN;
                let jump = (shade(m - 0.01) - shade(m + 0.01)).abs();
                assert!(jump < 0.01, "seed {seed}, {m} m from gate");
            }
        }
    }

    #[test]
    fn glass_warms_at_dusk_and_stays_lit_through_the_night() {
        assert_eq!(beacon_emission(0., 0.), LinearRgba::BLACK);
        let dusk = beacon_emission(1., 0.);
        assert!(dusk.red > dusk.green && dusk.green > dusk.blue && dusk.blue > 0.);
        assert_eq!(dusk, beacon_emission(0.5, 0.5));
        assert_eq!(dusk, beacon_emission(0., 1.));
    }
}

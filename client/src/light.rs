//! One owner for the look in both play and capture. Bad edits leave the last good values active.
use super::*;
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
    next: f32,
    source: String,
    previous: Option<(u64, valley::Lifts)>,
    drive: [f32; valley::PORTALS.len()],
}
impl Default for Lighting {
    fn default() -> Self {
        Self {
            look: serde_json::from_str(include_str!("../look.json")).unwrap(),
            next: 0.,
            source: String::new(),
            previous: None,
            drive: [0.; valley::PORTALS.len()],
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
pub fn update(
    g: Res<Game>,
    time: Res<Time>,
    mut state: ResMut<Lighting>,
    mut sun: Single<&mut DirectionalLight>,
    mut porch: Query<(&mut PointLight, Option<&GateLamp>), Without<Lantern>>,
    mut lamp: Single<(&mut PointLight, &mut Transform), With<Lantern>>,
    mut ambient: ResMut<AmbientLight>,
    mut sky: ResMut<ClearColor>,
    mut fog: Single<&mut DistanceFog>,
    mut materials: ResMut<Assets<Surface>>,
    assets: Res<AssetServer>,
    mut modified: Local<[Option<std::time::SystemTime>; 3]>,
) {
    let t = time.elapsed_secs();
    if t >= state.next {
        state.next = t + 0.5;
        for (stamp, shader) in modified
            .iter_mut()
            .zip(["gouache.wgsl", "sky.wgsl", "wind.wgsl"])
        {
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
    for (_, surface) in materials.iter_mut() {
        surface.extension.world_seconds = clock;
        surface.extension.front = super::sky::front(clock);
    }
    let l = &state.look;
    let clock = g.view.clock as f32;
    let smooth = |v: f32| {
        let x = v.clamp(0., 1.);
        x * x * (3. - 2. * x)
    };
    let dusk = smooth((clock - DUSK as f32 + 1800.) / 1800.);
    let dark = smooth((clock - DUSK as f32) / ((NIGHT - DUSK) as f32))
        * (1. - smooth((clock - DAY as f32 + 1200.) / 1200.));
    let amber = dusk * (1. - dark) * (1. - smooth((clock - DAY as f32 + 1800.) / 1800.));
    let rgb = |a: [u8; 3]| Srgba::rgb_u8(a[0], a[1], a[2]);
    let blend = |a, b, c| Color::from(rgb(a).mix(&rgb(b), amber).mix(&rgb(c), dark));
    sun.color = blend([255, 228, 182], [255, 139, 71], [150, 177, 255]);
    sun.illuminance = l.sun_lux * (1. - 0.62 * amber - 0.934 * dark);
    ambient.color = blend([177, 201, 255], [186, 155, 231], [130, 154, 227]);
    ambient.brightness = l.sky_fill * (1. - 0.45 * amber - 0.78 * dark);
    sky.0 = blend([126, 201, 230], [253, 168, 123], [32, 45, 80]);
    fog.color = blend([172, 204, 219], [229, 167, 149], [50, 62, 99]);
    let eye = p(g.eye.x, -g.eye.z);
    let depth = valley::depth(eye);
    let within = smooth((118. - eye.x.abs()) / 28.);
    let shadow = within * smooth((depth + 14.) / 19.);
    let interior = within * smooth((depth - 2.) / 11.);
    let mix_color =
        |a: Color, b: Color, amount: f32| Color::from(a.to_srgba().mix(&b.to_srgba(), amount));
    fog.color = mix_color(
        fog.color,
        Color::srgb_u8(65, 90, 96),
        shadow * (0.84 - 0.36 * dark),
    );
    sun.color = mix_color(sun.color, Color::srgb_u8(175, 203, 196), shadow * 0.76);
    sun.illuminance *= 1. - 0.44 * shadow;
    ambient.brightness *= 1. + 0.21 * interior;
    fog.falloff = FogFalloff::ExponentialSquared {
        density: if g.mode == "photo-basin" {
            0.00051
        } else {
            l.haze * 0.82 + dark * 0.011 + interior * (0.006 + 0.013 * smooth((eye.z + 40.) / 55.))
        },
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

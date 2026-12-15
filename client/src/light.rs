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
}
impl Default for Lighting {
    fn default() -> Self {
        Self {
            look: serde_json::from_str(include_str!("../look.json")).unwrap(),
            next: 0.,
            source: String::new(),
        }
    }
}
pub fn update(
    g: Res<Game>,
    time: Res<Time>,
    mut state: ResMut<Lighting>,
    mut sun: Single<&mut DirectionalLight>,
    mut porch: Query<&mut PointLight, Without<Lantern>>,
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
    let within = smooth((156. - g.eye.x.abs()) / 40.) * smooth((80. + g.eye.z) / 22.);
    let shadow = within * smooth((-g.eye.z + 6.) / 19.);
    let interior = within * smooth((-g.eye.z - 5.) / 11.);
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
        density: l.haze + dark * 0.011 + interior * 0.025,
    };
    let (light, tr) = &mut *lamp;
    tr.translation = g.eye + v(0.14, -0.26, 0.);
    light.intensity = l.lantern_lumens * dark;
    for mut bulb in &mut porch {
        bulb.intensity = 83000. * (dark + amber * 0.4);
    }
}

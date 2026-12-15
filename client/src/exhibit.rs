//! Small, non-colliding hanging pieces. Builds use the checked-in GLB, never Blender.
use super::*;
use std::path::{Path, PathBuf};

#[derive(serde::Deserialize)]
struct Hanging {
    // Metres along the rail, above the deck and out from the rail.
    // The measured height in the manifest lets the offline tool check
    // clearance. The actual batten supplies the full pivot in play.
    placements: Vec<[f32; 3]>,
    motion: String,
    #[cfg(test)]
    size_m: [f32; 3],
}
#[derive(Component)]
pub(super) struct Cloth {
    along: f32,
    wind: bool,
}

impl Cloth {
    fn pose(&self, seed: u64, seconds: f32) -> Transform {
        let pivot = crate::craft::line(seed, self.along);
        let span = wire::inlet::site(seed).across;
        let q = p(pivot.x, pivot.z);
        let yaw = span.z.atan2(span.x);
        let mut pose =
            Transform::from_translation(at(q, pivot.y)).with_rotation(Quat::from_rotation_y(yaw));
        if self.wind {
            // The lower flax trails the same front the trees see. Only wind
            // crossing the line can lift it. Rotating about the batten keeps
            // both corners fixed, even when the bridge runs north to south.
            let normal = p(-span.z, span.x);
            let cross = normal.dot(p(0.78, -0.38).unit());
            let now = gust(q, seconds);
            let lag = gust(q, seconds - 0.22);
            let angle = cross * (0.14 + 0.11 * now + 0.12 * lag);
            pose.rotation *= Quat::from_rotation_x(angle);
        }
        pose
    }
}

fn folders(parent: &Path) -> std::io::Result<Vec<PathBuf>> {
    let mut dirs = vec![];
    for entry in parent.read_dir()? {
        let path = entry?.path();
        if path.is_dir() {
            dirs.push(path)
        }
    }
    dirs.sort();
    Ok(dirs)
}

fn catalogue() -> bevy::prelude::Result<Vec<(PathBuf, Hanging)>> {
    let mut entries = Vec::new();
    let root = Path::new("client/assets");
    for ns in folders(&root.join("packs"))? {
        for dir in folders(&ns)? {
            let meta = dir.join("asset.json");
            if !meta.exists() {
                continue;
            }
            let asset: Hanging = serde_json::from_slice(&std::fs::read(&meta)?).map_err(|e| {
                std::io::Error::other(format!("{}: {e}. Run python3 tools/art.py", meta.display()))
            })?;
            let path = dir.strip_prefix(root).unwrap().join("model.glb");
            entries.push((path, asset));
        }
    }
    Ok(entries)
}

pub(super) fn hang(
    g: Res<Game>,
    mut commands: Commands,
    assets: Res<AssetServer>,
) -> bevy::prelude::Result {
    for (path, asset) in catalogue()? {
        let mesh = assets.load(
            GltfAssetLabel::Primitive {
                mesh: 0,
                primitive: 0,
            }
            .from_asset(path.clone()),
        );
        let mat: Handle<StandardMaterial> = assets.load(
            GltfAssetLabel::Material {
                index: 0,
                is_scale_inverted: false,
            }
            .from_asset(path),
        );
        for [along, _, _] in asset.placements {
            let binding = Cloth {
                along,
                wind: asset.motion == "wind",
            };
            commands.spawn((
                Mesh3d(mesh.clone()),
                MeshMaterial3d(mat.clone()),
                binding.pose(g.map.seed, g.view.tick as f32 / HZ as f32),
                binding,
            ));
        }
    }
    Ok(())
}
pub(super) fn wind(g: Res<Game>, mut cloth: Query<(&Cloth, &mut Transform)>) {
    let tick = g.view.tick as f32 / HZ as f32;
    for (binding, mut tr) in &mut cloth {
        // Cloth survives a district rebuild. Rebind even stationary hangings
        // when the next voyage brings the crew to another bridge.
        let next = binding.pose(g.map.seed, tick);
        if *tr != next {
            *tr = next;
        }
    }
}

#[test]
fn the_banners_stay_on_their_battens_and_clear_the_bridge_in_gusts() {
    let pack: Hanging =
        serde_json::from_str(include_str!("../assets/packs/brook/flight/asset.json")).unwrap();
    let [width, length, depth] = pack.size_m;
    assert_eq!(pack.placements.len(), crate::craft::BATTENS.len());
    assert!(width <= 1.08);
    // Include the importer's dimensional tolerance. No swing about the
    // crossbar can drop a corner farther than this radius.
    let reach = (length + 0.035).hypot(depth + 0.035);
    for &seed in wire::worlds::installed() {
        let rail = wire::terrain::town::rails(seed)[0].center;
        let deck = wire::terrain::town::bridge(seed).top;
        let span = wire::inlet::site(seed).across;
        for &[along, above, offset] in &pack.placements {
            assert!(crate::craft::BATTENS.contains(&along));
            assert_eq!(offset, 0.);
            assert!(
                above - reach >= 2.15,
                "insufficient clearance under the hem"
            );
            let cloth = Cloth { along, wind: true };
            for t in [0., 0.5, 1.3, 3., 17.1] {
                let pose = cloth.pose(seed, t);
                for x in [-0.5 * width, 0.5 * width] {
                    let target = at(rail + span * (along + x), deck + above);
                    assert!(
                        pose.transform_point(X * x).distance(target) < 0.001,
                        "world {seed} hanging at {along} missed the batten"
                    );
                }
            }
        }
    }
}

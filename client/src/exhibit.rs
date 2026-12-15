//! Small, non-colliding hanging pieces. Builds use the checked-in GLB, never Blender.
use super::*;
#[cfg(not(target_arch = "wasm32"))]
use std::path::Path;
use std::path::PathBuf;

#[derive(serde::Deserialize)]
struct Hanging {
    placements: Vec<[f32; 3]>,
    motion: String,
}
#[derive(Component)]
pub(super) struct Cloth(f32);

#[cfg(not(target_arch = "wasm32"))]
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

#[cfg(not(target_arch = "wasm32"))]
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

#[cfg(target_arch = "wasm32")]
fn catalogue() -> bevy::prelude::Result<Vec<(PathBuf, Hanging)>> {
    use wasm_bindgen::prelude::*;
    #[wasm_bindgen]
    extern "C" {
        #[wasm_bindgen(js_namespace = window, js_name = labHanging)]
        fn catalogue_json() -> String;
    }
    Ok(serde_json::from_str(&catalogue_json())?)
}

pub(super) fn hang(mut commands: Commands, assets: Res<AssetServer>) -> bevy::prelude::Result {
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
        for [x, y, z] in asset.placements {
            let mut entity = commands.spawn((
                Mesh3d(mesh.clone()),
                MeshMaterial3d(mat.clone()),
                Transform::from_xyz(x, y, -z - VILLAGE_Z),
            ));
            if asset.motion == "wind" {
                entity.insert(Cloth(x * 0.95));
            }
        }
    }
    Ok(())
}
pub(super) fn wind(g: Res<Game>, mut cloth: Query<(&Cloth, &mut Transform)>) {
    let tick = g.view.tick as f32 / HZ as f32;
    for (&Cloth(phase), mut tr) in &mut cloth {
        let gust = gust(p(tr.translation.x, -tr.translation.z), tick);
        let lag = (tick * 2.1 + phase).sin();
        tr.rotation = Quat::from_rotation_x(0.055 + 0.09 * gust + 0.045 * lag)
            * Quat::from_rotation_y(0.035 * lag);
    }
}

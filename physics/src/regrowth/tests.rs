use super::*;
use crate::World;
use wire::Layout;

fn summit(seed: u64) -> Point<f32> {
    // Project an independently surveyed vertex with the handedness used by
    // the artist. A reversed yaw will miss this contact on asymmetric forms.
    bank::all(seed)
        .iter()
        .filter(|i| i.model >= ROCK)
        .map(|i| {
            let &[x, y, z] = bank::collision(i.model)
                .points
                .iter()
                .max_by(|a, b| a[1].total_cmp(&b[1]))
                .unwrap();
            let (s, c) = i.yaw.sin_cos();
            point![
                i.pos.x + i.scale * (c * x - s * z),
                i.base + i.scale * y,
                i.pos.z + i.scale * (s * x + c * z),
            ]
        })
        // The survey deliberately beds wall courses into standing rock.
        // The drop must meet exposed stone, not a higher masonry course.
        .filter(|q| {
            let at = p(q.x, q.z);
            nearby(at)
                .flat_map(|cell| wire::valley::local_walls(seed, cell))
                .all(|w| w.top < q.y || !w.contains(at, 0.31))
        })
        .max_by(|a, b| {
            let extent = |q: &Point<f32>| q.y - region::height(seed, q.x, q.z);
            extent(a).total_cmp(&extent(b))
        })
        .expect("island needs an exposed outcrop")
}

fn crossing(seed: u64) {
    let map = Layout {
        seed,
        plate: p(0., 34.),
        half_plate: 1.18,
        barrel: p(4., 32.),
        den: p(8., 37.),
        prize: p(1., 48.),
        ..Layout::default()
    };
    let peak = summit(seed);
    let place = |world: &mut World| {
        world.place(0, p(peak.x, peak.z), true);
        world.bodies[world.ids[0]].set_translation(peak.coords + Vector::y() * 0.91, true);
    };
    let mut a = World::new(&map, 0., 0.);
    place(&mut a);
    let foot = a.bodies[a.ids[0]].colliders()[0];
    assert!(
        (0..15).any(|_| {
            a.step(36., 46);
            a.narrow.contact_pairs_with(foot).any(|pair| {
                pair.has_any_active_contact
                    && pair.total_impulse_magnitude() > 0.
                    && [pair.collider1, pair.collider2]
                        .into_iter()
                        .any(|h| a.shapes[h].shape().as_trimesh().is_some())
            })
        }),
        "no contact on page {seed} at {peak:?}"
    );

    let raw = bincode::serialize(&a).unwrap();
    let save = a.pack_terrain(raw.clone());
    assert!(save.len() + 20_000 < raw.len());
    let expanded = World::unpack_terrain(&save).unwrap();
    assert!(raw == expanded.as_ref());
    let mut b: World = bincode::deserialize(&expanded).unwrap();
    b.resume(seed);
    for tick in 0..24 {
        for world in [&mut a, &mut b] {
            if tick == 10 {
                world.place(0, map.plate, true);
            }
            if tick == 16 {
                place(world);
            }
            world.drive(0, p(0.56, 1.3));
            world.step(36., 46);
        }
        if matches!(tick, 0 | 9 | 10 | 16 | 23) {
            let archive = |w: &World| w.pack_terrain(bincode::serialize(w).unwrap());
            assert!(
                archive(&a) == archive(&b),
                "page {seed} diverged on step {tick}"
            );
        }
    }
}

#[test]
fn restoring_a_rock_contact_does_not_reset_the_solver() {
    crossing(0);
}

#[test]
fn only_timber_and_stone_have_load_bearing_shapes() {
    let shapes = prepare();
    for i in bank::all(0) {
        let form = shapes[slot(i)].as_ref();
        match i.model {
            bank::FERN | bank::SHRUB => assert!(form.is_none()),
            TREE => {
                let trunk = form.unwrap().as_cylinder().unwrap();
                assert_eq!(trunk.radius, i.solid_radius());
                assert!(trunk.radius > 0. && trunk.radius < i.height());
                let center = pose(i).translation.y;
                assert!(center - trunk.half_height < i.base);
                assert!((center + trunk.half_height - i.base - TRUNK * i.scale).abs() < 1e-5);
            }
            _ => {
                let mesh = form.unwrap().as_trimesh().unwrap();
                assert_eq!(mesh.indices().len(), bank::collision(i.model).faces.len());
            }
        }
    }
}

#[test]
#[ignore = "all shipped rocks, including adjacent tile contacts"]
fn outcrop_contacts() {
    for &seed in wire::worlds::installed() {
        for i in bank::all(seed).iter().filter(|i| i.model >= ROCK) {
            let owner = region::key(i.pos);
            let (s, c) = i.yaw.sin_cos();
            for &[x, _, z] in &bank::collision(i.model).points {
                assert!(
                    x.hypot(z) * i.scale <= 15.,
                    "page {seed} exceeds the streamed halo"
                );
                let edge = i.pos + p(c * x - s * z, s * x + c * z) * i.scale;
                assert!(nearby(edge).any(|j| j == owner));
            }
        }
        crossing(seed);
    }
}

#[test]
fn incomplete_or_foreign_geometry_cannot_be_restored() {
    assert!(World::unpack_terrain(b"LROCK001").is_err());
    assert!(World::unpack_terrain(b"LROCK001\xff\xff").is_err());
    let legacy = b"previous voyage";
    assert_eq!(World::unpack_terrain(legacy).unwrap().as_ref(), legacy);
}

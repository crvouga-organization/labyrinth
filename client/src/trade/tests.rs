use super::*;

#[test]
fn a_checkpoint_is_quiet_and_each_sale_has_one_onset() {
    let mut sales = Sales::default();
    assert!(sales.update(812, 3));
    assert_eq!(sales.age(812), None);
    assert!(sales.update(813, 2));
    assert_eq!(sales.age(813), Some(0.));
    assert!(!sales.update(813, 2));
    assert!(sales.update(816, 2));
    assert_eq!(sales.age(816), Some(0.1));
    assert!(sales.update(867, 2));
    assert_eq!(sales.age(867), None);
    assert!(sales.update(868, 0));
    assert!(sales.update(790, 4));
    assert_eq!(sales.age(790), None);
    assert!(goods::payment(0.).is_some() && goods::payment(0.21).is_none());
    assert!(goods::falling(PAYMENT_SECONDS).distance(goods::IMPACT) < 1e-6);
    assert!(goods::payment(PAYMENT_SECONDS).is_none());
    assert!(on_watch(0) && on_watch(DUSK - 1) && !on_watch(NIGHT));
}

#[test]
fn payment_sounds_follow_the_display_at_the_tick_of_contact() {
    for &seed in worlds::installed() {
        let station = Station::new(seed);
        let mut movement = 0_f32;
        let (origin, height) = payment_slot(seed, 0);
        for tick in (0..240).step_by(7) {
            let deck = station.water.as_ref().map_or(Transform::IDENTITY, |water| {
                water.pose(tick as f32 / HZ as f32)
            });
            let visible = (deck * station.seller * station.rack)
                .transform_point(goods::falling(PAYMENT_SECONDS));
            let (point, y) = payment_slot(seed, tick);
            assert!(at(point, y).distance(visible) < 0.001);
            movement = movement.max(point.dist(origin).hypot(y - height));
        }
        assert_eq!(movement > 0.001, station.port.hull.is_some());
    }
}

fn triangles(paint: &Paint) -> usize {
    assert_eq!(paint.points.len(), paint.colors.len());
    assert_eq!(paint.points.len(), paint.normals.len());
    assert!(paint.indices.iter().all(|&i| (i as usize) < paint.len()));
    assert!(paint.points.iter().flatten().all(|v| v.is_finite()));
    assert!(paint.normals.iter().all(|&n| Vec3::from(n).is_normalized()));
    paint.indices.len() / 3
}

#[test]
fn the_display_fits_between_every_seller_and_customer() {
    let mut worst = 0;
    for &seed in worlds::installed() {
        let station = Station::new(seed);
        let port = station.port;
        let palette = biome::island(seed).palette();
        let parcel = goods::parcel(port, palette);
        let rack = goods::rack(&station, palette);
        let mut cost = triangles(&rack)
            + triangles(&goods::coin())
            + triangles(&parcel) * usize::from(port.provisions);
        for i in 0..port.provisions as u8 {
            let slot = goods::slot(i);
            for &vertex in &parcel.points {
                let q = slot.transform_point(Vec3::from(vertex));
                assert!(q.x > -0.43 && q.x < 0.25 && q.z.abs() < 0.19);
                assert!(q.y >= -0.001 && q.y < 0.31);
            }
        }
        let mut deck = Transform::IDENTITY;
        let hand = at(port.stand, port::floor(seed, port.stand) + 0.8);
        let slot = station.seller * station.rack * goods::payment(0.17).unwrap();
        if let Some(hull) = port.hull {
            let side = station.seller.translation.x.signum();
            let boat = skiff::build(hull, side, palette, port.ledger.exposure);
            cost += triangles(&boat)
                + triangles(&skiff::lid(side, palette))
                + 2 * triangles(&skiff::line());
            deck = Transform::from_translation(at(hull.center, hull.top));
            for dt in 0..64 {
                let motion = station.water.as_ref().unwrap().pose(dt as f32 * 0.17);
                let reach = (motion * slot).translation.distance(hand);
                assert!(reach < harbor::REACH, "payment slot {seed} {reach}");
                for &vertex in &boat.points {
                    let q = motion.transform_point(Vec3::from(vertex)) - deck.translation;
                    assert!(
                        q.x.abs() < hull.half.x && q.z.abs() < hull.half.z,
                        "skiff {seed} {q:?}"
                    );
                    assert!(q.y + hull.top > harbor::SEA - 0.50);
                }
            }
        }
        let seller = deck * station.seller;
        assert!(p(seller.translation.x, -seller.translation.z).dist(port.point) < 0.001);
        assert!((deck * slot).translation.distance(hand) < harbor::REACH);
        let table = seller * station.rack;
        let local = table.rotation.inverse() * (hand - table.translation);
        let half = if let Some(counter) = port.counter() {
            assert!(p(table.translation.x, -table.translation.z).dist(counter.center) < 0.001);
            for &[x, _, z] in &rack.points {
                assert!(x.abs() <= counter.half.x + 0.001 && z.abs() <= counter.half.z + 0.001);
            }
            counter.half
        } else {
            p(0.487, 0.228)
        };
        let gap = v(local.x.abs() - half.x, 0., local.z.abs() - half.z);
        assert!(gap.max(Vec3::ZERO).length() >= 0.35);
        worst = worst.max(cost);
    }
    println!("trade furnishings and all parcels, worst {worst} triangles");
    assert!(worst <= 12_000);
}

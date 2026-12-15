use super::*;

#[test]
fn one_departure_keeps_the_shell_and_clears_only_the_catch() {
    let seed = wire::worlds::installed()[0];
    let port = *commerce::site(seed);
    let island = biome::island(seed);
    let plot = lanes::dwelling(seed, 0).plot;
    let district = build(seed).unwrap();
    let house = &district.houses[plot];
    let tenant = town::household(seed, plot);
    let data = bank().unwrap();
    let kit = kit::Kit::read(&data).unwrap();
    let finish = Finish::new(house, island.palette(), island.shares);
    // Same tenancy, grade, rain, shortfalls and even the same fitted
    // frontage. Intervene only on departure after the final season.
    let state = |abandoned| Care::new(house, island, &commerce::Port { abandoned, ..port }, tenant);
    let open = state(false);
    let closed = state(true);
    assert!(open.loss < closed.loss);
    assert!(std::mem::size_of::<Care>() <= 36);
    for trade in kit::TRADES {
        for style in 0..kit::STYLES {
            for far in [false, true] {
                let faces = || {
                    if far {
                        kit.distant(trade, style)
                    } else {
                        kit.faces(trade, style)
                    }
                };
                let shell = |care| {
                    let mut b = Paint::default();
                    paint_shell(&mut b, house, faces(), finish, care, None);
                    b
                };
                let working = shell(open);
                let empty = shell(closed);
                let limit = if far {
                    kit::DISTANT_LIMIT
                } else {
                    kit::TRIANGLE_LIMIT
                };
                assert!(working.indices.len() <= 3 * limit);
                let mut retained = Vec::new();
                let mut removed = 0;
                for cut in faces() {
                    let Some(f) = house.fit.place(cut) else {
                        continue;
                    };
                    if cut.control & kit::MATERIAL == CATCH {
                        removed += 3 * (f.len() - 2);
                        // The restored face has exactly the legacy behavior.
                        let plain = open.stock(cut).unwrap();
                        assert_eq!(plain.control & kit::MATERIAL, 0);
                        assert_eq!(closed.stock(plain).unwrap().points, plain.points);
                    } else {
                        for &[x, y, z] in &f.points[..f.len()] {
                            retained.push([x, y, -z]);
                        }
                    }
                }
                assert_eq!(empty.points, retained);
                assert_eq!(working.indices.len(), empty.indices.len() + removed);
                assert_ne!(working.colors, empty.colors);
                for b in [working, empty] {
                    assert!(b.detail.iter().all(|v| v[0].floor() as u8 != CATCH));
                    assert!(b.detail.iter().any(|v| v[0].fract() > 0. && v[1] > 0.));
                }
            }
        }
    }
}

#[test]
fn individual_vacancies_are_independent_of_the_port_and_the_sellers_berth() {
    let mut counts = [0; 3];
    for &seed in wire::worlds::installed() {
        let port = commerce::site(seed);
        for plot in 0..town::plots(seed).len() {
            let tenant = town::household(seed, plot).unwrap();
            let (empty, loss) = Care::tenancy(port, Some(tenant));
            assert_eq!(empty, port.abandoned || tenant.residents == 0);
            counts[if port.abandoned {
                2
            } else {
                usize::from(empty)
            }] += 1;
            if tenant.vacant_for > 0 {
                assert!(loss > 0.75);
            }
        }
    }
    eprintln!("working, individual vacancies, departed port {counts:?}");
    assert!(counts[0] > 0 && counts[1] > 0);
}

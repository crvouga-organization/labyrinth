//! Match the twelve active residents to adults at occupied addresses.
//! The latest trade can differ from the original use of the building.
use super::*;
use town::Trade;

fn assign(seed: u64, homes: &[Household]) -> [u8; HOUSEHOLDS] {
    use Trade::*;
    // Body and wardrobe indices persist across saves. Fill the specialist
    // roles before the general porters and visitors take a remaining place.
    let mut ids = [0; HOUSEHOLDS];
    let mut count = vec![0; homes.len()];
    for (id, skill) in [
        (3, Mill),
        (11, Inn),
        (1, Market),
        (0, Garden),
        (4, Fish),
        (10, Grain),
        (8, Market),
        (9, Fish),
        (2, Inn),
        (7, Inn),
        (5, Market),
        (6, Garden),
    ] {
        let (plot, _) = homes
            .iter()
            .enumerate()
            .filter(|(i, h)| count[*i] < h.adults())
            .min_by_key(|(i, h)| {
                // Prefer independent households. When a skill has several
                // openings, a busy address close to its work wins out.
                let walk = u64::from(h.work_m) * 100 / (1 + u64::from(h.trips));
                (
                    count[*i],
                    h.work != skill,
                    walk,
                    stream(seed ^ id as u64, *i as u64),
                )
            })
            .unwrap_or_else(|| panic!("not enough occupied homes or adults for {seed}"));
        ids[id] = u8::try_from(plot).unwrap();
        count[plot] += 1;
    }
    ids
}

#[test]
fn closed_addresses_are_skipped_and_an_adult_cannot_be_assigned_twice() {
    let mut homes = [Household {
        work: Trade::Grain,
        workplace: p(1., 0.),
        work_m: 1,
        income: 2,
        shortfall: 0,
        residents: 2,
        stores: 2,
        trips: 1,
        founded: 1,
        vacant_for: 0,
    }; 7];
    homes[0].work = Trade::Mill;
    homes[1].work = Trade::Inn;
    homes[2].work = Trade::Fish;
    homes[3].work = Trade::Market;
    homes[4].work = Trade::Garden;
    let first = assign(7, &homes);
    assert_eq!(first[3], 0);
    assert_eq!(first[11], 1);
    assert!(first.contains(&5));
    homes[5].residents = 0;
    let after = assign(7, &homes);
    assert!(!after.contains(&5));
    for (lot, home) in homes.iter().enumerate() {
        assert_eq!(
            after.iter().filter(|&&id| usize::from(id) == lot).count(),
            usize::from(home.adults())
        );
    }
}

pub(super) fn allocate(
    seed: u64,
    area: Grid,
    doors: &[(usize, usize)],
    homes: &[Household],
    destinations: &mut [usize; GOALS],
    clear: impl Fn(usize) -> bool,
) -> [u8; HOUSEHOLDS] {
    let door = |i: usize| area.position(doors[i].1);
    let ids = assign(seed, homes);
    let active = |trade| {
        homes
            .iter()
            .enumerate()
            .filter(|(_, h)| h.adults() > 0 && h.work == trade)
            .max_by_key(|(_, h)| h.trips)
    };
    for (trade, goal) in [(Trade::Mill, MILL), (Trade::Inn, INN)] {
        let (index, _) = active(trade).expect("missing occupied mill or inn");
        destinations[goal] = doors[index].1;
    }
    // There is one shared kitchen plot in the live inventory. Use the
    // busiest occupied household's actual garden frontage when available.
    if let Some((_, h)) = active(Trade::Garden) {
        destinations[GARDEN] = nearest(area, h.workplace, &clear);
    }
    for (id, &lot) in ids.iter().enumerate() {
        let plot = usize::from(lot);
        let taken = &destinations[HOMES..HOMES + id];
        let fits = |i: usize| {
            taken
                .iter()
                .all(|&j| area.position(i).dist(area.position(j)) >= 0.69)
        };
        let mut home = doors[plot].1;
        if !fits(home) {
            // Two adult workers can share an address. Their feet must
            // occupy different parts of its front yard.
            home = nearest(area, door(plot), |i| clear(i) && fits(i));
            assert!(
                area.position(home).dist(terrain::door(seed, plot)) <= 1.5,
                "no space outside door {plot} on {seed}"
            );
        }
        destinations[HOMES + id] = home;
    }
    ids
}

#[test]
fn sharing_a_house_keeps_both_workers_on_connected_dry_ground() {
    // Six working pairs occupy six real houses in the surveyed town.
    // The remaining buildings stand vacant for this comparison.
    let seed = 7;
    let Settlement {
        area,
        grid,
        mut destinations,
        ..
    } = settlement(seed);
    let links = field(area, &grid, destinations[MARKET]);
    let clear = |i: usize| links[i] != BLOCKED;
    let doors: Vec<_> = (0..town::plots(seed).len())
        .map(|i| (i, nearest(area, town::door(seed, i), clear)))
        .collect();
    let jobs = [
        Trade::Mill,
        Trade::Inn,
        Trade::Market,
        Trade::Grain,
        Trade::Garden,
        Trade::Fish,
    ];
    let mut homes = vec![
        Household {
            founded: 1,
            vacant_for: 1,
            residents: 0,
            stores: 0,
            trips: 0,
            work: Trade::Market,
            workplace: town::stall(seed),
            work_m: 0,
            income: 0,
            shortfall: 0,
        };
        doors.len()
    ];
    for (h, work) in homes.iter_mut().zip(jobs) {
        h.residents = 2;
        h.vacant_for = 0;
        h.work = work;
        h.workplace = area.position(
            destinations[match work {
                Trade::Garden => GARDEN,
                Trade::Fish => QUAY,
                Trade::Grain => MILL,
                _ => MARKET,
            }],
        );
    }
    let ids = allocate(seed, area, &doors, &homes, &mut destinations, clear);
    for (i, &plot) in ids.iter().enumerate() {
        let slot = destinations[HOMES + i];
        assert!(clear(slot) && usize::from(plot) < jobs.len());
        let q = area.position(slot);
        assert!(q.dist(town::door(seed, usize::from(plot))) <= 1.5);
        assert!(
            destinations[HOMES..HOMES + i]
                .iter()
                .all(|&k| q.dist(area.position(k)) >= 0.69)
        );
    }
}

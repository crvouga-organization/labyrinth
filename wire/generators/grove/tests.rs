use super::*;
use std::collections::BTreeSet;
use wire::{basin::Soil, harbor};

fn site() -> SiteLight {
    SiteLight::new(
        5.,
        0.1,
        Soil {
            damp: 0.64,
            runoff: 0.1,
        },
        [1.; 8],
    )
}

// Replay each establishment with only the older survivors present.
// In the second history identical neighbours cast identical shadows but
// are too young to scatter seed. Vary light separately at each root.
fn verify_recruitment(stands: &Stands) -> usize {
    let mut sequence: Vec<_> = stands.values().flatten().copied().collect();
    sequence.sort_unstable_by_key(|t| (std::cmp::Reverse(t.years), t.id));
    let mut prior = Stands::new();
    let mut sterile = Stands::new();
    let mut recruits = 0;
    for stem in sequence {
        let actual = recruit(stem, &prior).expect("stem failed its own establishment history");
        assert_eq!((actual.species, actual.height), (stem.species, stem.height));
        if stem.years < 44 {
            assert!(
                recruit(stem, &sterile).is_none(),
                "seedless recruit at {:?}",
                stem.q
            );
            let mut shaded = stem;
            shaded.site.light = 0.;
            assert!(
                recruit(shaded, &prior).is_none(),
                "unlit recruit at {:?}",
                stem.q
            );
            recruits += 1;
        }
        let tile = region::key(stem.q);
        prior.entry(tile).or_default().push(stem);
        sterile
            .entry(tile)
            .or_default()
            .push(Plant { years: 4, ..stem });
    }
    assert!(recruits > 0, "no successful understory recruitment");
    recruits
}

fn tree(q: P, id: u64) -> Plant {
    Plant {
        q,
        id,
        tag: id as u8,
        years: 60,
        species: Species::Oak,
        site: site(),
        height: 13.,
    }
}

#[test]
fn an_open_woodland_still_needs_parents_for_the_next_cohort() {
    let survey = Survey::new(wire::worlds::id(0));
    let seedlings = microsites(&survey, MICROSITES + 1..=LAST_TAG);
    let mut empty = Stands::new();
    establish(&survey, &mut empty, &seedlings, None);
    assert!(empty.is_empty());

    // Same land, candidates, ages and exposure. Only the parents change.
    let mut colonists = microsites(&survey, 1..=MICROSITES);
    colonists.retain(|plant| plant.years >= 44);
    let mut stands = Stands::new();
    establish(&survey, &mut stands, &colonists, None);
    let initial = stands.clone();
    establish(&survey, &mut stands, &seedlings, None);
    for (cell, roots) in &initial {
        let facts = |t: &Plant| (t.q, t.height, t.id, t.species);
        assert!(
            roots
                .iter()
                .map(facts)
                .eq(stands[cell][..roots.len()].iter().map(facts))
        );
    }
    let mut added = 0;
    for stem in stands.values().flatten().filter(|t| t.tag > MICROSITES) {
        assert!(survey.land.forest(stem.q) > 0.8);
        assert!(near(&initial, stem.q).any(|parent| parent.q.dist(stem.q) <= 24.));
        assert!(near(&stands, stem.q).all(|t| t.id == stem.id || t.q.dist(stem.q) >= SPACING));
        added += 1;
    }
    assert!(added > 0 && stands.values().all(|tile| tile.len() <= TILE_LIMIT));
}

#[test]
fn runoff_feeds_the_bank_but_scours_the_channel() {
    let soil = |runoff| Soil { damp: 0.29, runoff };
    let bank = |flow| SiteLight::new(5., 0.1, soil(flow), [1.; 8]);
    let (dry, moist, channel) = (bank(0.), bank(0.39), bank(0.97));
    assert!(moist.water > dry.water && moist.fitness > dry.fitness);
    assert!(channel.fitness < dry.fitness);
    let wet = (0..1024)
        .filter(|&id| species(id, channel, None) == Species::Willow)
        .count();
    assert!(wet > 128);
    assert!((0..1024).all(|id| species(id, dry, None) != Species::Willow));
}

#[test]
fn grade_spray_shelter_and_light_change_survival_and_stature() {
    let sample = |h, grade, sky| {
        SiteLight::new(
            h,
            grade,
            Soil {
                damp: 0.58,
                runoff: 0.1,
            },
            sky,
        )
    };
    let open = sample(3., 0.1, [1.; 8]);
    let coast = sample(harbor::SEA + 0.53, 0.1, [1.; 8]);
    let steep = sample(3., 0.58, [1.; 8]);
    let dark = sample(3., 0.1, [0.25; 8]);
    let mut west = [1.; 8];
    west[3..5].fill(0.1);
    let lee = sample(harbor::SEA + 0.53, 0.1, west);
    assert!(coast.exposure > lee.exposure && coast.fitness < lee.fitness);
    let tall = |s: SiteLight| stature(Species::Oak, 46, s, s.light);
    assert!(tall(open) > tall(coast) && tall(open) > tall(steep) && tall(open) > tall(dark));
    assert!(tall(open) > stature(Species::Oak, 12, open, open.light));
}

#[test]
fn seed_rain_spacing_and_pruning_cross_the_same_seam() {
    let mother = tree(p(-0.2, -128.2), 1);
    let mut stands = Stands::new();
    let ids = 10..1034;
    let child = |id| Plant {
        years: 12,
        ..tree(p(5.1, -127.8), id)
    };
    assert!(ids.clone().all(|id| recruit(child(id), &stands).is_none()));
    let alone = crown(&mother, &stands);
    stands
        .entry(region::key(mother.q))
        .or_default()
        .push(mother);
    assert!(
        ids.clone()
            .filter(|&id| recruit(child(id), &stands).is_some())
            .count()
            > 80
    );
    let too_close = tree(p(4.09, -128.2), 17);
    assert!(recruit(too_close, &stands).is_none());
    let neighbour = tree(child(9).q, 9);
    stands
        .entry(region::key(neighbour.q))
        .or_default()
        .push(neighbour);
    let shaded = crown(&mother, &stands);
    assert!(shaded.light < alone.light && shaded.buds[0] < alone.buds[0]);
    assert_eq!(shaded.buds[4], alone.buds[4]);
}

#[test]
fn installed_worlds_repeat_without_crossing_the_water_or_the_road() {
    let ids = wire::worlds::installed();
    for i in 0..5 {
        let seed = ids[i * (ids.len() - 1) / 4];
        let survey = Survey::new(seed);
        let stands = grow(&survey);
        let repeat = grow(&Survey::new(seed));
        assert_eq!(stands.len(), repeat.len());
        let mut families = BTreeSet::new();
        let mut interior = 0;
        let mut recruits = 0;
        let mut count = 0;
        for (&cell, trees) in &stands {
            assert_eq!(trees.len(), repeat[&cell].len());
            for (tree, other) in trees.iter().zip(&repeat[&cell]) {
                let q = tree.q;
                assert_eq!((q, tree.height, tree.id), (other.q, other.height, other.id));
                assert_eq!(crown(tree, &stands), crown(other, &repeat));
                assert_eq!(region::key(q), cell);
                assert!((4.7..=19.).contains(&tree.height));
                assert!(near(&stands, q).all(|t| t.id == tree.id || t.q.dist(q) >= SPACING));
                assert!(region::height(seed, q.x, q.z) >= harbor::SEA + 0.48);
                assert_ne!(tree.tag, 0);
                {
                    assert!(
                        !reserved(survey.seed, survey.land, q),
                        "page {seed}: blocked at {q:?}"
                    );
                    let pad = tree.species.clearance(tree.height);
                    assert!(!valley::walls(seed).iter().any(|wall| wall.contains(q, pad)));
                    assert!(survey::road_distance(seed, q) >= 1.9 + pad);
                }
                count += 1;
                if tree.years < 44 {
                    recruits += 1;
                    assert!(
                        near(&stands, q).any(|t| t.years >= tree.years + 18 && t.q.dist(q) <= 24.)
                    );
                }
                families.insert(tree.species as u8);
                interior += usize::from(survey.land.forest(q) > 0.8);
            }
        }
        println!("seed {seed}: {count} stems, {recruits} recruits, {interior} in forest");
        assert_eq!(families.len(), 4);
        survey.check_density(interior);
        assert_eq!(recruits, verify_recruitment(&stands));
    }
}

#[test]
#[ignore = "full installed distribution study"]
fn stand_survey() {
    println!(
        "page,dry_m2,interior,stems,recruits,busiest,oak,willow,birch,pine,wet,light,height_m,fertile_m2"
    );
    for &seed in wire::worlds::installed() {
        let survey = Survey::new(seed);
        let stands = grow(&survey);
        let (usable, fertile) = survey.woodland();
        let mut interior = 0;
        let mut recruits = 0;
        let mut n = 0;
        let mut kinds = [0; 4];
        let (mut light, mut water, mut h) = (0., 0., 0.);
        for tree in stands.values().flatten() {
            interior += usize::from(survey.land.forest(tree.q) > 0.8);
            recruits += usize::from(tree.years < 44);
            kinds[tree.species as usize] += 1;
            let shape = crown(tree, &stands);
            light += shape.light;
            water += shape.water;
            h += tree.height;
            n += 1;
        }
        let [oak, willow, birch, pine] = kinds;
        survey.check_density(interior);
        assert_eq!(recruits, verify_recruitment(&stands));
        let busiest = stands.values().map(Vec::len).max().unwrap();
        println!(
            "{seed},{usable},{interior},{n},{recruits},{busiest},{oak},{willow},{birch},{pine},{:.3},{:.3},{:.3},{fertile:.0}",
            water / n as f32,
            light / n as f32,
            h / n as f32
        );
    }
}

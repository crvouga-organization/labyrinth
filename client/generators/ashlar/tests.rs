use super::*;
use std::collections::BTreeSet;

fn shape(c: &Corner) -> (i16, i16, u8, i16) {
    (c.0, c.1, c.2, c.3)
}

#[test]
fn reproducible_catalogue_and_worst_case_budget() {
    let panels = bank();
    validate(&panels);
    assert_eq!(panels, bank());
    let mut unique = BTreeSet::new();
    for (near, far) in &panels {
        assert!(unique.insert(far));
        assert!(tris(near) <= 208);
        assert_eq!(tris(far), 28);
    }
    assert_eq!(unique.len(), 128);
}

#[test]
fn ivy_begins_on_a_real_broken_joint_and_dry_stone_keeps_its_profile() {
    for (near, far) in bank() {
        let coping: BTreeSet<_> = near
            .iter()
            .filter(|face| face.3 == 0)
            .flat_map(|face| face.4.iter().map(shape))
            .collect();
        // Remove moisture. Only the hanging plant disappears. Every visible
        // distant lip still lands on the exact silhouette of the near run.
        let plant = near.iter().find(|face| face.3 != 0).unwrap();
        let root = shape(&plant.4[0]);
        assert!(root.2 == 255 && root.3 > 0 && root.1.abs() == 500);
        assert!(coping.contains(&root));
        assert!(
            far.iter()
                .flat_map(|f| f.4.iter())
                .any(|p| shape(p) == root)
        );
        for face in &far {
            assert_eq!(face.3, 0);
            for p in &face.4 {
                if p.2 != 0 {
                    assert!(coping.contains(&shape(p)));
                }
            }
        }
    }
}

#[test]
fn neither_flank_folds_on_thin_or_tall_runs() {
    // Fresh patterns beyond the index used by the release.
    for seed in [21933665386403538, 23944200959857431] {
        for class in 0..4 {
            for i in 0..32 {
                let (near, far) = treatment(class, stream(seed, i));
                for face in near.iter().chain(&far) {
                    check_fit(face, 2.55, 2.06, 10.95);
                    check_fit(face, 9.10, 1.36, 4.5);
                }
            }
        }
    }
}

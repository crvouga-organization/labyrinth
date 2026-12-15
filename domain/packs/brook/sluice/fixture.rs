use crate::{Rules, Scale, lift};

fn sluice() -> Scale {
    Rules::read(&[("sluice", include_str!("pack.json"))])
        .unwrap()
        .scale
}

#[test]
fn threshold_mass_opens_the_gate_in_46_ticks() {
    let scale = sluice();
    assert_eq!(scale.weight_kg, 58.);
    assert_eq!(scale.threshold_kg, 36.);
    assert_eq!(scale.half_m, 1.18);
    assert_eq!(scale.travel_ticks, 46);

    let (mut grace, mut gate) = (0, 0.);
    lift(scale, 35.9, false, &mut grace, &mut gate);
    assert_eq!((grace, gate), (0, 0.));
    for tick in 1..=scale.travel_ticks {
        lift(scale, 36., false, &mut grace, &mut gate);
        assert!((gate - tick as f32 / 46.).abs() < 1e-6);
    }
}

#[test]
fn release_starts_on_the_twelfth_unloaded_tick() {
    let scale = sluice();
    let (mut grace, mut gate) = (0, 0.);
    lift(scale, scale.weight_kg, false, &mut grace, &mut gate);
    assert_eq!(grace, 12);
    for _ in 1..12 {
        let previous = gate;
        lift(scale, 0., false, &mut grace, &mut gate);
        assert!(gate > previous);
    }
    let previous = gate;
    lift(scale, 0., false, &mut grace, &mut gate);
    assert_eq!(grace, 0);
    assert!(gate < previous);
    for _ in 0..scale.travel_ticks {
        lift(scale, 0., false, &mut grace, &mut gate);
    }
    assert_eq!(gate, 0.);
}

#[test]
fn latch_holds_the_gate_open_after_grace_expires() {
    let scale = sluice();
    let (mut grace, mut gate) = (0, 0.);
    for _ in 0..scale.travel_ticks {
        lift(scale, scale.weight_kg, false, &mut grace, &mut gate);
    }
    for _ in 0..scale.travel_ticks {
        lift(scale, 0., true, &mut grace, &mut gate);
        assert_eq!(gate, 1.);
    }
    assert_eq!(grace, 0);
}

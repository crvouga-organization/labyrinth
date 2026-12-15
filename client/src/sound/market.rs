//! The counter accepts payment even while unattended. A stock change
//! starts the visible drop. Only the sailor on watch answers it here.
//! Resident shopkeepers have their own observed jobs and mouths.
use super::{
    Ears, ResidentVoice, Stereo,
    residents::Speech,
    synth::{Hit, wave},
};
use crate::trade;
use wire::{HZ, Job, MAX, View, commerce};

#[derive(Default)]
pub(super) struct Counter {
    coins: [Hit; MAX],
    sailor: Speech,
}

impl Counter {
    pub(super) fn observe(&mut self, ears: &Ears, head: f32, view: &View, old: &View) {
        if view.crossing.stores > old.crossing.stores {
            *self = Self::default();
        }
        // Mixer replaces old with the first snapshot on join, rewind or
        // expedition change. Never replay stale payments after a gap.
        let dt = view.tick.saturating_sub(old.tick);
        let paid = (1..=u64::from(HZ)).contains(&dt) && view.crossing.stores < old.crossing.stores;
        if !paid && !self.sailor.hit.active() && !self.coins.iter().any(Hit::active) {
            return;
        }
        let seed = ears.map.seed;
        let (slot, y) = trade::payment_slot(seed, view.tick);
        let pan = ears.elevated(slot, 2.6, y - head);
        if paid && pan.0 + pan.1 > 0. {
            // Adjacent purchases can overlap while the first coin falls.
            // One observed drop per snapshot, just as on the rack.
            self.coins.rotate_right(1);
            self.coins[0].strike();
        }
        for coin in &mut self.coins {
            coin.pan.target = pan;
        }
        let port = commerce::site(seed);
        if let Some(deck) = port.hull.filter(|_| trade::on_watch(view.clock)) {
            let voice = &mut self.sailor;
            let pan = ears.elevated(port.point, 3.7, deck.top + 1.6 - head);
            voice.hit.pan.target = pan;
            if paid
                && pan.0 + pan.1 > 0.
                && let Some(reply) =
                    ResidentVoice::onset(trade::sailor(seed), Job::Tend, Job::Greet)
            {
                voice.start(reply, 0.);
            }
        } else {
            self.sailor = Speech::default();
        }
    }

    pub(super) fn foreground(&self) -> f32 {
        let contact = self
            .coins
            .iter()
            .map(|coin| coin.presence_after(trade::PAYMENT_SECONDS))
            .fold(0., f32::max);
        self.sailor.hit.presence().max(0.38 * contact)
    }

    pub(super) fn play(&mut self, out: &mut Stereo, low: f32, grit: f32) {
        self.sailor.play(out, low, grit);
        for coin in &mut self.coins {
            coin.play(out, trade::PAYMENT_SECONDS + 0.38, |age| {
                let t = age - trade::PAYMENT_SECONDS;
                if t < 0. {
                    return 0.;
                }
                // A small brass disc and the box it lands in. The edge
                // rebounds once before settling against the wooden bottom.
                let strike = |t: f32| {
                    let edge = 0.071 * wave(2410. * t) + 0.043 * wave(4057. * t);
                    let box_tap = 0.088 * wave(312. * t) + 0.15 * grit;
                    edge * (-23. * t).exp() + box_tap * (-76. * t).exp()
                };
                strike(t)
                    + if t > 0.046 {
                        0.38 * strike(t - 0.046)
                    } else {
                        0.
                    }
            });
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::sound::{Layout, Mixer, RATE};
    use wire::{NIGHT, p, worlds};

    #[test]
    fn payment_follows_the_slot_and_only_a_waking_sailor_answers() {
        let mut channels = [false; 3];
        for &seed in worlds::installed() {
            let port = commerce::site(seed);
            channels[port.channel as usize] = true;
            let map = Layout {
                seed,
                ..Layout::default()
            };
            let mut ears = Ears {
                map: &map,
                pos: port.stand,
                right: p(1., 0.),
                gate: 0.,
                doors: Default::default(),
                wickets: Default::default(),
                lock: Default::default(),
            };
            let mut old = View::default();
            old.crossing.stores = 2;
            let mut sold = old.clone();
            sold.tick += 1;
            let (slot, y) = trade::payment_slot(seed, sold.tick);
            let head = y + 0.85;
            let expected = ears.elevated(slot, 2.6, y - head);
            let mut counter = Counter::default();
            assert!(!sold.crossing.buy(0, port.price));
            counter.observe(&ears, head, &sold, &old);
            assert!(!counter.coins[0].active() && !counter.sailor.hit.active());
            old.crossing.purse[0] = port.price;
            sold.crossing = old.crossing;
            assert!(sold.crossing.buy(0, port.price));
            counter.observe(&ears, head, &sold, &sold);
            assert_eq!(counter.foreground(), 0.);
            counter.observe(&ears, head, &sold, &old);
            let gain = counter.coins[0].presence();
            assert!(gain > 0., "missed payment at {seed}");
            let Stereo(l, r) = counter.coins[0].pan.target;
            assert_eq!((l, r), (expected.0, expected.1));
            assert_eq!(counter.sailor.hit.active(), port.hull.is_some());
            counter.observe(&ears, head, &sold, &sold);
            assert_eq!(counter.coins.iter().filter(|c| c.active()).count(), 1);
            sold.clock = NIGHT;
            counter.observe(&ears, head, &sold, &sold);
            assert!(!counter.sailor.hit.active());
            let mut sleeping = Counter::default();
            sleeping.observe(&ears, head, &sold, &old);
            assert!(!sleeping.sailor.hit.active());
            assert_eq!(sleeping.coins[0].presence(), gain);
            ears.pos = slot + p(60., 0.);
            let mut far = Counter::default();
            sold.clock = 0;
            far.observe(&ears, head, &sold, &old);
            assert_eq!(far.foreground(), 0.);
        }
        assert!(channels.into_iter().all(|present| present));
    }

    #[test]
    fn a_falling_coin_is_silent_until_impact_and_rewind_cancels_it() {
        let map = Layout::default();
        let mut mixer = Mixer::default();
        let mut view = View {
            clock: NIGHT,
            tick: 900,
            ..Default::default()
        };
        let (slot, y) = trade::payment_slot(map.seed, view.tick);
        view.players[0].body.pos = slot - p(1., 0.);
        view.players[0].body.y = y - 0.8;
        view.crossing.stores = 2;
        mixer.update(&map, &view, 0, 0.);
        let original = view.clone();
        view.tick += 1;
        view.crossing.stores -= 1;
        mixer.update(&map, &view, 0, 0.);
        assert_eq!(mixer.synth.trade.foreground(), 0.);
        let mut energy = [0., 0.];
        for i in 1..=RATE {
            let mut out = Stereo::default();
            mixer.synth.trade.play(&mut out, 0., 0.);
            if (i as f32) < trade::PAYMENT_SECONDS * RATE as f32 {
                assert_eq!((out.0, out.1), (0., 0.));
            }
            if i == (trade::PAYMENT_SECONDS * RATE as f32).ceil() as usize {
                assert!(mixer.synth.trade.foreground() > 0.);
            }
            energy[0] += out.0 * out.0;
            energy[1] += out.1 * out.1;
        }
        assert!(energy[1] > energy[0] && energy[0] > 0.);
        mixer.update(&map, &view, 0, 0.);
        assert_eq!(mixer.synth.trade.foreground(), 0.);
        mixer.update(&map, &original, 0, 0.);
        mixer.update(&map, &view, 0, 0.);
        assert!(mixer.synth.trade.coins[0].active());
        mixer.update(&map, &original, 0, 0.);
        assert!(!mixer.synth.trade.coins[0].active());
    }
}

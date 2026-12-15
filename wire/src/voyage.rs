//! A voyage has one home ship, a two-way launch and one physical prize.
//! The room keeps the hold across landfalls. Full island IDs survive a
//! catalogue change. The last four mounts and the current cradle are visible.
use crate::{
    Actor, HZ, Life, MAX, P, View, flagship,
    harbor::{self, ARRIVAL, DECK, HALF},
    p,
};
use serde::{Deserialize, Serialize};

#[derive(Default, Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
pub struct Hold {
    count: u32,
    last: [u64; 5],
}

impl Hold {
    pub fn count(&self) -> u32 {
        self.count
    }
    pub fn recent(&self) -> impl Iterator<Item = u64> + '_ {
        self.last[self.last.len().saturating_sub(self.count as usize)..]
            .iter()
            .copied()
    }
    /// Only the authority calls this, on the transition into Secured.
    pub fn bank(&mut self, seed: u64) {
        self.last.rotate_left(1);
        self.last[4] = seed;
        self.count = self.count.saturating_add(1);
    }
}

#[derive(Default, Debug, Clone, Copy, Serialize, Deserialize, PartialEq, Eq)]
pub struct Crossing {
    /// Phase 0 is alongside the ship, ARRIVAL at the quay. The second
    /// half of the cycle follows the same surveyed channel in reverse.
    phase: u16,
    pub lid: u8,
    pub stores: u8,
    /// Seconds of heavy work remaining in an individual parcel.
    pub provisions: [u8; MAX],
    /// Coins unused from each sailor's victualling allowance.
    pub purse: [u8; MAX],
}
/// Physical coffer relative to the resting prize. The hinge runs across
/// the back edge. All heights are measured from its footing in metres.
pub const CHEST_HALF: P = p(0.63, 0.49);
pub const REST: f32 = 0.16;
pub const RIM: f32 = 0.46;
pub const SWING: f32 = 1.73;
pub const WALL: f32 = 0.055;
/// Space for the two rolled rims and the lid's inner lining.
pub const CROWN: f32 = REST + 2. * harbor::HALF_HEIGHT + 0.1;
pub fn lid_angle(tick: u8) -> f32 {
    let t = f32::from(tick.min(OPEN)) / f32::from(OPEN);
    SWING * t * t * (3. - 2. * t)
}
pub const OPEN: u8 = HZ as u8 + HZ as u8 / 4;
pub const PURSE: u8 = 5;
pub const MEAL: u8 = 120;
pub const JOURNEY: u16 = ARRIVAL as u16;

#[derive(Clone, Copy, PartialEq, Eq, Debug)]
pub enum Passage {
    Ashore,
    Home,
    Call,
}

impl Crossing {
    pub fn new(stores: u8) -> Self {
        Self {
            stores,
            purse: [PURSE; MAX],
            ..Self::default()
        }
    }
    pub fn legacy(tick: u64, stores: u8) -> Self {
        Self {
            phase: tick.min(ARRIVAL) as u16,
            lid: OPEN,
            ..Self::new(stores)
        }
    }
    pub fn valid(&self) -> bool {
        self.phase < 2 * JOURNEY
            && self.lid <= OPEN
            && self.provisions.iter().all(|&q| q <= MEAL)
            && self.purse.iter().all(|&q| q <= PURSE)
    }
    pub fn ship(&self) -> bool {
        self.phase == 0
    }
    pub fn shore(&self) -> bool {
        self.phase == JOURNEY
    }
    pub fn moving(&self) -> bool {
        !self.ship() && !self.shore()
    }
    pub fn sailing_home(&self) -> bool {
        self.phase > JOURNEY
    }
    pub fn station(&self) -> u64 {
        u64::from(self.phase.min(2 * JOURNEY - self.phase))
    }
    pub fn boat(&self, seed: u64) -> P {
        harbor::boat(seed, self.station())
    }
    pub fn drift(&self, seed: u64, from: Self, who: Actor) -> P {
        let old = from.boat(seed);
        if (who.y - DECK).abs() < 0.2 && harbor::aboard(who.pos, old) {
            self.boat(seed) - old
        } else {
            P::default()
        }
    }
    pub fn advance(&mut self, cast_off: bool) {
        if self.moving() || cast_off {
            self.phase = (self.phase + 1) % (2 * JOURNEY);
        }
        if self.lid > 0 {
            self.lid = (self.lid + 1).min(OPEN);
        }
    }
    pub fn open(&self) -> bool {
        self.lid == OPEN
    }
    pub fn buy(&mut self, id: usize, price: u8) -> bool {
        if self.stores == 0 || self.provisions[id] > 0 || self.purse[id] < price {
            return false;
        }
        self.stores -= 1;
        self.purse[id] -= price;
        self.provisions[id] = MEAL;
        true
    }
}

impl View {
    /// E gives a loose article priority over the line underneath it.
    /// Carrying over the channel is a valid reason to cast off.
    pub fn cast_off(&self, m: &crate::Layout, id: usize) -> Option<Passage> {
        let trip = self.passage(m.seed, id)?;
        if matches!(
            self.handling(m, id),
            Some(harbor::Handling::Lift | harbor::Handling::Reclaim | harbor::Handling::Land)
        ) {
            return None;
        }
        Some(trip)
    }
    /// Same side of the counter, in arm's reach. The compiled trading point
    /// can be on deck, behind the stall or on the common road.
    pub fn offer(&self, m: &crate::Layout, id: usize) -> Option<&'static crate::commerce::Port> {
        let me = self.players[id];
        if !me.online
            || me.life != Life::Awake
            || self.won
            || self.wipe
            || self.holder == Some(id as u8)
            || self.cargo.grip.held_by(id)
        {
            return None;
        }
        let shop = crate::commerce::site(m.seed);
        let d = shop.point - me.body.pos;
        if me.body.pos.dist(shop.stand) > 1.12
            || d.len() > 2.25
            || d.unit().dot(crate::forward(me.body.yaw)) < 0.22
            || (me.body.y - crate::port::floor(m.seed, shop.stand)).abs() > 1.
        {
            return None;
        }
        // The counter itself can be solid. Test the approach to the
        // surveyed customer's side, leaving the counter behind the end.
        m.visible(me.body.pos, shop.stand, self, 1.5)
            .then_some(shop)
    }
    pub fn passage(&self, seed: u64, id: usize) -> Option<Passage> {
        let me = self.players[id];
        let voyage = self.crossing;
        if !me.online
            || me.life != Life::Awake
            || self.won
            || self.wipe
            || voyage.moving()
            || (me.body.y - DECK).abs() > 0.32
        {
            return None;
        }
        let at = me.body.pos;
        let on = at - voyage.boat(seed);
        // Stay well clear of either moving edge before slipping the line.
        if on.x.abs() <= HALF.x - 0.42 && on.z.abs() <= HALF.z - 0.95 {
            return Some(if voyage.ship() {
                Passage::Ashore
            } else {
                Passage::Home
            });
        }
        // A crew member left behind can ring for the launch on either
        // side. Never pull a boat away from a passenger by remote call.
        let ring = if voyage.ship() {
            harbor::berth(seed) + p(0., HALF.z + 0.64)
        } else {
            flagship::origin(seed) + p(0., flagship::HALF.z - 0.58)
        };
        if at.dist(ring) < 1.7
            && !self
                .players
                .iter()
                .any(|pl| pl.online && harbor::aboard(pl.body.pos, voyage.boat(seed)))
        {
            Some(Passage::Call)
        } else {
            None
        }
    }
}

/// A crossing report is seven bytes plus the four purses packed into
/// twelve bits. Validate spare bits before dereferencing the launch path.
pub(crate) mod report {
    use super::*;
    use serde::{Deserializer, Serializer};
    pub fn serialize<S: Serializer>(v: &Crossing, s: S) -> Result<S::Ok, S::Error> {
        let motion = v.phase | u16::from(v.lid) << 10;
        let money = v
            .purse
            .iter()
            .enumerate()
            .fold(0u16, |x, (i, &v)| x | (u16::from(v) << (3 * i)));
        (motion, money, v.provisions, v.stores).serialize(s)
    }
    pub fn deserialize<'de, D: Deserializer<'de>>(d: D) -> Result<Crossing, D::Error> {
        let (motion, money, provisions, stores) = <(u16, u16, [u8; MAX], u8)>::deserialize(d)?;
        let v = Crossing {
            phase: motion & 1023,
            lid: (motion >> 10) as u8,
            stores,
            provisions,
            purse: std::array::from_fn(|i| ((money >> (3 * i)) & 7) as u8),
        };
        if money >> 12 != 0 || !v.valid() {
            return Err(serde::de::Error::custom("invalid crossing"));
        }
        Ok(v)
    }
}

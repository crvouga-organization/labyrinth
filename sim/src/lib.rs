//! Single writer schedule. Only this module can step a world.
mod generation;
mod inhabitants;
mod interactions;
pub use domain::Rules;
use domain::{layout, lift};
use physics::{GRAZER, STALKER, WEIGHT, World};
use serde::{Deserialize, Serialize};
use wire::*;

pub type Commands = [Option<Input>; MAX];
#[derive(Serialize, Deserialize)]
pub struct Expedition {
    #[serde(skip)]
    village: domain::village::Village,
    version: u32,
    map: Layout,
    rules: Rules,
    bodies: World,
    view: View,
    release: u16,
    fear: u16,
    bleed: [u16; MAX],
    occupied: [bool; MAX],
}
impl Expedition {
    pub fn new(seed: u64) -> Self {
        Self::with_rules(seed, Rules::load())
    }
    /// Tooling injects the selected definitions here. Game code never reads process settings.
    pub fn configured(seed: u64, rules: Rules) -> Self {
        Self::with_rules(seed, rules)
    }
    /// Update only sensory and timing values compatible with the saved collision scene.
    /// Geometry, item presence and masses remain those of the accepted expedition.
    pub fn tune(&mut self, rules: Rules) -> bool {
        let old = self.rules;
        let compatible = old.grazer.mass_kg == rules.grazer.mass_kg
            && old.scale.weight_kg == rules.scale.weight_kg
            && old.scale.half_m == rules.scale.half_m
            && old.width == rules.width
            && old.bend == rules.bend
            && (old.food.scent_m > 0.) == (rules.food.scent_m > 0.);
        if compatible {
            self.rules = rules;
        }
        compatible
    }
    /// Fresh capture/test fixture at a time of day. Generation still starts at dawn.
    pub fn fixture_at_clock(seed: u64, clock: u32) -> Self {
        let mut world = Self::new(seed);
        world.fixture_light(clock);
        world
    }
    /// Time injection is restricted to empty test rooms. Never move a player to take a shot.
    pub fn fixture_light(&mut self, clock: u32) {
        assert!(clock < DAY && !self.view.players.iter().any(|p| p.online));
        self.view.clock = clock;
    }
    fn with_rules(seed: u64, rules: Rules) -> Self {
        let map = generation::select(seed, rules);
        Self::from_layout(map, rules)
    }
    fn from_layout(map: Layout, rules: Rules) -> Self {
        let bodies = World::new(&map, rules.grazer.mass_kg, rules.scale.weight_kg);
        let view = View {
            apple: (rules.food.scent_m > 0.).then_some(map.food),
            barrel: bodies.read(WEIGHT, 0.),
            goat: bodies.read(GRAZER, 0.),
            hunter: bodies.read(STALKER, 0.),
            ..Default::default()
        };
        Self {
            village: domain::village::Village::default(),
            version: VERSION,
            map,
            rules,
            bodies,
            view,
            release: 0,
            fear: 0,
            bleed: [0; MAX],
            occupied: [false; MAX],
        }
    }
    pub fn view(&self) -> &View {
        &self.view
    }
    pub fn residents(&self) -> [Resident; RESIDENTS] {
        self.village.people()
    }
    pub fn map(&self) -> &Layout {
        &self.map
    }
    pub fn join(&mut self, i: usize) {
        let pl = &mut self.view.players[i];
        if !self.occupied[i] {
            pl.body.pos = p([0., 1.35, -1.35, 0.][i], if i == 3 { -1.4 } else { 0. });
            self.occupied[i] = true;
        }
        pl.online = true;
        self.bodies.place(i, pl.body.pos, pl.life != Life::Dead);
        pl.body = self.bodies.read(i, pl.body.yaw);
    }
    pub fn forget(&mut self, i: usize) {
        if self.view.players[i].slots.iter().any(|b| *b) {
            self.view.apple = Some(self.map.food)
        }
        self.occupied[i] = false;
        self.view.players[i] = Player::default();
    }
    pub fn leave(&mut self, i: usize) {
        let pl = &mut self.view.players[i];
        pl.online = false;
        pl.voice = 0;
        self.bodies.place(i, pl.body.pos, false);
        if self.view.holder == Some(i as u8) {
            self.view.holder = None
        }
    }
    pub fn checkpoint(&self) -> Vec<u8> {
        let mut bytes = bincode::serialize(self).expect("serializable world");
        bincode::serialize_into(&mut bytes, &self.village).expect("serializable residents");
        bytes
    }
    pub fn restore(bytes: &[u8]) -> Result<Self> {
        let mut reader = std::io::Cursor::new(bytes);
        let mut game: Self = bincode::deserialize_from(&mut reader)?;
        match game.version {
            // The original district already had the same physics and geometry.
            1 => game.version = VERSION,
            VERSION => game.village = bincode::deserialize_from(&mut reader)?,
            _ => return Err("unsupported expedition revision".into()),
        }
        if reader.position() != bytes.len() as u64 {
            return Err("unknown checkpoint extension".into());
        }
        Ok(game)
    }
    pub fn hash(&self) -> String {
        blake3::hash(&self.checkpoint()).to_hex().to_string()
    }
    pub fn step(&mut self, inputs: Commands) {
        if !self.view.players.iter().any(|p| p.online) {
            return;
        }
        let mut noise = 0;
        let mut calls = [false; MAX];
        for (i, cmd) in inputs.into_iter().enumerate() {
            let player = self.view.players[i];
            if !player.online {
                continue;
            }
            let cmd = cmd.filter(|c| c.valid() && c.seq > player.ack);
            let mut speed = P::default();
            if let Some(c) = cmd {
                let pl = &mut self.view.players[i];
                pl.ack = c.seq;
                pl.body.yaw = c.yaw;
                pl.pitch = c.pitch;
                pl.selected = c.slot;
                pl.voice = c.loud.min(100);
                if c.action == Action::New && (self.view.won || self.view.wipe) {
                    self.restart();
                    return;
                }
                if !self.view.wipe && player.life == Life::Awake {
                    speed = c.walk
                        * if self.view.holder == Some(i as u8) {
                            2.35
                        } else {
                            4.
                        };
                    self.interact(i, c);
                    calls[i] = c.action == Action::Call;
                    if player.body.pos.dist(self.view.goat.pos) < 7.
                        && self
                            .map
                            .clear(player.body.pos, self.view.goat.pos, self.view.gate)
                    {
                        noise = noise.max(if c.action == Action::Call {
                            100
                        } else {
                            c.loud.min(100)
                        })
                    }
                }
            }
            self.bodies.drive(i, speed);
        }
        if self.view.wipe {
            return;
        }
        self.view.tick += 1;
        self.view.clock = (self.view.clock + 1) % DAY;
        self.pull();
        self.decide(noise);
        let v = &mut self.view;
        v.load = self.bodies.step(v.gate);
        for (i, pl) in v.players.iter_mut().enumerate() {
            if pl.online {
                pl.body = self.bodies.read(i, pl.body.yaw)
            }
        }
        v.barrel = self.bodies.read(WEIGHT, 0.);
        v.goat = self.bodies.read(GRAZER, v.goat.yaw);
        v.hunter = self.bodies.read(STALKER, v.hunter.yaw);
        lift(
            self.rules.scale,
            v.load,
            v.latched,
            &mut self.release,
            &mut v.gate,
        );
        self.survival();
        self.village.step(&self.map, &self.view, calls);
    }
    fn restart(&mut self) {
        let mut next = Self::with_rules(stream(self.map.seed, 99), self.rules);
        next.view.run = self.view.run + 1;
        for (i, pl) in self.view.players.iter().enumerate() {
            if pl.online {
                next.join(i)
            }
            next.view.players[i].ack = pl.ack;
            next.view.players[i].trophy = pl.trophy;
        }
        *self = next;
    }
}

#[cfg(test)]
mod migration {
    use super::*;
    #[test]
    fn restore_old_position_and_resume_a_live_greeting() {
        let mut old = Expedition::new(7);
        old.join(0);
        for seq in 1..9 {
            old.step([
                Some(Input {
                    seq,
                    walk: p(0., 1.),
                    ..Default::default()
                }),
                None,
                None,
                None,
            ]);
        }
        old.version = 1;
        let original = bincode::serialize(&old).unwrap();
        let mut current = Expedition::restore(&original).unwrap();
        assert_eq!(
            old.view.players[0].body.pos,
            current.view.players[0].body.pos
        );
        current.step([None; MAX]);
        assert_eq!(current.residents()[0].job, Job::Greet);
        let mut resumed = Expedition::restore(&current.checkpoint()).unwrap();
        for _ in 0..70 {
            current.step([None; MAX]);
            resumed.step([None; MAX]);
        }
        assert_eq!(current.hash(), resumed.hash());
        assert!(Expedition::restore(&[original, vec![0]].concat()).is_err());
    }
}

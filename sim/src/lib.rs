//! Single writer schedule. Only this module can step a world.
mod cargo;
mod inhabitants;
mod interactions;
pub use domain::Rules;
use domain::layout;
use physics::{GRAZER, STALKER, WEIGHT, World};
use serde::{Deserialize, Serialize};
use wire::*;

pub type Commands = [Option<Input>; MAX];
#[derive(Serialize, Deserialize)]
pub struct Expedition {
    #[serde(skip)]
    village: domain::village::Village,
    #[serde(skip, default = "empty_flock")]
    flock: domain::flock::Flock,
    version: u32,
    map: Layout,
    rules: Rules,
    bodies: World,
    view: View,
    crop: u16, // Reuses the reserved v5 timer slot.
    fear: u16,
    bleed: [u16; MAX],
    occupied: [bool; MAX],
}
fn empty_flock() -> domain::flock::Flock {
    domain::flock::Flock::new(0)
}
impl Expedition {
    pub fn birds(&self) -> [Bird; BIRDS] {
        self.flock.birds()
    }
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
        self.bodies.set_daylight(clock < NIGHT);
        self.view.doors = self.bodies.door_lifts();
    }
    /// Initial condition for ephemeral integration rooms only. Never used on a live save.
    pub fn fixture_at(seed: u64, clock: u32, pos: P, yaw: f32) -> Self {
        let mut game = Self::fixture_at_clock(seed, clock);
        game.occupied[0] = true;
        game.view.players[0].body.pos = pos;
        game.view.players[0].body.yaw = yaw;
        game
    }
    fn with_rules(seed: u64, rules: Rules) -> Self {
        let map = layout(seed, rules);
        Self::from_layout(map, rules)
    }
    fn from_layout(map: Layout, rules: Rules) -> Self {
        let bodies = World::new(&map, rules.grazer.mass_kg, rules.scale.weight_kg);
        let view = View {
            cargo: harbor::Cargo {
                item: bodies.cargo(),
                grip: harbor::Grip::Free,
            },
            doors: bodies.door_lifts(),
            crop: DAY as u16,
            apple: (rules.food.scent_m > 0.).then_some(map.food),
            barrel: bodies.read(WEIGHT, 0.),
            goat: bodies.read(GRAZER, 0.),
            hunter: bodies.read(STALKER, 0.),
            ..Default::default()
        };
        Self {
            village: domain::village::Village::new(map.seed),
            flock: domain::flock::Flock::new(map.seed),
            version: VERSION,
            map,
            rules,
            bodies,
            view,
            crop: DAY as u16,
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
            pl.body.pos = harbor::seat(i, self.view.tick);
            pl.body.yaw = 0.125;
            pl.pitch = 0.008;
            self.occupied[i] = true;
        }
        pl.online = true;
        self.bodies.place(i, pl.body.pos, pl.life != Life::Dead);
        pl.body = self.bodies.read(i, pl.body.yaw);
    }
    pub fn forget(&mut self, i: usize) {
        self.leave(i);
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
        self.release_hands(i);
    }
    /// Transfer a paused single-player pre-roll to its first local socket.
    /// No tick intervenes. A real socket departure always calls leave().
    pub fn into_fixture(mut self) -> Self {
        for pl in &mut self.view.players { pl.online=false; }
        self
    }
    pub fn checkpoint(&self) -> Vec<u8> {
        // serialize() walks the whole terrain twice to pre-compute its size.
        // Grow on demand instead, retaining identical checkpoint bytes.
        let mut bytes = Vec::with_capacity(128 * 1024);
        bincode::serialize_into(&mut bytes, self).expect("serializable world");
        if self.version < 5 {
            bincode::serialize_into(
                &mut bytes,
                &domain::village::LegacyVillage::from(&self.village),
            )
            .expect("legacy residents");
        } else if self.version < 9 {
            bincode::serialize_into(
                &mut bytes,
                &domain::village::InlandVillage::from(&self.village),
            )
            .expect("inland residents");
        } else {
            bincode::serialize_into(&mut bytes, &self.village).expect("residents");
        }
        if (4..9).contains(&self.version) {
            bincode::serialize_into(&mut bytes, &domain::flock::LegacyFlock::from(&self.flock))
                .expect("legacy flock");
        } else if self.version >= 9 {
            bincode::serialize_into(&mut bytes, &self.flock).expect("serializable flock");
        }
        if self.version >= 6 {
            bincode::serialize_into(&mut bytes, &self.view.won).expect("voyage outcome");
        }
        if self.version >= 8 {
            bincode::serialize_into(&mut bytes, &self.view.cargo.grip).expect("grip");
        }
        bytes
    }
    pub fn restore(bytes: &[u8]) -> Result<Self> {
        let mut reader = std::io::Cursor::new(bytes);
        let mut game: Self = bincode::deserialize_from(&mut reader)?;
        game.bodies.resume(game.map.seed);
        match game.version {
            1 => game.village = domain::village::Village::new(game.map.seed),
            2..=4 => {
                game.village =
                    bincode::deserialize_from::<_, domain::village::LegacyVillage>(&mut reader)?
                        .settle(game.map.seed)
            }
            5..=8 => {
                game.village =
                    bincode::deserialize_from::<_, domain::village::InlandVillage>(&mut reader)?
                        .settle(game.map.seed)
            }
            9..=VERSION => game.village = bincode::deserialize_from(&mut reader)?,
            _ => return Err("unsupported expedition revision".into()),
        }
        // Initial v4 builds ended exactly after the legacy residents. Reject
        // partial flock payloads and all short v5 saves.
        let early_four = game.version == 4 && reader.position() == bytes.len() as u64;
        game.flock = if (4..9).contains(&game.version) && !early_four {
            bincode::deserialize_from::<_, domain::flock::LegacyFlock>(&mut reader)?.into()
        } else if game.version >= 9 {
            bincode::deserialize_from(&mut reader)?
        } else {
            domain::flock::Flock::new(game.map.seed)
        };
        if game.version >= 6 {
            game.view.won = bincode::deserialize_from(&mut reader)?;
        }
        if game.version >= 8 {
            use harbor::Grip;
            let grip: Grip = bincode::deserialize_from(&mut reader)?;
            if !game.bodies.valid_voyage()
                || (grip == Grip::Secured) != game.view.won
                || matches!(grip,Grip::Player(i)|Grip::Stowing(i) if i as usize>=MAX || !game.occupied[i as usize])
                || matches!(grip,Grip::Resident(i) if i as usize>=RESIDENTS)
            {
                return Err("invalid saved island voyage".into());
            }
            game.view.cargo = harbor::Cargo {
                item: game.bodies.cargo(),
                grip,
            };
        }
        if reader.position() != bytes.len() as u64 {
            return Err("unknown checkpoint extension".into());
        }
        if game.version < 8 {
            // v5 used this slot as a timer. v6 already tracked grain but
            // only installed the four inner drives in its physics checkpoint.
            if game.version < 6 {
                game.crop = DAY as u16;
            }
            let relocate = game.map.refuge.z > -100.;
            game.rebuild_sites(relocate);
            game.bodies.set_daylight(game.view.clock < NIGHT);
            // The old boolean seal has no body or owner to migrate. Retain
            // earned trophies, never manufacture a second delivery claim.
            game.view.won = false;
            game.view.found = false;
            game.view.cargo = harbor::Cargo {
                item: game.bodies.cargo(),
                grip: harbor::Grip::Free,
            };
        }
        game.version = VERSION;
        game.view.crop = game.crop;
        game.view.doors = game.bodies.door_lifts();
        Ok(game)
    }
    // Version 4 opens the country where the old village met the entrance. Rebuild
    // static geometry once. Retain ownership, deaths, gate, clock and rewards.
    fn rebuild_sites(&mut self, relocate: bool) {
        let old_village = self.map.refuge.z > -1.;
        self.map = layout(self.map.seed, self.rules);
        if relocate {
            self.village = domain::village::Village::new(self.map.seed);
        }
        self.bodies = World::new(
            &self.map,
            self.rules.grazer.mass_kg,
            self.rules.scale.weight_kg,
        );
        self.bodies.dock_at(self.view.tick);
        self.bodies.migrate_gate(self.view.gate, self.view.latched);
        let shift = |q: &mut P| {
            if !relocate {
                return;
            }
            if old_village && q.z < 8. {
                q.z += VILLAGE_Z;
            } else if q.z < -28. {
                q.z -= COUNTRY;
            }
        };
        for (i, pl) in self.view.players.iter_mut().enumerate() {
            if self.occupied[i] {
                shift(&mut pl.body.pos);
                let q = pl.body.pos;
                if q.z < region::MILL_START
                    || q.z > 53.
                    || q.x.abs() > 380.
                    || valley::walls(self.map.seed)
                        .iter()
                        .any(|b| b.contains(q, 0.32))
                {
                    pl.body.pos = harbor::seat(i, self.view.tick);
                }
                self.bodies
                    .place(i, pl.body.pos, pl.online && pl.life != Life::Dead);
                pl.body = self.bodies.read(i, pl.body.yaw);
            }
        }
        if let Some(apple) = &mut self.view.apple {
            shift(apple)
        }
        for (id, body) in [
            (WEIGHT, &mut self.view.barrel),
            (GRAZER, &mut self.view.goat),
            (STALKER, &mut self.view.hunter),
        ] {
            shift(&mut body.pos);
            self.bodies.place(id, body.pos, body.alive);
        }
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
                        } else if self.view.cargo.grip.held_by(i) {
                            3.45
                        } else {
                            4.
                        };
                    self.interact(i, c);
                    calls[i] = c.action == Action::Call;
                    if player.body.pos.dist(self.view.goat.pos) < 7.
                        && self.map.unobstructed(
                            player.body.pos,
                            self.view.goat.pos,
                            self.view.gate,
                            self.view.doors,
                            1.6,
                        )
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
        self.bodies.sail(self.view.tick);
        self.pull();
        self.carry();
        self.decide(noise);
        let v = &mut self.view;
        let scale = self.rules.scale;
        self.bodies.sun_doors(v.clock < NIGHT);
        (v.load, v.gate) = self.bodies.step(scale.threshold_kg, scale.travel_ticks);
        if v.latched {
            self.bodies.catch_pawl();
        }
        v.doors = self.bodies.door_lifts();
        for (i, pl) in v.players.iter_mut().enumerate() {
            if pl.online {
                let old = pl.body;
                pl.body = self.bodies.read(i, pl.body.yaw);
                let drift = harbor::deck_motion(old, v.tick - 1, v.tick);
                if drift.len() > 0. {
                    pl.body.moving = pl.body.pos.dist(old.pos + drift) * HZ as f32 > 0.16;
                }
            } else if self.occupied[i] && v.tick <= harbor::ARRIVAL {
                // Keep the reserved place on the deck when a passenger loses
                // connection during the approach. Swimmers stay in the water.
                pl.body.pos = pl.body.pos + harbor::deck_motion(pl.body, v.tick - 1, v.tick);
            }
        }
        v.barrel = self.bodies.read(WEIGHT, 0.);
        v.goat = self.bodies.read(GRAZER, v.goat.yaw);
        v.hunter = self.bodies.read(STALKER, v.hunter.yaw);
        self.survival();
        self.resolve_cargo();
        for delivery in self.village.step(&self.map, &self.view, calls) {
            if delivery.spill_g > 0 {
                self.flock.spill(delivery.at, delivery.spill_g);
            }
        }
        if let Some(id) = self.village.claimant(&self.map, &self.view) {
            self.view.cargo.grip = harbor::Grip::Resident(id);
        }
        let field = haven::site(self.map.seed).farm;
        if self
            .village
            .people()
            .iter()
            .any(|r| r.job == Job::Tend && r.body.pos.dist(field) < 1.)
        {
            self.crop = self.crop.saturating_sub(DAY.div_ceil(7 * HZ) as u16);
        } else if self.view.clock < DUSK && self.crop < DAY as u16 {
            self.crop += 1;
        }
        self.view.crop = self.crop;
        self.flock
            .step(&self.map, &self.view, &self.village.people(), calls);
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
    fn upgrading_drives_preserves_harvest_and_uses_the_saved_clock() {
        for version in [5, 6] {
            let mut game = Expedition::new(7);
            game.join(0);
            game.version = version;
            game.crop = 591;
            game.view.clock = NIGHT + HZ;
            game.view.found = true;
            let restored = Expedition::restore(&game.checkpoint()).unwrap();
            assert_eq!(restored.crop, if version == 5 { DAY as u16 } else { 591 });
            assert!(!restored.view.found && !restored.view.won);
            for (i, lift) in restored.view.doors.into_iter().enumerate() {
                assert_eq!(
                    lift,
                    if valley::rises_in_daylight(i) {
                        0.
                    } else {
                        valley::LIFT
                    }
                );
            }
        }
    }

    #[test]
    fn both_v4_checkpoint_tails_resume_at_the_original_site() {
        let mut game = Expedition::fixture_at(7, 0, START, 0.31);
        game.join(0);
        game.version = 4;
        for _ in 0..95 {
            game.step([None; MAX]);
        }
        let full = game.checkpoint();
        let len = full.len()
            - bincode::serialized_size(&domain::flock::LegacyFlock::from(&game.flock)).unwrap()
                as usize;
        for bytes in [&full[..len], &full[..]] {
            let restored = Expedition::restore(bytes).unwrap();
            assert_eq!(
                restored.view.players[0].body.pos,
                game.view.players[0].body.pos
            );
            assert_eq!(
                restored.village.people()[0].body.pos,
                game.village.people()[0].body.pos
            );
            let next = Expedition::restore(&restored.checkpoint()).unwrap();
            assert_eq!(next.hash(), restored.hash());
        }
        assert!(Expedition::restore(&full[..len + 1]).is_err());
        assert!(Expedition::restore(&full[..full.len() - 1]).is_err());
    }

    #[test]
    fn moving_the_village_keeps_inventory_deaths_and_progress() {
        let mut old = Expedition::new(7);
        old.join(0);
        old.version = 2;
        old.map.refuge = p(0., 0.);
        old.view.players[0].body.pos = p(0., 2.);
        old.view.players[0].slots[1] = true;
        old.view.apple = None;
        old.view.goat.alive = false;
        old.view.latched = true;
        old.view.gate = 1.;
        old.view.clock = 310;
        let mut migrated = Expedition::restore(&old.checkpoint()).unwrap();
        assert_eq!(migrated.map.refuge, START);
        assert_eq!(migrated.view.players[0].body.pos, village(0., 2.));
        migrated.step([None; MAX]);
        assert!(migrated.view.players[0].slots[1] && migrated.view.apple.is_none());
        assert!(!migrated.view.goat.alive && migrated.view.latched);
        assert_eq!(migrated.view.clock, 311);
        assert!(migrated.view.gate > 0.999);
        let again = Expedition::restore(&migrated.checkpoint()).unwrap();
        assert_eq!(migrated.hash(), again.hash());
    }
    #[test]
    fn restore_old_position_and_resume_a_live_greeting() {
        let mut old = Expedition::fixture_at(7, 0, START, 0.31);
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
        // A household's door and workday vary by survey. Save a real
        // conversation in progress instead of requiring a greeter at spawn.
        for _ in 0..30 * HZ {
            current.step([None; MAX]);
            if current.residents().iter().any(|r| r.job == Job::Greet) {
                break;
            }
        }
        assert!(current.residents().iter().any(|r| r.job == Job::Greet));
        let mut resumed = Expedition::restore(&current.checkpoint()).unwrap();
        for _ in 0..70 {
            current.step([None; MAX]);
            resumed.step([None; MAX]);
        }
        assert_eq!(current.hash(), resumed.hash());
        assert!(Expedition::restore(&[original, vec![0]].concat()).is_err());
    }
}

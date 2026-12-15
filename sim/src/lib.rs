//! Single writer schedule. Only this module can step a world.
mod cargo;
mod inhabitants;
mod interactions;
mod migration;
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
    #[serde(skip)]
    stock: Option<domain::stock::Flock>,
    #[serde(skip)]
    spent: [u8; MAX],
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
    domain::flock::Flock::new(worlds::id(0))
}
impl Expedition {
    pub fn sheep(&self) -> stock::Flock {
        self.stock
            .as_ref()
            .map_or_else(Default::default, domain::stock::Flock::sheep)
    }
    pub fn fodder_grams(&self) -> u16 {
        self.stock
            .as_ref()
            .map_or(0, domain::stock::Flock::fodder_grams)
    }
    pub fn birds(&self) -> [Bird; BIRDS] {
        self.flock.birds()
    }
    pub fn new(seed: u64) -> Self {
        Self::try_new(seed).unwrap_or_else(|e| panic!("{e}"))
    }
    /// For untrusted room and command-line requests. No spatial reader is
    /// touched until the exact ID has been found in this release.
    pub fn try_new(seed: u64) -> Result<Self> {
        worlds::try_slot(seed)?;
        Ok(Self::with_rules(seed, Rules::load()))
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
        let port = commerce::site(map.seed);
        let view = View {
            crossing: voyage::Crossing::new(
                port.provisions.try_into().expect("compiled provisions"),
            ),
            cargo: harbor::Cargo {
                item: bodies.cargo(),
                grip: harbor::Grip::Free,
            },
            doors: bodies.door_lifts(),
            lock: bodies.lock_state(),
            crop: DAY as u16,
            apple: (rules.food.scent_m > 0.).then_some(map.food),
            barrel: bodies.read(WEIGHT, 0.),
            goat: bodies.read(GRAZER, 0.),
            hunter: bodies.read(STALKER, 0.),
            ..Default::default()
        };
        Self {
            village: domain::village::Village::settled(map.seed),
            stock: (!port.abandoned).then(|| domain::stock::Flock::new(map.seed)),
            spent: [0; MAX],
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
            pl.body.pos = flagship::seat(self.map.seed, i);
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
        for pl in &mut self.view.players {
            pl.online = false;
        }
        self
    }
    pub fn checkpoint(&self) -> Vec<u8> {
        // serialize() walks the whole terrain twice to pre-compute its size.
        // Grow on demand instead, retaining identical checkpoint bytes.
        let mut bytes = Vec::with_capacity(128 * 1024);
        bincode::serialize_into(&mut bytes, self).expect("serializable world");
        // Only synthetic migration fixtures write historic payloads. Restore
        // expects the original market-relative coordinate system there.
        let prior = || p(0., 0.) - domain::village::legacy_offset(self.map.seed % 32);
        if self.version < 5 {
            bincode::serialize_into(
                &mut bytes,
                &domain::village::LegacyVillage::from(&self.village).translated(prior()),
            )
            .expect("legacy residents");
        } else if self.version < 9 {
            bincode::serialize_into(
                &mut bytes,
                &domain::village::InlandVillage::from(&self.village).translated(prior()),
            )
            .expect("inland residents");
        } else if self.version == 9 {
            bincode::serialize_into(
                &mut bytes,
                &domain::village::VillageV9::from(&self.village).translated(prior()),
            )
            .expect("original fishing town");
        } else if self.version == 10 {
            bincode::serialize_into(&mut bytes, &self.village.translated(prior()))
                .expect("inland village");
        } else {
            bincode::serialize_into(&mut bytes, &self.village).expect("residents");
        }
        if (4..9).contains(&self.version) {
            bincode::serialize_into(
                &mut bytes,
                &domain::flock::LegacyFlock::from(&self.flock).translated(prior()),
            )
            .expect("legacy flock");
        } else if (9..11).contains(&self.version) {
            bincode::serialize_into(&mut bytes, &self.flock.translated(prior()))
                .expect("inland flock");
        } else if self.version >= 11 {
            bincode::serialize_into(&mut bytes, &self.flock).expect("serializable flock");
        }
        if self.version >= 6 {
            bincode::serialize_into(&mut bytes, &self.view.won).expect("voyage outcome");
        }
        if self.version >= 8 {
            bincode::serialize_into(&mut bytes, &self.view.cargo.grip).expect("grip");
        }
        if self.version >= 12 {
            bincode::serialize_into(&mut bytes, &worlds::signature()).expect("spatial revision");
        }
        if self.version >= 13 {
            bincode::serialize_into(
                &mut bytes,
                &(self.view.crossing, self.view.hold, &self.stock, self.spent),
            )
            .expect("ship, provisions and livestock");
        }
        self.bodies.pack_terrain(bytes)
    }
    pub fn restore(bytes: &[u8]) -> Result<Self> {
        let expanded = World::unpack_terrain(bytes)?;
        let bytes = expanded.as_ref();
        let mut reader = std::io::Cursor::new(bytes);
        let mut game: Self = bincode::deserialize_from(&mut reader)?;
        if !(1..=VERSION).contains(&game.version) {
            return Err("unsupported expedition revision".into());
        }
        // A pre-catalog save stored the original room draw, even when it
        // exceeded the old bank size. Convert that legacy representation
        // once. In particular an old draw of 32 belongs to island 0, even
        // if this edition includes a genuinely different world with ID 32.
        if game.version < 12 {
            game.map.seed %= 32;
        }
        worlds::try_slot(game.map.seed)?;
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
            9 => {
                game.village =
                    bincode::deserialize_from::<_, domain::village::VillageV9>(&mut reader)?
                        .try_into()?;
            }
            10..=VERSION => game.village = bincode::deserialize_from(&mut reader)?,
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
        let revised = game.version >= 12
            && bincode::deserialize_from::<_, worlds::Signature>(&mut reader)?
                != worlds::signature();
        let port = commerce::site(game.map.seed);
        if game.version >= 13 {
            (game.view.crossing, game.view.hold, game.stock, game.spent) =
                bincode::deserialize_from(&mut reader)?;
            if !game.view.crossing.valid()
                || !game.bodies.has_coffer()
                || game.spent.iter().any(|&t| u32::from(t) >= HZ)
                || (game.view.won && game.view.hold.recent().last() != Some(game.map.seed))
            {
                return Err("invalid ship manifest".into());
            }
        } else {
            game.view.crossing =
                voyage::Crossing::legacy(game.view.tick, port.provisions.try_into()?);
            // A previously secured physical prize has already earned its
            // reward. Restore the display, leaving participant records intact.
            if game.view.won && game.version >= 8 {
                game.view.hold.bank(game.map.seed);
            }
            game.stock = game
                .village
                .people()
                .iter()
                .any(|r| r.body.alive)
                .then(|| domain::stock::Flock::new(game.map.seed));
        }
        if reader.position() != bytes.len() as u64 {
            return Err("unknown checkpoint extension".into());
        }
        if game.version < VERSION || revised {
            game.rebuild_sites()?;
        }
        game.version = VERSION;
        game.view.crop = game.crop;
        game.view.doors = game.bodies.door_lifts();
        game.view.wickets = game.bodies.wicket_angles();
        game.view.lock = game.bodies.lock_state();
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
        let before = self.view.crossing;
        let mut cast_off = false;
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
                            if before.provisions[i] > 0 { 3.88 } else { 3.45 }
                        } else {
                            4.
                        };
                    if c.action == Action::Use && self.view.cast_off(&self.map, i).is_some() {
                        cast_off = true;
                    } else {
                        self.interact(i, c);
                    }
                    calls[i] = c.action == Action::Call;
                    if player.body.pos.dist(self.view.goat.pos) < 7.
                        && self
                            .map
                            .visible(player.body.pos, self.view.goat.pos, &self.view, 1.6)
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
        self.view.clock = weather::advance(self.map.seed, &self.view);
        // One cast-off per tick even if several people slip the line.
        self.view.crossing.advance(cast_off);
        if before.lid != self.view.crossing.lid {
            self.bodies.open_coffer(self.view.crossing.lid, false);
        }
        self.bodies.sail(self.view.crossing.station());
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
        v.wickets = self.bodies.wicket_angles();
        v.lock = self.bodies.lock_state();
        for (i, pl) in v.players.iter_mut().enumerate() {
            if pl.online {
                let old = pl.body;
                pl.body = self.bodies.read(i, pl.body.yaw);
                let drift = v.crossing.drift(self.map.seed, before, old);
                if drift.len() > 0. {
                    pl.body.moving = pl.body.pos.dist(old.pos + drift) * HZ as f32 > 0.16;
                }
                // Moving the launch costs no food. Count only actual work
                // on foot with the item still in this sailor's hands.
                if v.cargo.grip.held_by(i) && pl.body.moving && v.crossing.provisions[i] > 0 {
                    self.spent[i] += 1;
                    if self.spent[i] == HZ as u8 {
                        v.crossing.provisions[i] -= 1;
                        self.spent[i] = 0;
                    }
                }
            } else if self.occupied[i] && v.crossing.station() != before.station() {
                // Keep the reserved place on the deck when a passenger loses
                // connection during the approach. Swimmers stay in the water.
                pl.body.pos = pl.body.pos + v.crossing.drift(self.map.seed, before, pl.body);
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
        if self.view.crossing.open()
            && let Some(id) = self.village.claimant(&self.map, &self.view)
        {
            self.view.cargo.grip = harbor::Grip::Resident(id);
        }
        if let Some(herd) = self.stock.as_mut() {
            let id = husbandry::site(self.map.seed).farmer;
            let farmer = self.village.people()[id];
            let grams = herd.step(
                self.map.seed,
                &self.view,
                farmer.body.alive.then_some(farmer),
            );
            self.village.rack_received(self.map.seed, grams);
        }
        if self.village.cutting() {
            self.crop = self.crop.saturating_sub(DAY.div_ceil(7 * HZ) as u16);
        } else if self.view.clock < DUSK && self.crop < DAY as u16 {
            self.crop += 1;
        }
        self.view.crop = self.crop;
        self.flock
            .step(&self.map, &self.view, &self.village.people(), calls);
    }
    fn restart(&mut self) {
        let mut next = Self::with_rules(
            worlds::next(self.map.seed, self.view.run as u64),
            self.rules,
        );
        next.view.run = self.view.run.wrapping_add(1);
        next.view.hold = self.view.hold;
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
mod migration_tests {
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
        let mut game = Expedition::fixture_at(7, 0, inlet::site(7).landing, 0.31);
        game.join(0);
        game.version = 4;
        game.village = domain::village::Village::on_street(game.map.seed);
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
            let before = game.village.people()[0];
            let after = restored.village.people()[0];
            assert!(
                before.body.pos.dist(after.body.pos) < 0.001,
                "{before:?} -> {after:?}"
            );
            assert_eq!(after.job, before.job);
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
        assert_eq!(migrated.map.refuge, inlet::site(7).landing);
        assert!(
            migrated.view.players[0]
                .body
                .pos
                .dist(migrated.map.refuge + p(0., 2.))
                < 2.
        );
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
        let mut old = Expedition::fixture_at(7, 0, inlet::site(7).landing, 0.31);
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

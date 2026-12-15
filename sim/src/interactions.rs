use super::*;
impl Expedition {
    pub(super) fn interact(&mut self, i: usize, c: Input) {
        if self.handle_cargo(i, c.action) {
            return;
        }
        let v = &mut self.view;
        let m = &self.map;
        let pos = v.players[i].body.pos;
        let near = |q: P| pos.dist(q) < 2.05 && m.visible(pos, q, v, 1.6);
        match c.action {
            Action::Use => {
                if v.holder == Some(i as u8) {
                    v.holder = None;
                    return;
                }
                if let Some(friend) = v
                    .players
                    .iter()
                    .position(|pl| pl.online && pl.life == Life::Down && near(pl.body.pos))
                {
                    v.players[friend].life = Life::Awake;
                    return;
                }
                if let Some(offer) = v.offer(m, i) {
                    v.crossing.buy(i, offer.price);
                    return;
                }
                if pos.z > GATE + 0.3 && near(m.latch) && !(v.latched && v.gate == 1.) {
                    v.latched = true;
                    self.bodies.catch_pawl();
                    if v.gate < 1. {
                        self.bodies.pump();
                    }
                    return;
                }
                if v.apple.is_some_and(near) && !v.players[i].slots[c.slot as usize] {
                    v.apple = None;
                    v.players[i].slots[c.slot as usize] = true;
                    return;
                }
                if near(v.barrel.pos) && v.holder.is_none() {
                    v.holder = Some(i as u8)
                }
            }
            Action::Drop => {
                if v.holder == Some(i as u8) {
                    v.holder = None;
                    return;
                }
                let target = pos + forward(c.yaw) * self.rules.food.drop_m;
                if v.players[i].slots[c.slot as usize]
                    && m.visible(pos, target, v, 0.18)
                    && !m.blocks.iter().any(|b| b.contains(target, 0.18))
                {
                    v.players[i].slots[c.slot as usize] = false;
                    v.apple = Some(target);
                }
            }
            Action::ResetWeight if v.holder.is_none() && near(m.barrel) => {
                self.bodies.place(WEIGHT, m.barrel, true)
            }
            Action::Sleep if near(m.refuge) => v.players[i].life = Life::Asleep,
            _ => {}
        }
    }
    pub(super) fn pull(&mut self) {
        let v = &mut self.view;
        if let Some(id) = v.holder {
            let pl = v.players[id as usize];
            let target = pl.body.pos + forward(pl.body.yaw) * 1.25;
            let diff = target - v.barrel.pos;
            if pl.life != Life::Awake
                || pl.body.pos.dist(v.barrel.pos) > 2.6
                || !self.map.visible(pl.body.pos, v.barrel.pos, v, 0.65)
            {
                v.holder = None
            } else {
                self.bodies
                    .drive(WEIGHT, diff.unit() * (diff.len() * 9.).min(5.));
            }
        }
        let q = v.barrel.pos;
        if v.barrel.y < region::height(self.map.seed, q.x, q.z) - 3. {
            v.holder = None;
            self.bodies.place(WEIGHT, self.map.barrel, true)
        }
    }
}

#[test]
fn recovery_uses_the_local_valley_floor() {
    let mut game = Expedition::new(7);
    let q = p(country::path(game.map.seed, -218.), -218.);
    game.bodies.place(WEIGHT, q, true);
    game.view.barrel = game.bodies.read(WEIGHT, 0.);
    assert!((game.view.barrel.y - region::height(game.map.seed, q.x, q.z)).abs() < 0.1);
    game.pull();
    assert_eq!(game.bodies.read(WEIGHT, 0.).pos, q);
    game.view.barrel.y -= 5.;
    game.pull();
    assert_eq!(game.bodies.read(WEIGHT, 0.).pos, game.map.barrel);
}

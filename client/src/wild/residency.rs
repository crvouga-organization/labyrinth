//! Only a narrow strip changes on a walk. Prioritize ground underfoot,
//! retain the previous detail until the new assets are all resident and
//! keep a bounded list of recently retired handles for a return journey.
use super::stands::{self, Kind, Stand};
use super::*;
use bevy::{
    camera::primitives::Aabb,
    tasks::{AsyncComputeTaskPool, Task, block_on, poll_once},
};
use std::collections::VecDeque;
use std::time::Instant;

// Each close stand has four separately culled plots and individual roots.
// Limit outstanding close builds to six without making inexpensive sheets
// and distant instances wait behind the same narrow launch window.
const WORK_SLOTS: usize = 24;
fn work(patch: Patch) -> usize {
    if patch == Patch::Growth(2) { 4 } else { 1 }
}
const FRAME_BYTES: usize = 2 * 1024 * 1024;
const FRAME_DRAWS: usize = 160;
const CACHE_BYTES: usize = 32 * 1024 * 1024;
const CACHE_SLOTS: usize = 192;
type Request = (Key, Patch);

#[derive(Clone)]
struct Geometry {
    mesh: Handle<Mesh>,
    bounds: Aabb,
}

struct Draw {
    geometry: Geometry,
    pose: Transform,
    crown: bool,
}

#[derive(Default)]
struct Resident {
    batches: Vec<Draw>,
    unique_bytes: usize,
    instances: usize,
}

struct Visible {
    patch: Patch,
    assets: Resident,
    entities: Vec<Entity>,
}

#[derive(Default)]
struct Recent {
    entries: VecDeque<(Request, Resident)>,
    bytes: usize,
    hits: usize,
}

impl Recent {
    fn take(&mut self, request: Request) -> Option<Resident> {
        let index = self.entries.iter().position(|(key, _)| *key == request)?;
        let (_, item) = self.entries.remove(index)?;
        self.bytes -= item.unique_bytes;
        self.hits += 1;
        Some(item)
    }

    fn insert(&mut self, request: Request, item: Resident) {
        if item.unique_bytes > CACHE_BYTES || item.batches.is_empty() {
            return;
        }
        while self.bytes + item.unique_bytes > CACHE_BYTES || self.entries.len() >= CACHE_SLOTS {
            let (_, old) = self.entries.pop_front().expect("non-empty recent cache");
            self.bytes -= old.unique_bytes;
        }
        self.bytes += item.unique_bytes;
        self.entries.push_back((request, item));
    }
}

#[derive(Default)]
struct Bank {
    known: u128,
    templates: BTreeMap<usize, Geometry>,
    bytes: usize,
}

#[derive(Default)]
struct Frame {
    bytes: usize,
    draws: usize,
}

impl Frame {
    fn fits(used: usize, cost: usize, cap: usize) -> bool {
        // A single unanticipated oversized mesh must make progress. Tests
        // guard against such assets in all supported content families.
        used == 0 || used + cost <= cap
    }

    fn upload(
        &mut self,
        meshes: &mut Assets<Mesh>,
        bank: &mut Bank,
        stand: &mut Stand,
        resident: &mut Resident,
    ) -> bool {
        while let Some(part) = stand.parts.last() {
            // Several workers can see a cold prototype before any upload
            // has returned. Only one of them can publish its handle.
            if let Kind::Shared(template) = part.kind
                && bank.known & template.bit() != 0
            {
                stand.parts.pop();
                continue;
            }
            if !Self::fits(self.bytes, part.bytes, FRAME_BYTES) {
                return false;
            }
            let part = stand.parts.pop().expect("part already inspected");
            self.bytes += part.bytes;
            let geometry = Geometry {
                mesh: meshes.add(part.mesh),
                bounds: part.bounds,
            };
            if let Kind::Shared(template) = part.kind {
                bank.known |= template.bit();
                bank.bytes += part.bytes;
                bank.templates.insert(template.0, geometry);
            } else {
                resident.unique_bytes += part.bytes;
                resident.batches.push(Draw {
                    geometry,
                    pose: Transform::IDENTITY,
                    crown: matches!(part.kind, Kind::Crown),
                });
            }
        }
        resident.instances += stand.stems.len();
        // Same mesh + same opaque or masked material = one Bevy batch.
        // Each transform retains a separate frustum test in camera space.
        // https://bevy.org/examples/shaders/automatic-instancing/
        for stem in stand.stems.drain(..) {
            let mut geometry = bank.templates[&stem.template.0].clone();
            geometry.bounds.half_extents +=
                bevy::math::Vec3A::splat(stands::WIND_MARGIN / stem.pose.scale.y);
            resident.batches.push(Draw {
                geometry,
                pose: stem.pose,
                crown: true,
            });
        }
        true
    }
}

struct Flight {
    request: Request,
    job: Option<Task<Stand>>,
    incoming: Stand,
    assets: Resident,
}

impl Flight {
    fn ready(
        &mut self,
        mesh: &mut Assets<Mesh>,
        bank: &mut Bank,
        frame: &mut Frame,
        old: usize,
    ) -> bool {
        if let Some(job) = self.job.as_mut() {
            let Some(stand) = block_on(poll_once(job)) else {
                return false;
            };
            self.incoming = stand;
            self.job = None;
        }
        if !frame.upload(mesh, bank, &mut self.incoming, &mut self.assets) {
            return false;
        }
        let count = self.assets.batches.len() + old;
        if !Frame::fits(frame.draws, count, FRAME_DRAWS) {
            return false;
        }
        frame.draws += count;
        true
    }
}

#[derive(Default)]
struct Report {
    start: Option<Instant>,
    bytes: usize,
    peak: usize,
}

#[derive(Default)]
pub(crate) struct Wood {
    center: Option<(u64, Tile)>,
    tiles: BTreeMap<Key, Visible>,
    pending: VecDeque<Request>,
    retiring: Vec<Key>,
    flights: Vec<Flight>,
    recent: Recent,
    bank: Bank,
    report: Report,
}

fn priority(((origin, layer), _): Request, eye: Tile) -> (Layer, i32) {
    let extent = if layer == Layer::Land { SIDE - 1 } else { 0 };
    let gap = |x: i32| x - x.clamp(0, extent);
    let dx = gap(eye.0 - origin.0);
    let dz = gap(eye.1 - origin.1);
    // Establish the skyline and every support sheet before spending an
    // upload slot on fine foliage. Subsequent crossings reuse all land.
    (layer, dx * dx + dz * dz)
}

fn owns(eye: P, center: Tile) -> bool {
    // Hysteresis keeps a walk along a survey seam from trading pages
    // back and forth for a few centimetres of head movement.
    let d = eye - region::corner(center);
    let inside = |x| (-5. ..region::SIZE + 5.).contains(&x);
    inside(d.x) && inside(d.z)
}

impl Wood {
    fn move_to(&mut self, commands: &mut Commands, eye: P, seed: u64) {
        let initial = self.center.is_none_or(|(old, _)| old != seed);
        let center = region::key(eye);
        self.center = Some((seed, center));
        commands.remove_resource::<Ready>();
        self.report = Report {
            start: Some(Instant::now()),
            ..Default::default()
        };
        if initial {
            // A different world can never reference the old handles.
            for (_, tile) in std::mem::take(&mut self.tiles) {
                for entity in tile.entities {
                    commands.entity(entity).despawn();
                }
            }
            self.bank = Bank::default();
            self.recent = Recent::default();
        }
        let mut wanted = layout(seed, center);
        // Recompute if the player turns back before retirement completes.
        // Pop vegetation first. Its supporting sheets disappear last.
        self.retiring = self
            .tiles
            .keys()
            .copied()
            .filter(|key| !wanted.contains_key(key))
            .collect();
        self.retiring.sort_unstable_by_key(|&(_, layer)| layer);
        wanted.retain(|key, patch| self.tiles.get(key).is_none_or(|live| live.patch != *patch));
        // Drop only stale work. This includes a pending upgrade if the
        // player doubles back while the prior detail is still visible.
        self.flights.retain(|flight| {
            let (key, patch) = flight.request;
            !initial && wanted.get(&key) == Some(&patch) && wanted.remove(&key).is_some()
        });
        self.pending = wanted.into_iter().collect();
        self.pending
            .make_contiguous()
            .sort_by_key(|&r| priority(r, center));
    }

    fn retire(&mut self, commands: &mut Commands, frame: &mut Frame) {
        while let Some(&key) = self.retiring.last() {
            let cost = self.tiles[&key].entities.len();
            if !Frame::fits(frame.draws, cost, FRAME_DRAWS) {
                break;
            }
            frame.draws += cost;
            self.retiring.pop();
            let old = self.tiles.remove(&key).unwrap();
            for entity in old.entities {
                commands.entity(entity).despawn();
            }
            self.recent.insert((key, old.patch), old.assets);
        }
    }

    fn launch(&mut self, seed: u64) {
        let mut slots = WORK_SLOTS
            - self
                .flights
                .iter()
                .map(|f| work(f.request.1))
                .sum::<usize>();
        while let Some(&request) = self.pending.front() {
            let ((origin, _), patch) = request;
            if slots < work(patch) {
                break;
            }
            self.pending.pop_front();
            slots -= work(patch);
            let loaded = self.bank.known;
            let cached = self.recent.take(request);
            let job = cached.is_none().then(|| {
                AsyncComputeTaskPool::get()
                    .spawn(async move { stands::prepare(seed, origin, patch, loaded) })
            });
            self.flights.push(Flight {
                request,
                job,
                assets: cached.unwrap_or_default(),
                incoming: Stand::default(),
            });
        }
    }

    fn publish(&mut self, commands: &mut Commands, cover: &Cover, flight: Flight) {
        let (cell, patch) = flight.request;
        let assets = flight.assets;
        let entities = assets
            .batches
            .iter()
            .map(|draw| {
                let material = if draw.crown { &cover.1 } else { &cover.0 };
                commands
                    .spawn((
                        Mesh3d(draw.geometry.mesh.clone()),
                        MeshMaterial3d(material.clone()),
                        draw.pose,
                        draw.geometry.bounds,
                    ))
                    .id()
            })
            .collect();
        if let Some(old) = self.tiles.insert(
            cell,
            Visible {
                patch,
                assets,
                entities,
            },
        ) {
            for entity in old.entities {
                commands.entity(entity).despawn();
            }
            self.recent.insert((cell, old.patch), old.assets);
        }
    }

    fn advance(
        &mut self,
        commands: &mut Commands,
        cover: &Cover,
        meshes: &mut Assets<Mesh>,
        seed: u64,
    ) -> Frame {
        self.launch(seed);
        let mut frame = Frame::default();
        let mut i = 0;
        while i < self.flights.len() {
            let (key @ (tile, layer), _) = self.flights[i].request;
            // A small stand can finish before its much larger parent sheet.
            // Never show floating trunks, even on a completely cold start.
            let supported =
                layer == Layer::Land || self.tiles.contains_key(&(sheet_origin(tile), Layer::Land));
            let old = self.tiles.get(&key).map_or(0, |r| r.entities.len());
            if supported && self.flights[i].ready(meshes, &mut self.bank, &mut frame, old) {
                let flight = self.flights.remove(i);
                self.publish(commands, cover, flight);
            } else {
                i += 1;
            }
        }
        self.retire(commands, &mut frame);
        self.launch(seed);
        frame
    }

    fn settle(&mut self, commands: &mut Commands, tick: u64, frame: Frame) {
        self.report.bytes += frame.bytes;
        self.report.peak = self.report.peak.max(frame.bytes);
        if self.pending.is_empty()
            && self.flights.is_empty()
            && self.retiring.is_empty()
            && let Some(start) = self.report.start.take()
        {
            commands.insert_resource(Ready);
            if std::env::var("LAB_FRAME_COST").as_deref() == Ok("1") {
                let (_, (x, z)) = self.center.unwrap();
                let active = self.bank.bytes
                    + self
                        .tiles
                        .values()
                        .map(|r| r.assets.unique_bytes)
                        .sum::<usize>();
                let instances = self
                    .tiles
                    .values()
                    .map(|r| r.assets.instances)
                    .sum::<usize>();
                println!(
                    "stream tick={tick} center={x},{z} ready_ms={:.2} uploaded_bytes={} peak_frame_bytes={} cache_hits={} instances={instances} models={} active_bytes={active} cache_bytes={}",
                    start.elapsed().as_secs_f64() * 1000.,
                    self.report.bytes,
                    self.report.peak,
                    self.recent.hits,
                    self.bank.templates.len(),
                    self.recent.bytes
                );
            }
        }
    }
}

pub(crate) fn update(
    mut commands: Commands,
    g: Res<Game>,
    cover: Res<Cover>,
    mut meshes: ResMut<Assets<Mesh>>,
    mut wood: Local<Wood>,
) {
    let seed = g.map.seed;
    let eye = p(g.eye.x, -g.eye.z);
    let wood = &mut *wood;
    if !wood
        .center
        .is_some_and(|(old, cell)| old == seed && owns(eye, cell))
    {
        wood.move_to(&mut commands, eye, seed);
    }
    if wood.report.start.is_none() {
        return;
    }
    let frame = wood.advance(&mut commands, &cover, &mut meshes, seed);
    wood.settle(&mut commands, g.view.tick, frame);
}

#[cfg(test)]
mod tests;

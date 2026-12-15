//! A repeating leaf wash for the outer mantle and the darker, interior canopy.
//! One channel carries coverage. The other holds the light across each fold.
const N: i32 = 512;
type Pixel = [u8; 2];

struct Seed(u64);
impl Seed {
    fn pick(&mut self, low: i32, high: i32) -> i32 {
        self.0 = wire::stream(self.0, 53);
        low + (self.0 % (high - low + 1) as u64) as i32
    }
}

// Draw a curved leaf by distance along its stem and perpendicular to the vein.
// Fixed-point coordinates and toroidal addressing keep every host and edge alike.
fn leaf(
    field: &mut [Pixel],
    [x, y]: [i32; 2],
    [dx, dy]: [i32; 2],
    curl: i32,
    width: i32,
    value: i32,
) {
    let length2 = dx * dx + dy * dy;
    if length2 < 4 {
        return;
    }
    let reach = dx.abs().max(dy.abs()) / 2 + 1;
    for j in dy.min(0) - reach..=dy.max(0) + reach {
        for i in dx.min(0) - reach..=dx.max(0) + reach {
            let dot = dx * i + dy * j;
            if dot < 0 || dot >= length2 {
                continue;
            }
            let t = dot * 256 / length2;
            let belly = t * (256 - t) / 64;
            let cross = (dx * j - dy * i) * 256 / length2 - curl * belly / 256;
            let half = width * belly / 256;
            if cross.abs() > half {
                continue;
            }
            let fold = if cross.abs() <= 4 {
                43
            } else if cross < 0 {
                11
            } else {
                -16
            };
            let rim = if half - cross.abs() < 5 { 22 } else { 0 };
            let shade = value - 54 + t / 3 + fold + rim;
            let p = (x + i).rem_euclid(N) + N * (y + j).rem_euclid(N);
            field[p as usize] = [255, shade.clamp(16, 249) as u8];
        }
    }
}

fn texture(seed: u64, shoots: usize) -> Vec<Pixel> {
    let mut field = vec![[0, 44]; (N * N) as usize];
    for shoot in 0..shoots {
        let mut r = Seed(wire::stream(seed, shoot as u64));
        let (x, y) = (r.pick(0, N - 1), r.pick(0, N - 1));
        let hand = if r.pick(0, 1) == 1 { 1 } else { -1 };
        let (dx, dy) = (hand * r.pick(28, 59), r.pick(-44, 66));
        let flush = r.pick(104, 184);
        let bend = r.pick(-23, 23);
        leaf(&mut field, [x, y], [dx, dy], bend, 5, 52);
        // Take the attachment and tangent from the same curved rachis.
        // Stagger the opposite blades. A shorter new pair opens at the tip.
        for j in 0..12 {
            let side = if j % 2 == 0 { 1 } else { -1 };
            let step = (j * 9 + r.pick(0, 3)).min(99);
            let offset = bend * step * (100 - step) / 6400;
            let start = [
                x + (dx * step - dy * offset) / 100,
                y + (dy * step + dx * offset) / 100,
            ];
            let turn = bend * (100 - 2 * step) / 64;
            let (tx, ty) = (dx - dy * turn / 100, dy + dx * turn / 100);
            let along = r.pick(22, 43);
            let out = side * (r.pick(32, 50) - j * 2);
            let blade = [
                (tx * along - ty * out) / 100,
                (ty * along + tx * out) / 100 + r.pick(-2, 5),
            ];
            let value = flush + j * 3 + r.pick(-23, 12);
            leaf(
                &mut field,
                start,
                blade,
                side * r.pick(9, 38),
                r.pick(40, 67),
                value,
            );
        }
    }
    field
}

#[path = "../tile.rs"]
mod tile;
fn mip_chain(field: Vec<Pixel>) -> Vec<u8> {
    tile::mip_chain(b"MILLl001", field)
}

pub fn build() {
    let mut args = std::env::args().skip(1);
    let path = args.next().expect("usage: leafage OUTPUT SEED SHOOTS");
    let seed = args.next().unwrap().parse().unwrap();
    let shoots = args.next().unwrap().parse().unwrap();
    assert!((72..=312).contains(&shoots), "Choose 72 to 312 shoots");
    let field = texture(seed, shoots);
    let cover = field.iter().filter(|p| p[0] > 0).count() * 100 / field.len();
    eprintln!("{shoots} shoots, {cover}% coverage");
    assert!(
        (44..=82).contains(&cover),
        "Adjust shoot count to leave room for overlapping sprays"
    );
    let data = mip_chain(field);
    assert_eq!(data.len(), 699090);
    std::fs::write(path, data).unwrap();
}

#[test]
fn spray_wraps_and_preserves_average_coverage() {
    let mut field = vec![[0, 44]; (N * N) as usize];
    leaf(&mut field, [N - 5, N - 5], [26, 26], 0, 64, 125);
    assert_eq!(field[0][0], 255);
    let field = texture(7143, 148);
    let cover = field.iter().map(|p| p[0] as u32).sum::<u32>() / field.len() as u32;
    let bytes = mip_chain(field);
    assert_eq!(bytes.len(), 699090);
    assert!(cover.abs_diff(bytes[bytes.len() - 34] as u32) < 5);
}

#[test]
fn new_shoots_break_the_edge_without_losing_the_far_crown() {
    for seed in [7143, 739142, 1749013] {
        let field = texture(seed, 148);
        assert_eq!(field, texture(seed, 148));
        let cover = field.iter().filter(|p| p[0] > 0).count() as f32 / field.len() as f32;
        let bytes = mip_chain(field);
        let distant = bytes[bytes.len() - 34] as f32 / 255.;
        println!("seed {seed}: cover {cover:.3}, last mip {distant:.3}");
        assert!((0.56..0.76).contains(&cover));
        assert!((cover - distant).abs() < 0.02);
    }
}

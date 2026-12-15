//! Estimate course visibility every 4 m on the baked trade route. The full
//! voyage audit independently measures the player's actual position and gaze.
//! cargo run --release --locked -p tools --example approaches [SEED …]
#[path = "../src/sight.rs"]
mod sight;
use wire::{region, tracks, valley, worlds};

fn main() {
    let args = std::env::args()
        .skip(1)
        .map(|s| s.parse().expect("u64 seed"))
        .collect::<Vec<u64>>();
    let seeds = if args.is_empty() {
        worlds::installed()
    } else {
        &args
    };
    println!("seed\troad\tdistance\tx\tz\tyaw\tstone\tlayers\tband\tdeepest\tcourses");
    for &seed in seeds {
        worlds::try_slot(seed).expect("world must be compiled");
        let scene = sight::Landscape::new(seed);
        let mouth = valley::gates(seed)[0].center;
        let mut next = 0.;
        let mut arc = 0.;
        for pair in tracks::road(seed).windows(2) {
            let (a, b) = (pair[0], pair[1]);
            let step = b - a;
            let span = a.dist(b);
            let yaw = step.yaw();
            while next < arc + span {
                let q = a + step * ((next - arc) / span);
                let result = scene.trace(q, region::height(seed, q.x, q.z) + 1.6, yaw);
                println!(
                    "{seed}\t{next:.0}\t{:.2}\t{:.2}\t{:.2}\t{yaw:.3}\t{}\t{}\t{}\t{}\t{}",
                    q.dist(mouth),
                    q.x,
                    q.z,
                    result.occupied,
                    result.layered,
                    result.contiguous,
                    result.deepest,
                    result.courses
                );
                next += 4.;
            }
            arc += span;
        }
    }
}

//! Films run on the compositor clock. Render the same queue priming and
//! underrun fades as the device, even when the machine has no physical sink.
use super::{Pcm, RATE, output};
use std::{
    env,
    fs::File,
    io::{self, BufWriter, Write},
    sync::mpsc::{SyncSender, sync_channel},
    time::{Instant, SystemTime},
};

pub(super) struct Capture {
    file: BufWriter<File>,
    playback: Option<Playback>,
    report_first_block: bool,
}
struct Playback {
    origin: Instant,
    frames: u64,
    tx: SyncSender<Pcm>,
    sample: Box<dyn FnMut() -> [f32; 2]>,
}
impl Capture {
    pub fn start() -> Option<Self> {
        let path = env::var_os("LAB_AUDIO")?;
        let file = File::create(path)
            .inspect_err(|e| eprintln!("audio capture unavailable: {e}"))
            .ok()?;
        let playback = env::var_os("LAB_AUDIO_CLOCK").map(|_| {
            let (tx, rx) = sync_channel(4);
            let origin = Instant::now();
            println!(
                "audio_start={:.6}",
                SystemTime::now()
                    .duration_since(SystemTime::UNIX_EPOCH)
                    .unwrap()
                    .as_secs_f64()
            );
            Playback {
                origin,
                frames: 0,
                tx,
                sample: Box::new(output::source(rx)),
            }
        });
        Some(Self {
            file: BufWriter::new(file),
            playback,
            report_first_block: env::var("LAB_FRAME_COST").as_deref() == Ok("1"),
        })
    }
    pub fn push(&mut self, block: Pcm) -> io::Result<()> {
        let Some(p) = &mut self.playback else {
            self.file.write_all(&block)?;
            if self.report_first_block {
                self.file.flush()?;
                println!("lab_mix rate={RATE} channels=2 frames={}", block.len() / 4);
                self.report_first_block = false;
            }
            return Ok(());
        };
        let now = (p.origin.elapsed().as_secs_f64() * RATE as f64) as u64;
        while p.frames < now {
            for x in (p.sample)() {
                self.file
                    .write_all(&((x * 32768.).round() as i16).to_le_bytes())?;
            }
            p.frames += 1;
        }
        let _ = p.tx.try_send(block);
        Ok(())
    }
}

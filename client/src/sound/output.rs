use super::{FRAMES, Pcm, RATE};
use cpal::{
    FromSample, SampleFormat, SizedSample,
    traits::{DeviceTrait, HostTrait, StreamTrait},
};
use std::sync::mpsc::{self, Receiver, SyncSender};

pub(super) struct Output {
    tx: SyncSender<Pcm>,
    _stream: cpal::Stream,
}

impl Output {
    pub fn start() -> Option<Self> {
        let device = cpal::default_host().default_output_device()?;
        let config = device.default_output_config().ok()?;
        let (tx, rx) = mpsc::sync_channel(4);
        let stream = match config.sample_format() {
            SampleFormat::F32 => stream::<f32>,
            SampleFormat::I16 => stream::<i16>,
            SampleFormat::U16 => stream::<u16>,
            SampleFormat::I32 => stream::<i32>,
            SampleFormat::F64 => stream::<f64>,
            _ => return None,
        }(&device, &config.config(), rx)
        .ok()?;
        stream.play().ok()?;
        Some(Self {
            tx,
            _stream: stream,
        })
    }

    pub fn play(&self, pcm: Pcm) {
        // A suspended audio device must never stall the network thread.
        let _ = self.tx.try_send(pcm);
    }
}

// Allow one reply of jitter. After a longer stall, ramp down, then reprime
// before ramping up. The callback never waits for the network or file I/O.
pub(super) fn source(rx: Receiver<Pcm>) -> impl FnMut() -> [f32; 2] {
    let mut block = [0; FRAMES * 4];
    let mut index = FRAMES;
    let mut wait = 0;
    let mut playing = false;
    let mut gain = 0_f32;
    let mut sample = [0.; 2];
    move || {
        if wait == 0 && index == FRAMES {
            if let Ok(next) = rx.try_recv() {
                block = next;
                index = 0;
                if !playing {
                    wait = FRAMES;
                    playing = true;
                }
            } else {
                playing = false;
                wait = FRAMES / 4;
            }
        }
        if wait > 0 {
            wait -= 1;
            gain = (gain - 0.005).max(0.);
        } else {
            sample = [0, 2].map(|offset| {
                let i = index * 4 + offset;
                i16::from_le_bytes([block[i], block[i + 1]]) as f32 / 32768.
            });
            index += 1;
            gain = (gain + 0.005).min(1.);
        }
        sample.map(|x| x * gain)
    }
}

fn stream<T: SizedSample + FromSample<f32>>(
    device: &cpal::Device,
    config: &cpal::StreamConfig,
    rx: Receiver<Pcm>,
) -> Result<cpal::Stream, cpal::BuildStreamError> {
    let channels = config.channels as usize;
    let ratio = RATE as f64 / config.sample_rate.0 as f64;
    let mut next = source(rx);
    let mut phase = 1.;
    let mut a = [0.; 2];
    let mut b = [0.; 2];
    device.build_output_stream(
        config,
        move |out: &mut [T], _| {
            for frame in out.chunks_exact_mut(channels) {
                // Linear conversion for devices running at e.g. 44.1 kHz.
                while phase >= 1. {
                    a = b;
                    b = next();
                    phase -= 1.;
                }
                let [l, r] = [0, 1].map(|i| a[i] + (b[i] - a[i]) * phase as f32);
                phase += ratio;
                if channels == 1 {
                    frame[0] = T::from_sample((l + r) * 0.5);
                } else {
                    frame[0] = T::from_sample(l);
                    frame[1] = T::from_sample(r);
                    frame[2..].fill(T::EQUILIBRIUM);
                }
            }
        },
        |e| eprintln!("audio output stopped: {e}"),
        None,
    )
}

#[test]
fn playback_decodes_stereo_and_fades_across_a_stall() {
    let (tx, rx) = mpsc::sync_channel(2);
    let mut pcm = [0; FRAMES * 4];
    pcm.as_chunks_mut::<4>().0.fill([0, 64, 0, 224]);
    let mut next = source(rx);
    for _ in 0..2 {
        tx.try_send(pcm).unwrap();
        for _ in 0..FRAMES {
            assert_eq!(next(), [0.; 2]);
        }
        let mut last = [0.; 2];
        for _ in 0..FRAMES {
            last = next();
        }
        assert_eq!(last, [0.5, -0.25]);
        assert!(next()[0] > 0.49);
        for _ in 1..FRAMES / 4 {
            last = next();
        }
        assert_eq!(last, [0.; 2]);
    }
}

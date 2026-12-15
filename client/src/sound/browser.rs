use super::Pcm;
use wasm_bindgen::prelude::*;

#[wasm_bindgen]
extern "C" {
    #[wasm_bindgen(js_namespace = window, js_name = labAudio)]
    fn enqueue(block: &[u8]);
}

pub(super) struct Output;

impl Output {
    pub(super) fn start() -> Option<Self> {
        Some(Self)
    }

    pub(super) fn play(&self, block: Pcm) {
        enqueue(&block);
    }
}

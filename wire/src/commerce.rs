//! Last trading years before the expedition. The authority owns purchases,
//! visitors and remaining stock after the first crew arrives.
use crate::{P, worlds};
use std::sync::OnceLock;

pub mod format;
pub use format::{Berth, Channel, Counter, Economy, Ledger, Port, Season, YEARS};

pub(crate) static BUNDLED: &[u8] = include_bytes!("../../content/current/commerce.pack");

/// The resident assigned by the latest census and the farm survey.
/// Visiting sailors do not borrow a resident ashore.
pub fn attendant(seed: u64) -> Option<usize> {
    page(seed).duty.attendant
}

/// Surveyed street walk from the assigned home approach through the
/// seller's standing place, inclusive. Empty when no resident serves.
pub fn to_counter(seed: u64) -> &'static [P] {
    &page(seed).duty.walk
}

pub fn site(seed: u64) -> &'static Port {
    &page(seed).port
}

fn page(seed: u64) -> &'static format::Page {
    static BANK: OnceLock<Vec<format::Page>> = OnceLock::new();
    let index = worlds::slot(seed);
    &BANK.get_or_init(|| {
        let data = crate::content::read("commerce", BUNDLED, format::MAGIC, format::LIMIT)
            .expect("load the trading years with the matching settlement");
        assert!(
            crate::content::compatible("commerce", &data, BUNDLED),
            "incompatible trading years"
        );
        format::pages(&data, worlds::installed())
    })[index]
}

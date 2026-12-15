//! Local play only. The simulation receives a typed, validated change at the tick boundary.
use domain::{PACKS, Rules};
use std::{fs, sync::mpsc, thread, time::Duration};

fn snapshot() -> std::io::Result<Vec<String>> {
    PACKS
        .iter()
        .map(|(path, _)| fs::read_to_string(format!("domain/{path}")))
        .collect()
}

pub(super) fn watch() -> mpsc::Receiver<Rules> {
    let (send, recv) = mpsc::sync_channel(1);
    thread::spawn(move || {
        let mut last = vec![];
        loop {
            if let Ok(current) = snapshot()
                && current != last
            {
                let rows: Vec<_> = PACKS
                    .iter()
                    .zip(&current)
                    .map(|(&(path, _), text)| (path, text.as_str()))
                    .collect();
                match Rules::read(&rows) {
                    Ok(rules) => {
                        if send.send(rules).is_err() {
                            break;
                        }
                    }
                    Err(e) => eprintln!("Keeping last good packs. {e}"),
                }
                last = current;
            }
            thread::sleep(Duration::from_millis(500));
        }
    });
    recv
}

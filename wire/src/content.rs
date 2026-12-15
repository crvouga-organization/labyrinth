//! Immutable release payloads. A supplied release is never mixed with the bundled one.
use std::borrow::Cow;

pub fn read(
    name: &str,
    bundled: &'static [u8],
    format: &[u8; 8],
    limit: usize,
) -> Result<Cow<'static, [u8]>, String> {
    use std::io::Read;
    let fail = |s: &str| {
        format!(
            "{name}.pack: {s}. Verify the selected release with python3 tools/content.py check --out DIR"
        )
    };
    let mut data = if let Some(root) = std::env::var_os("LAB_CONTENT") {
        let mut buf = Vec::new();
        std::fs::File::open(std::path::Path::new(&root).join(format!("{name}.pack")))
            .and_then(|f| f.take(limit as u64 + 1).read_to_end(&mut buf))
            .map_err(|e| fail(&e.to_string()))?;
        Cow::Owned(buf)
    } else {
        Cow::Borrowed(bundled)
    };
    if data.len() > limit || data.len() <= 40 || !data.starts_with(format) {
        return Err(fail("incompatible header or size"));
    }
    let end = data.len() - 32;
    if blake3::hash(&data[..end]).as_bytes() != &data[end..] {
        return Err(fail("checksum failed"));
    }
    Ok(match data {
        Cow::Borrowed(bytes) => Cow::Borrowed(&bytes[8..end]),
        Cow::Owned(ref mut bytes) => {
            bytes.truncate(end);
            bytes.drain(..8);
            data
        }
    })
}

#[test]
fn corrupt_release_is_rejected() {
    assert!(
        read(
            "houses",
            b"MILLh0010000000000000000000000000000000000000000",
            b"MILLh001",
            100
        )
        .is_err()
    );
}

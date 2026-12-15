//! Immutable release payloads. A generated chart supplies every seed-specific bank together.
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
    let mut data = if let Some(bytes) = crate::chart::bank(name)? {
        Cow::Borrowed(bytes)
    } else if let Some(root) = std::env::var_os("LAB_CONTENT") {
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

/// All geometry must belong to the one survey selected before the first lookup.
/// Static resources still use the release verification path.
pub fn compatible(name: &str, body: &[u8], bundled: &[u8]) -> bool {
    let bytes = match crate::chart::bank(name) {
        Ok(Some(bytes)) => bytes,
        Ok(None) => bundled,
        Err(_) => return false,
    };
    bytes.len() > 40 && body == &bytes[8..bytes.len() - 32]
}

/// A reader holding immutable slices for the lifetime of a room calls this
/// from its OnceLock. External development bundles are retained exactly once.
pub fn resident(
    name: &str,
    bundled: &'static [u8],
    format: &[u8; 8],
    limit: usize,
) -> Result<&'static [u8], String> {
    let data = read(name, bundled, format, limit)?;
    if !compatible(name, &data, bundled) {
        return Err(format!(
            "{name}.pack disagrees with the active world survey"
        ));
    }
    Ok(match data {
        Cow::Borrowed(bytes) => bytes,
        Cow::Owned(bytes) => Box::leak(bytes.into_boxed_slice()),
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

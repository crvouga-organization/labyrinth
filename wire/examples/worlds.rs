//! Establish one ordered list of full-width IDs for every dependent compiler.
use wire::worlds::format;

fn main() -> Result<(), Box<dyn std::error::Error>> {
    let mut args = std::env::args().skip(1);
    let output = args.next().ok_or("usage: worlds OUTPUT ID [ID ...]")?;
    let ids = args
        .map(|x| x.parse::<u64>())
        .collect::<Result<Vec<_>, _>>()?;
    std::fs::write(output, format::encode(&ids)?)?;
    Ok(())
}

#[test]
fn no_alias_or_renumbering() {
    assert!(format::validate(&[0, 1, 32, 33, 1 << 63, u64::MAX]).is_ok());
    for ids in [&[][..], &[22, 22], &[1024, 1], &[0; 257]] {
        assert!(format::validate(ids).is_err());
    }
}

//! Install only a complete signed file set. Never unpack over a running version.
use crate::channel::{self, Package, Release, Source};
use anyhow::{Context, Result, ensure};
use std::{
    collections::BTreeSet,
    env::consts::EXE_SUFFIX,
    fs::{self, File},
    io::{self, Read, Seek},
    path::{Path, PathBuf},
};

pub fn binary(name: &str) -> String {
    format!("bin/{name}{EXE_SUFFIX}")
}

fn safe_name(name: &str) -> bool {
    ["client", "server", "launcher"]
        .iter()
        .any(|x| name == binary(x))
        || (name.starts_with("client/assets/")
            && name.split('/').all(|part| {
                !part.is_empty()
                    && !part.starts_with('.')
                    && !part.ends_with('.')
                    && part
                        .bytes()
                        .all(|c| c.is_ascii_alphanumeric() || b".-_".contains(&c))
            }))
}

fn collect(dir: &Path, parent: &Path, paths: &mut BTreeSet<String>) -> Result<()> {
    for entry in dir.read_dir()? {
        let entry = entry?;
        let kind = entry.file_type()?;
        if kind.is_dir() {
            collect(&entry.path(), parent, paths)?;
        } else {
            ensure!(kind.is_file(), "unexpected link inside the application");
            let name = entry
                .path()
                .strip_prefix(parent)?
                .to_str()
                .context("invalid package file")?
                .replace('\\', "/");
            ensure!(paths.insert(name), "duplicate file");
        }
    }
    Ok(())
}

fn validate(dir: &Path, package: &Package) -> Result<()> {
    let mut actual = BTreeSet::new();
    collect(dir, dir, &mut actual)?;
    for name in ["client", "server", "launcher"] {
        ensure!(actual.contains(&binary(name)), "missing {name} executable");
    }
    ensure!(
        actual.contains("client/assets/gouache.wgsl"),
        "missing game materials"
    );
    actual.remove("channel.json");
    ensure!(
        actual.iter().eq(package.files.keys()),
        "unexpected or missing game files"
    );
    for (name, expected) in &package.files {
        ensure!(safe_name(name), "unsafe archive path");
        expected
            .check(File::open(dir.join(name))?)
            .with_context(|| format!("damaged {name}"))?;
    }
    Ok(())
}

pub fn installed(dir: &Path, id: u64, source: &impl Source) -> Result<Release> {
    ensure!(
        dir.symlink_metadata()?.is_dir(),
        "missing version directory"
    );
    let mut proof = vec![];
    File::open(dir.join("channel.json"))?
        .take(channel::PROOF_LIMIT + 1)
        .read_to_end(&mut proof)?;
    let release = channel::verify(&proof, source)?;
    ensure!(release.id == id, "release number mismatch");
    validate(dir, release.native())?;
    Ok(release)
}

pub fn stage(
    versions: &Path,
    release: &Release,
    proof: &[u8],
    payload: impl Read,
) -> Result<PathBuf> {
    let package = release.native();
    let mut zip = tempfile::tempfile_in(versions)?;
    io::copy(&mut payload.take(package.archive.bytes + 1), &mut zip)?;
    zip.rewind()?;
    package.archive.check(&mut zip)?;
    zip.rewind()?;
    let mut archive = zip::ZipArchive::new(zip)?;
    ensure!(
        archive.len() == package.files.len(),
        "archive file count mismatch"
    );
    let staging = tempfile::Builder::new()
        .prefix("staging-")
        .tempdir_in(versions)?;
    for i in 0..archive.len() {
        let mut file = archive.by_index(i)?;
        let name = file.name()?;
        ensure!(
            file.is_file() && !file.is_symlink() && safe_name(&name),
            "invalid archive entry"
        );
        let entry = package
            .files
            .get(name.as_ref())
            .context("unexpected entry")?;
        ensure!(entry.bytes == file.size(), "unexpected unpacked size");
        let path = staging.path().join(name.as_ref());
        fs::create_dir_all(path.parent().unwrap())?;
        let mut output = File::create_new(&path)?;
        let len = io::copy(&mut file.by_ref().take(entry.bytes + 1), &mut output)?;
        ensure!(len == entry.bytes, "incomplete archive entry");
        #[cfg(unix)]
        if path.starts_with(staging.path().join("bin")) {
            use std::os::unix::fs::PermissionsExt;
            output.set_permissions(fs::Permissions::from_mode(0o755))?;
        }
        output.sync_all()?;
    }
    validate(staging.path(), package)?;
    let mut receipt = File::create_new(staging.path().join("channel.json"))?;
    io::Write::write_all(&mut receipt, proof)?;
    receipt.sync_all()?;
    drop(receipt);
    #[cfg(unix)]
    File::open(staging.path())?.sync_all()?;
    let target = versions.join(release.id.to_string());
    // A previously interrupted pointer write may have left a complete copy.
    // A damaged version is never selected as a running application.
    if target.exists() {
        let old = tempfile::Builder::new()
            .prefix("staging-")
            .tempdir_in(versions)?;
        fs::rename(&target, old.path().join("discard"))?;
    }
    fs::rename(staging.path(), &target)?;
    #[cfg(unix)]
    File::open(versions)?.sync_all()?;
    Ok(target)
}

#[cfg(test)]
#[test]
fn only_bundled_assets_and_native_programs() {
    for bad in [
        "",
        "client/../evil",
        "client/assets/../evil",
        "client/assets//x",
        "/client",
        "client/assets/x:y",
        "update.dll",
        "client/assets/a\\b",
    ] {
        assert!(!safe_name(bad), "{bad}");
    }
    assert!(safe_name(&binary("server")));
    assert!(safe_name("client/assets/packs/brook/flight/model.glb"));
}

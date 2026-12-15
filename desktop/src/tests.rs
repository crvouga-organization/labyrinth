//! Ephemeral signing keys and local archives exist in this test target only.
//! Production always verifies the pinned workflow through Sigstore.
use super::{
    channel::{self, Blob, Production, Source},
    driver,
    install::{Install, UpdateCheck},
    package::binary,
    session::Destination,
};
use anyhow::{Context, Result, ensure};
use ring::{
    rand::SystemRandom,
    signature::{self, Ed25519KeyPair, KeyPair},
};
use serde_json::{Value, json};
use std::{
    collections::BTreeMap,
    fs::{self, File},
    io::{self, Read},
    path::{Path, PathBuf},
    sync::mpsc,
    thread,
    time::Duration,
};

struct Local {
    proof: Vec<u8>,
    key: Vec<u8>,
    archive: PathBuf,
}

impl Source for Local {
    fn channel(&self) -> Result<Vec<u8>> {
        Ok(self.proof.clone())
    }
    fn download(&self, _id: u64) -> Result<Box<dyn Read>> {
        Ok(Box::new(File::open(&self.archive)?))
    }
    fn authenticate(&self, message: &[u8], bundle: Value) -> Result<()> {
        let signature: Vec<u8> = serde_json::from_value(bundle)?;
        signature::UnparsedPublicKey::new(&signature::ED25519, &self.key)
            .verify(message, &signature)
            .map_err(|_| anyhow::anyhow!("signature mismatch"))
    }
}

fn build(tmp: &Path, id: u64, protocol: u32, paths: BTreeMap<String, PathBuf>) -> Result<Local> {
    let archive = tmp.join(format!("game-{id}.zip"));
    let mut writer = zip::ZipWriter::new(File::create(&archive)?);
    let mut files = BTreeMap::new();
    for (name, path) in paths {
        // Exercise the production decompressor on assets and tiny fixtures.
        // Avoid recompressing gigabytes of local executables on every trial.
        let method = if path.metadata()?.len() < 1 << 20 {
            zip::CompressionMethod::Deflated
        } else {
            zip::CompressionMethod::Stored
        };
        writer.start_file(
            &name,
            zip::write::SimpleFileOptions::default().compression_method(method),
        )?;
        io::copy(&mut File::open(&path)?, &mut writer)?;
        files.insert(name, Blob::measure(File::open(&path)?)?);
    }
    drop(writer.finish()?);
    let manifest = json!({"format":1, "id":id, "revision":"a".repeat(40), "content":"b".repeat(64),
        "protocol":protocol, "platforms":{ (channel::platform()): {
            "files":files, "archive": Blob::measure(File::open(&archive)?)?
        }}
    })
    .to_string();
    static KEY: std::sync::OnceLock<Ed25519KeyPair> = std::sync::OnceLock::new();
    let pair = KEY.get_or_init(|| {
        let key = Ed25519KeyPair::generate_pkcs8(&SystemRandom::new()).unwrap();
        Ed25519KeyPair::from_pkcs8(key.as_ref()).unwrap()
    });
    let signature = pair.sign(manifest.as_bytes());
    let proof = serde_json::to_vec(&json!({"manifest":manifest, "bundle":signature.as_ref()}))?;
    Ok(Local {
        proof,
        key: pair.public_key().as_ref().to_vec(),
        archive,
    })
}

fn small(dir: &Path, id: u64) -> Result<Local> {
    fixture(dir, id, id as u32, format!("test program {id}"))
}

fn fixture(dir: &Path, id: u64, protocol: u32, program: impl AsRef<[u8]>) -> Result<Local> {
    let file = dir.join(format!("part-{id}"));
    fs::write(&file, program)?;
    let mut files: BTreeMap<_, _> = ["client", "server", "launcher"]
        .into_iter()
        .map(|name| (binary(name), file.clone()))
        .collect();
    files.insert("client/assets/gouache.wgsl".into(), file);
    build(dir, id, protocol, files)
}

#[test]
fn production_rejects_test_signer_and_modified_manifests() -> Result<()> {
    let tmp = tempfile::tempdir()?;
    let mut source = small(tmp.path(), 1)?;
    channel::verify(&source.proof, &source)?;
    assert!(channel::verify(&source.proof, &Production).is_err());
    let mut envelope: Value = serde_json::from_slice(&source.proof)?;
    envelope["manifest"] = json!(format!("{} ", envelope["manifest"].as_str().unwrap()));
    source.proof = serde_json::to_vec(&envelope)?;
    assert!(channel::verify(&source.proof, &source).is_err());
    Ok(())
}

#[test]
#[ignore = "Uses the upstream Sigstore cosign fixture, see desktop/README.md"]
fn authentic_cosign_signature_from_other_identity_is_refused() -> Result<()> {
    use sigstore_trust_root::{SIGSTORE_PRODUCTION_TRUSTED_ROOT, TrustedRoot};
    use sigstore_verify::{VerificationPolicy, Verifier};
    let data = PathBuf::from(
        std::env::var_os("LAB_SIGSTORE_FIXTURE").context("set LAB_SIGSTORE_FIXTURE")?,
    );
    let message = fs::read(data.join("cosign-v3-blob.txt"))?;
    let bundle: Value =
        serde_json::from_slice(&fs::read(data.join("cosign-v3-blob.sigstore.json"))?)?;
    // Positive control for the upstream fixture only. A successful signature
    // check must still fail the game's exact publication policy.
    let root = TrustedRoot::from_json(SIGSTORE_PRODUCTION_TRUSTED_ROOT)?;
    let policy =
        VerificationPolicy::any_identity().require_issuer("https://github.com/login/oauth");
    Verifier::new(&root)?.verify(
        &message[..],
        &serde_json::from_value(bundle.clone())?,
        &policy,
    )?;
    assert!(Production.authenticate(&message, bundle).is_err());
    Ok(())
}

#[test]
fn installed_paths_reject_development_worktrees() -> Result<()> {
    let temp = tempfile::tempdir()?;
    fs::create_dir(temp.path().join(".git"))?;
    let starter = temp.path().join("Labyrinth");
    assert!(crate::os::installed_entry(&temp.path().join("game"), &starter).is_err());
    Ok(())
}

#[test]
fn reject_short_download_corrupt_install_and_downgrades() -> Result<()> {
    let tmp = tempfile::tempdir()?;
    let old = small(tmp.path(), 1)?;
    let next = small(tmp.path(), 2)?;
    let root = tmp.path().join("user");
    let mut store = Install::open(root.clone())?;
    assert!(Install::open(root.clone()).is_err(), "exclusive session");
    store.refresh(&old)?;
    let active = store.begin(&old, None)?;
    fs::write(store.ready(), b"ready")?;
    store.confirm()?;
    let bytes = fs::read(&next.archive)?;
    fs::write(&next.archive, &bytes[..bytes.len() / 2])?;
    assert!(store.refresh(&next).is_err());
    assert!(!store.version(2).exists());
    assert_eq!(store.active(), Some(active));
    fs::write(&next.archive, vec![0; bytes.len()])?;
    assert!(store.refresh(&next).is_err());
    fs::write(&next.archive, &bytes)?;
    store.refresh(&next)?;
    assert!(store.refresh(&old).is_err(), "stale signed update");
    let other = tempfile::tempdir()?;
    assert!(
        store
            .refresh(&build(other.path(), 2, 99, BTreeMap::new())?)
            .is_err(),
        "conflicting signed release"
    );
    fs::write(
        store.version(2).join(binary("server")),
        b"altered after staging",
    )?;
    assert!(store.begin(&next, None).is_err());
    store.update(&next, UpdateCheck::Foreground, &|_| {})?;
    assert!(store.check(2, &next).is_ok());
    let trial = store.begin(&next, None)?;
    fs::write(store.ready(), b"ready")?;
    store.confirm()?;
    let damaged = store.version(trial.build).join(binary("client"));
    fs::write(&damaged, b"tampered while running")?;
    store.refresh(&next)?;
    assert_eq!(fs::read(damaged)?, b"tampered while running");
    assert!(store.begin(&next, None).is_err());
    store.update(&next, UpdateCheck::Foreground, &|_| {})?;
    assert_eq!(store.begin(&next, None)?, trial);
    Ok(())
}

#[test]
fn recover_power_loss_after_trial_with_or_without_first_picture() -> Result<()> {
    for picture in [false, true] {
        let tmp = tempfile::tempdir()?;
        let root = tmp.path().join("home");
        let source = small(tmp.path(), 1)?;
        let mut store = Install::open(root.clone())?;
        store.refresh(&source)?;
        let trial = store.begin(&source, None)?;
        if picture {
            fs::write(store.ready(), b"ready")?;
        }
        let staging = root.join("versions/staging-partial");
        fs::create_dir(&staging)?;
        drop(store);
        let store = Install::open(root)?;
        assert!(!staging.exists());
        assert_eq!(store.active(), picture.then_some(trial));
        assert!(!store.testing());
    }
    Ok(())
}

#[test]
fn accepting_an_invite_never_selects_another_host_or_leaks_a_ticket() -> Result<()> {
    for good in [
        "island_7",
        "https://labyrinth.chrisvouga.dev/#island_7",
        "labyrinth://join/island_7",
    ] {
        assert!(Destination::parse(good)?.online());
    }
    for invalid in [
        "",
        "labyrinth://evil/island_7",
        "https://evil.example/#x",
        "labyrinth://join/a?t=1",
        "labyrinth://join/../seat",
        "file:///tmp/return.labyrinth",
        "room\ncmd",
    ] {
        assert!(Destination::parse(invalid).is_err());
    }
    let tmp = tempfile::tempdir()?;
    let file = tmp.path().join("return.labyrinth");
    fs::write(&file, r#"{"room":"island_7","ticket":"4295"}"#)?;
    assert!(matches!(Destination::argument(file.as_os_str())?,
                     Destination::Hosted { room, ticket:Some(4295) } if room=="island_7"));
    let uri = url::Url::from_file_path(&file).unwrap();
    assert!(Destination::argument(std::ffi::OsStr::new(uri.as_str()))?.online());
    assert!(
        Destination::argument(std::ffi::OsStr::new(
            "file://remote.example/return.labyrinth"
        ))
        .is_err()
    );
    for ticket in [
        "0",
        "-3",
        "01",
        "+1",
        "123456789012345678901234567890123456789999",
    ] {
        fs::write(
            &file,
            serde_json::to_vec(&json!({"room":"island_7","ticket":ticket}))?,
        )?;
        assert!(Destination::argument(file.as_os_str()).is_err());
    }
    Ok(())
}

#[test]
fn stale_client_cannot_join_changed_authority_or_lose_progress_on_rollback() -> Result<()> {
    let tmp = tempfile::tempdir()?;
    let mut store = Install::open(tmp.path().join("install"))?;
    let first = small(tmp.path(), 1)?;
    let second = small(tmp.path(), 2)?;
    store.refresh(&first)?;
    let one = store.begin(&first, None)?;
    fs::write(store.profile(one).join("island.save"), b"old progress")?;
    fs::write(store.profile(one).join("solo.ticket"), b"123")?;
    fs::write(store.ready(), b"ready")?;
    store.confirm()?;
    // A new catalogue can ship without changing the wire protocol.
    let mut changed = store.check(one.build, &first)?;
    changed.content = "c".repeat(64);
    assert!(store.begin(&first, Some(&changed)).is_err());
    assert_eq!(store.active(), Some(one));
    assert!(!store.testing());
    let live = store.refresh(&second)?;
    let two = store.begin(&second, Some(&live))?;
    assert_eq!(
        fs::read(store.profile(two).join("island.save"))?,
        b"old progress"
    );
    assert_eq!(fs::read(store.profile(two).join("solo.ticket"))?, b"123");
    fs::write(store.profile(two).join("island.save"), b"latest progress")?;
    fs::write(store.profile(two).join("solo.ticket"), b"456")?;
    fs::write(store.ready(), b"ready")?;
    store.confirm()?;
    store.rollback(&second)?;
    assert!(store.begin(&second, Some(&live)).is_err());
    let reverted = store.begin(&second, None)?;
    assert_eq!(reverted.build, one.build);
    assert_eq!(
        fs::read(store.profile(reverted).join("island.save"))?,
        b"latest progress"
    );
    assert_eq!(
        fs::read(store.profile(reverted).join("solo.ticket"))?,
        b"456"
    );
    assert_eq!(
        fs::read(store.profile(one).join("island.save"))?,
        b"old progress"
    );
    assert_eq!(fs::read(store.profile(one).join("solo.ticket"))?, b"123");
    store.reject()?;
    assert_eq!(store.active(), Some(two));
    Ok(())
}

mod islands;
mod recovery;
#[cfg(target_os = "linux")]
mod voyage;

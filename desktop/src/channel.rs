//! A channel signs the exact manifest bytes. Paths, sizes and digests are
//! untrusted until we authenticate the GitHub workflow and transparency log.
use anyhow::{Context, Result, ensure};
use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};
use sigstore_trust_root::{SIGSTORE_PRODUCTION_TRUSTED_ROOT, TrustedRoot};
use sigstore_verify::{VerificationPolicy, Verifier};
use std::{
    collections::BTreeMap,
    io::{self, Read},
    time::Duration,
};

const CURRENT: &str = "https://labyrinth.chrisvouga.dev/desktop/current.json";
const ARCHIVES: &str =
    "https://github.com/crvouga-organization/labyrinth/releases/download/desktop";
const WORKFLOW: &str = "https://github.com/crvouga-organization/labyrinth/.github/workflows/deploy.yml@refs/heads/main";
const ISSUER: &str = "https://token.actions.githubusercontent.com";
pub const PROOF_LIMIT: u64 = 2 << 20;

pub fn platform() -> &'static str {
    match (std::env::consts::OS, std::env::consts::ARCH) {
        ("linux", "x86_64") => "linux-x64",
        ("linux", "aarch64") => "linux-arm64",
        ("windows", "x86_64") => "windows-x64",
        ("macos", "aarch64") => "macos-arm64",
        ("macos", "x86_64") => "macos-x64",
        _ => panic!("this platform has no native delivery channel"),
    }
}

#[derive(Serialize, Deserialize, Debug, Eq, PartialEq)]
pub struct Blob {
    pub bytes: u64,
    pub sha256: String,
}
impl Blob {
    pub fn measure(mut reader: impl Read) -> Result<Self> {
        let mut hash = Sha256::new();
        let bytes = io::copy(&mut reader, &mut hash)?;
        Ok(Self {
            bytes,
            sha256: format!("{:x}", hash.finalize()),
        })
    }
    pub fn check(&self, reader: impl Read) -> Result<()> {
        ensure!(
            Self::measure(reader.take(self.bytes + 1))? == *self,
            "download incomplete or wrong SHA-256"
        );
        Ok(())
    }
}

#[derive(Deserialize)]
pub struct Package {
    pub archive: Blob,
    pub files: BTreeMap<String, Blob>,
}

#[derive(Deserialize)]
pub struct Release {
    format: u32,
    pub id: u64,
    pub revision: String,
    pub protocol: u32,
    pub content: String,
    platforms: BTreeMap<String, Package>,
}

impl Release {
    pub fn native(&self) -> &Package {
        &self.platforms[platform()]
    }
    pub fn compatible(&self, other: &Self) -> bool {
        self.protocol == other.protocol && self.content == other.content
    }
}

#[derive(Deserialize)]
struct Envelope {
    manifest: String,
    bundle: serde_json::Value,
}

pub trait Source {
    fn channel(&self) -> Result<Vec<u8>>;
    fn download(&self, build: u64) -> Result<Box<dyn Read>>;
    fn authenticate(&self, message: &[u8], bundle: serde_json::Value) -> Result<()>;
}

pub fn verify(proof: &[u8], source: &impl Source) -> Result<Release> {
    ensure!(proof.len() as u64 <= PROOF_LIMIT, "oversize channel");
    let envelope: Envelope = serde_json::from_slice(proof)?;
    source
        .authenticate(envelope.manifest.as_bytes(), envelope.bundle)
        .context("could not authenticate the desktop release")?;
    let release: Release = serde_json::from_str(&envelope.manifest)?;
    ensure!(
        release.format == 1 && release.id > 0 && release.protocol > 0,
        "unsupported desktop manifest"
    );
    let hex = |digest: &str, length: usize| {
        digest.len() == length && digest.bytes().all(|x| x.is_ascii_hexdigit())
    };
    ensure!(
        hex(&release.content, 64) && hex(&release.revision, 40),
        "invalid release fingerprints"
    );
    let target = release
        .platforms
        .get(platform())
        .context("no build for this desktop")?;
    ensure!(
        (1..=768 << 20).contains(&target.archive.bytes)
            && hex(&target.archive.sha256, 64)
            && target.files.len() <= 4096,
        "invalid package size or fingerprint"
    );
    let mut remaining: u64 = 2 << 30;
    for blob in target.files.values() {
        ensure!(
            blob.bytes > 0 && hex(&blob.sha256, 64),
            "invalid file size or fingerprint"
        );
        remaining = remaining
            .checked_sub(blob.bytes)
            .context("expanded package exceeds its budget")?;
    }
    Ok(release)
}

pub struct Production;

// The Worker advertises only a release number, switched with the authority.
// A pointer is never trusted as an executable address or an integrity claim.
#[derive(Deserialize)]
struct Pointer {
    id: u64,
}

fn fetch(url: &str, seconds: u64) -> Result<Box<dyn Read>> {
    let agent: ureq::Agent = ureq::Agent::config_builder()
        .https_only(true)
        .timeout_connect(Some(Duration::from_secs(5)))
        .timeout_global(Some(Duration::from_secs(seconds)))
        .build()
        .into();
    let reply = agent.get(url).header("Cache-Control", "no-cache").call()?;
    ensure!(reply.status() == 200, "update service unavailable");
    Ok(Box::new(reply.into_body().into_reader()))
}

impl Source for Production {
    fn channel(&self) -> Result<Vec<u8>> {
        let Pointer { id } = serde_json::from_reader(fetch(CURRENT, 6)?.take(1024))?;
        let url = format!("{ARCHIVES}/channel-{id}-{}.json", platform());
        let mut bytes = vec![];
        fetch(&url, 9)?
            .take(PROOF_LIMIT + 1)
            .read_to_end(&mut bytes)?;
        let envelope: Envelope = serde_json::from_slice(&bytes)?;
        // The caller always authenticates this same envelope via verify().
        let hinted: Pointer = serde_json::from_str(&envelope.manifest)?;
        ensure!(hinted.id == id, "update channel mismatch");
        Ok(bytes)
    }

    fn download(&self, build: u64) -> Result<Box<dyn Read>> {
        fetch(&format!("{ARCHIVES}/game-{build}-{}.zip", platform()), 600)
    }

    fn authenticate(&self, message: &[u8], bundle: serde_json::Value) -> Result<()> {
        let trust = TrustedRoot::from_json(SIGSTORE_PRODUCTION_TRUSTED_ROOT)?;
        let verifier = Verifier::new(&trust)?;
        let policy = VerificationPolicy::new(WORKFLOW, ISSUER);
        verifier.verify(message, &serde_json::from_value(bundle)?, &policy)?;
        Ok(())
    }
}

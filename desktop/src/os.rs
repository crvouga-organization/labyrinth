//! Only the installed entry point registers invitation and seat handlers.
//! Version folders change on each update and are never application identities.
use crate::install::private;
use anyhow::{Context, Result, ensure};
use directories::ProjectDirs;
#[cfg(not(target_os = "macos"))]
use std::{env, fs};
use std::{
    path::{Path, PathBuf},
    process::Command,
};

/// Called on the monitor thread after the client and authority are running.
/// They never inherit the monitor's lower priority.
pub fn background() {
    #[cfg(target_os = "macos")]
    {
        unsafe extern "C" {
            fn pthread_set_qos_class_self_np(class: u32, relative_priority: i32) -> i32;
        }
        // SAFETY: the documented QOS_CLASS_BACKGROUND and default priority
        // are scalar arguments. This can only affect the calling thread.
        let _ = unsafe { pthread_set_qos_class_self_np(0x09, 0) };
    }
    #[cfg(windows)]
    {
        #[link(name = "kernel32")]
        unsafe extern "system" {
            fn GetCurrentThread() -> *mut std::ffi::c_void;
            fn SetThreadPriority(thread: *mut std::ffi::c_void, priority: i32) -> i32;
        }
        // SAFETY: the pseudo-handle is used immediately by the same thread.
        let _ = unsafe { SetThreadPriority(GetCurrentThread(), 0x0001_0000) };
    }
    #[cfg(target_os = "linux")]
    {
        unsafe extern "C" {
            fn nice(delta: i32) -> i32;
        }
        // SAFETY: positive nice increments only reduce this thread's priority.
        let _ = unsafe { nice(15) };
    }
}

pub const ROOMS: &str = "https://labyrinth.chrisvouga.dev/";

pub fn data() -> Result<PathBuf> {
    let dirs = ProjectDirs::from("dev", "ChrisVouga", "Labyrinth")
        .context("Cannot locate your application data folder.")?;
    Ok(dirs.data_local_dir().to_owned())
}

fn checkout(dir: &Path) -> bool {
    dir.ancestors().any(|parent| parent.join(".git").exists())
}

pub fn installed_entry(root: &Path, exe: &Path) -> Result<()> {
    ensure!(
        !checkout(exe) && !checkout(root),
        "Development worktrees use Play Labyrinth. Extract the desktop download outside the checkout."
    );
    let name = exe.file_name().and_then(|s| s.to_str()).unwrap_or_default();
    ensure!(
        matches!(
            name,
            "Labyrinth" | "Labyrinth.exe" | "launcher" | "launcher.exe"
        ),
        "Start the installed Labyrinth app. Development checkouts use cargo xtask play."
    );
    private(root)?;
    Ok(())
}

pub fn rooms() -> Result<()> {
    #[cfg(target_os = "macos")]
    let mut cmd = Command::new("/usr/bin/open");
    #[cfg(target_os = "linux")]
    let mut cmd = Command::new("xdg-open");
    #[cfg(windows)]
    let mut cmd = Command::new("explorer.exe");
    cmd.arg(ROOMS)
        .spawn()
        .context("Open labyrinth.chrisvouga.dev to manage rooms.")?;
    Ok(())
}

#[cfg(target_os = "macos")]
pub fn register(_: &Path, _: &Path) -> Result<()> {
    // Launch Services sends the URL/file to the Swift entry in Labyrinth.app.
    Ok(())
}

#[cfg(not(target_os = "macos"))]
pub fn register(root: &Path, exe: &Path) -> Result<()> {
    let name = format!("Labyrinth{}", env::consts::EXE_SUFFIX);
    let entry = root.join(name);
    if !entry.try_exists()? {
        let mut copy = tempfile::NamedTempFile::new_in(root)?;
        std::io::copy(&mut fs::File::open(exe)?, copy.as_file_mut())?;
        #[cfg(unix)]
        {
            use std::os::unix::fs::PermissionsExt;
            copy.as_file()
                .set_permissions(fs::Permissions::from_mode(0o755))?;
        }
        copy.as_file().sync_all()?;
        copy.persist_noclobber(&entry)?;
    }
    let marker = root.join("registered-1");
    if !marker.try_exists()? {
        associate(&entry)?;
        fs::write(marker, b"ok")?;
    }
    Ok(())
}

#[cfg(target_os = "linux")]
fn desktop_entry(path: &Path) -> Result<String> {
    let exe = path.to_str().context("Non-UTF-8 application folder")?;
    ensure!(
        !exe.chars().any(char::is_control),
        "Invalid application folder"
    );
    // Freedesktop layers value escaping, argument quoting and field codes.
    let escaped = exe
        .replace('\\', r"\\\\")
        .replace('"', r#"\\""#)
        .replace('`', r"\\`")
        .replace('$', r"\\$")
        .replace('%', "%%");
    Ok(format!(
        "[Desktop Entry]\nType=Application\nName=Labyrinth\nExec=\"{escaped}\" %u\nTerminal=false\nCategories=Game;\nMimeType=x-scheme-handler/labyrinth;application/x-labyrinth-seat;\n"
    ))
}

#[cfg(target_os = "linux")]
fn associate(entry: &Path) -> Result<()> {
    let data = directories::BaseDirs::new()
        .context("Missing application directory")?
        .data_dir()
        .to_owned();
    let app = data.join("applications");
    let mime = data.join("mime");
    fs::create_dir_all(&app)?;
    fs::create_dir_all(mime.join("packages"))?;
    fs::write(app.join("labyrinth.desktop"), desktop_entry(entry)?)?;
    fs::write(
        mime.join("packages/labyrinth.xml"),
        r#"<?xml version="1.0" encoding="UTF-8"?>
<mime-info xmlns="http://www.freedesktop.org/standards/shared-mime-info">
  <mime-type type="application/x-labyrinth-seat">
    <comment>Private Labyrinth seat</comment><glob pattern="*.labyrinth"/>
  </mime-type>
</mime-info>
"#,
    )?;
    for (program, dir) in [
        ("update-mime-database", mime),
        ("update-desktop-database", app),
    ] {
        ensure!(
            Command::new(program).arg(dir).status()?.success(),
            "Could not update desktop associations."
        );
    }
    for mime in ["x-scheme-handler/labyrinth", "application/x-labyrinth-seat"] {
        ensure!(
            Command::new("xdg-mime")
                .args(["default", "labyrinth.desktop", mime])
                .status()?
                .success(),
            "Could not register Labyrinth invitations."
        );
    }
    Ok(())
}

#[cfg(all(test, target_os = "linux"))]
#[test]
#[ignore = "Use desktop/title.py to isolate the desktop associations"]
fn desktop_associations() -> Result<()> {
    let base = PathBuf::from(env::var_os("LAB_XDG_TRIAL").context("run desktop/title.py")?);
    for folder in ["HOME", "XDG_DATA_HOME", "XDG_CONFIG_HOME"] {
        ensure!(
            PathBuf::from(env::var_os(folder).context("missing isolated path")?).starts_with(&base)
        );
    }
    let root = data()?;
    ensure!(root.starts_with(&base));
    let exe = base.join("Labyrinth");
    fs::write(&exe, b"isolated fixture")?;
    installed_entry(&root, &exe)?;
    register(&root, &exe)?;
    register(&root, &exe)?;
    let path = root
        .parent()
        .unwrap()
        .join("applications/labyrinth.desktop");
    ensure!(
        Command::new("desktop-file-validate")
            .arg(path)
            .status()?
            .success()
    );
    for mime in ["x-scheme-handler/labyrinth", "application/x-labyrinth-seat"] {
        let result = Command::new("xdg-mime")
            .args(["query", "default", mime])
            .output()?;
        ensure!(String::from_utf8(result.stdout)?.trim() == "labyrinth.desktop");
    }
    Ok(())
}

#[cfg(windows)]
fn associate(entry: &Path) -> Result<()> {
    use std::os::windows::process::CommandExt;
    let open = format!(r#""{}" "%1""#, entry.display());
    for (key, name, value) in [
        (r"labyrinth", None, "URL:Labyrinth invitation"),
        (r"labyrinth", Some("URL Protocol"), ""),
        (r"labyrinth\shell\open\command", None, open.as_str()),
        (r".labyrinth", None, "Labyrinth.Seat"),
        (r"Labyrinth.Seat", None, "Private Labyrinth seat"),
        (r"Labyrinth.Seat\shell\open\command", None, open.as_str()),
    ] {
        let mut cmd = Command::new("reg.exe");
        cmd.creation_flags(0x08000000)
            .arg("add")
            .arg(format!(r"HKCU\Software\Classes\{key}"));
        if let Some(name) = name {
            cmd.args(["/v", name]);
        } else {
            cmd.arg("/ve");
        }
        ensure!(
            cmd.args(["/d", value, "/f"]).status()?.success(),
            "Could not register Labyrinth invitations."
        );
    }
    Ok(())
}

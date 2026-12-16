"""Build and run the private .NET 10 OTA rehearsal without package feeds."""
from pathlib import Path
import json
import os
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent


def main():
    if len(sys.argv) != 1:
        raise SystemExit("usage: python3 tools/updates/test.py")
    if sys.platform not in ("linux", "darwin"):
        raise SystemExit("The rehearsal needs POSIX directory sync and file leases.")
    import resource
    resource.setrlimit(resource.RLIMIT_CORE, (0, 0))
    os.umask(0o077)
    with tempfile.TemporaryDirectory(prefix="lab-ota-") as folder:
        root = Path(folder).resolve()
        folder = str(root)
        # Resolve SDK shims before changing HOME. Never use user NuGet settings,
        # package caches, dev certificates or persistent MSBuild processes.
        installed = Path(os.environ.get("DOTNET_ROOT", "")) / "dotnet"
        host = installed if installed.is_absolute() and installed.is_file() else "dotnet"
        sdks = subprocess.check_output([host, "--list-sdks"], text=True)
        paths = [line.split(" [", 1) for line in sdks.splitlines() if line.startswith("10.")]
        if not paths:
            raise SystemExit("Install the .NET 10 SDK before running this offline check.")
        version, sdk = paths[-1]
        dotnet = Path(sdk.rstrip("]")).parent / "dotnet"
        (root / "global.json").write_text(json.dumps({"sdk": {"version": version, "rollForward": "disable"}}))
        env = dict(HOME=folder, TMPDIR=folder, DOTNET_ROOT=str(dotnet.parent),
                   PATH=os.defpath, DOTNET_PROCESSOR_COUNT="2", DOTNET_CLI_HOME=folder,
                   DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1", DOTNET_EnableDiagnostics="0",
                   DOTNET_GENERATE_ASPNET_CERTIFICATE="false",
                   DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true",
                   DOTNET_ADD_GLOBAL_TOOLS_TO_PATH="false",
                   MSBUILDDISABLENODEREUSE="1", NUGET_PACKAGES=str(root / "packages"))
        config = root / "NuGet.Config"
        config.write_text("<configuration><packageSources><clear/></packageSources></configuration>")
        artifacts = root / "artifacts"

        def run(*args):
            subprocess.run([dotnet, *args], cwd=root, env=env, check=True, timeout=180)

        run("build", HERE / "Rehearsal.csproj", "-c", "Release", "--artifacts-path", artifacts,
            "--disable-build-servers", "-m:1", "-p:NuGetAudit=false",
            f"-p:RestoreConfigFile={config}", "--verbosity", "quiet")
        run(artifacts / "bin/Rehearsal/release/Labyrinth.Bootstrap.Tests.dll")


if __name__ == "__main__":
    main()

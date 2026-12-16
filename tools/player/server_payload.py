"""Check the stripped Linux IL2CPP server against its bootstrap and assembly list."""

from .build import SERVER_ASSEMBLIES, read_json, require


def check_server_runtime(root):
    data = root / "LabyrinthServer_Data"
    native = root / "GameAssembly.so"
    metadata = data / "il2cpp_data/Metadata/global-metadata.dat"
    for path in (native, metadata, data / "ScriptingAssemblies.json", data / "RuntimeInitializeOnLoads.json"):
        require(path.is_file() and not path.is_symlink() and path.stat().st_size > 0,
                "Missing dedicated IL2CPP file: " + path.name)
    require(not (data / "MonoBleedingEdge").exists() and not list(data.rglob("Labyrinth.*.dll")),
            "Managed server payload in a native build")
    with native.open("rb") as stream:
        header = stream.read(20)
    require(header[:6] == b"\x7fELF\x02\x01" and header[16:] == b"\x03\x00\x3e\x00",
            "Expected the native Linux x64 game library")
    with metadata.open("rb") as stream:
        require(stream.read(4) == bytes.fromhex("af1bb1fa"), "Invalid IL2CPP metadata")
    table = read_json(data / "ScriptingAssemblies.json", 1 << 20)
    names, kinds = table.get("names"), table.get("types")
    require(isinstance(names, list) and
            all(isinstance(n, str) and n.endswith(".dll") and len(n) > 4 and
                not any(c in n for c in ("/", "\\", "\0")) for n in names) and
            isinstance(kinds, list) and len(names) == len(kinds) and all(type(i) is int for i in kinds),
            "Invalid IL2CPP assembly table")
    project = [(n, t) for n, t in zip(names, kinds) if n.casefold().startswith("labyrinth.")]
    # Unity 6000.7 marks the project's assembly definitions as type 16.
    require(len({n.casefold() for n in names}) == len(names) and
            sorted(project) == [(n + ".dll", 16) for n in SERVER_ASSEMBLIES], "Unexpected server assemblies")
    actions = read_json(data / "RuntimeInitializeOnLoads.json", 1 << 20).get("root")
    require(isinstance(actions, list) and all(isinstance(item, dict) for item in actions),
            "Missing runtime methods")
    for owner, method, phase in (("DedicatedServer", "StartServer", 1), ("SessionStartup", "Install", 3)):
        loads = [a.get("loadTypes") for a in actions
                 if a.get("assemblyName") == "Labyrinth.Session" and a.get("nameSpace") == "Labyrinth.Session"
                 and a.get("className") == owner and a.get("methodName") == method]
        require(len(loads) == 1 and type(loads[0]) is int and loads[0] == phase,
                "Invalid dedicated runtime entry points")

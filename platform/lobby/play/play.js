const byId = id => document.getElementById(id);
const canvas = byId("unity-canvas");
const progress = byId("progress");
const fullscreen = byId("fullscreen");
const isolated = location.origin === "https://labyrinth.chrisvouga.dev" && location.pathname?.startsWith("/play/");
const { browserRoom, invitation } = await import(isolated ? "./rooms/invites.js" : "../invites.js");

function message(text) {
  byId("message").textContent = text;
  progress.hidden = true;
  byId("voyage").hidden = false;
}

async function play() {
  const room = browserRoom(location);
  if ((location.hash || location.search) && !room) {
    message("This invitation is invalid.");
    return;
  }

  const { package: version, build, extension, integrity } = byId("game").dataset;
  const base = "/play/" + version;
  const prefix = base + "/Build/" + build;
  const loader = document.createElement("script");
  loader.src = prefix + ".loader.js";
  loader.integrity = integrity;
  await new Promise((resolve, reject) => {
    loader.onload = resolve;
    loader.onerror = reject;
    document.head.append(loader);
  });
  canvas.labyrinthInvitation = text => {
    const id = invitation(text, location.origin, location.pathname);
    // Joining from the title reuses this tab. A reload must target the chosen room.
    if (id && location.hash !== "#" + id) history.replaceState(history.state, "", "#" + id);
    return id;
  };
  const game = await window.createUnityInstance(canvas, {
    dataUrl: prefix + ".data" + extension,
    frameworkUrl: prefix + ".framework.js" + extension,
    codeUrl: prefix + ".wasm" + extension,
    streamingAssetsUrl: base + "/StreamingAssets",
    // The scene and HUD reach the page as one opaque image. Match the
    // compositor's alpha format so an overlay can use it directly. This
    // replaces the loader's whole options object, including its GPU choice.
    webglContextAttributes: { preserveDrawingBuffer: false, powerPreference: 2, premultipliedAlpha: true },
    // Keep the player's selected quality and controls when this tab reloads.
    autoSyncPersistentDataPath: true,
    companyName: "Labyrinth", productName: "Labyrinth", productVersion: version,
    arguments: room ? ["--join", room] : [],
    showBanner: (_, type) => {
      if (type === "error") message("The game stopped. Return to rooms and try again.");
    },
  }, value => { progress.value = value; });
  byId("voyage").hidden = true;
  canvas.focus();
  // Tab moves through the Unity menu. The browser must not leave the canvas
  // for the fullscreen button.
  canvas.addEventListener("keydown", event => {
    if (event.key === "Tab") event.preventDefault();
  });
  fullscreen.hidden = !document.fullscreenEnabled;
  fullscreen.onclick = () => game.SetFullscreen(1);
}

play().catch(() => message("The game couldn’t load. Check your connection and try again."));

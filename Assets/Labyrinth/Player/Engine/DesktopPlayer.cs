using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Art;
using Labyrinth.Contracts;
using PlayMode = Labyrinth.Contracts.PlayMode;
using Labyrinth.Rendering;
using Labyrinth.Session;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

// The generated scene contains no script reference to this assembly.
[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Labyrinth.Player
{
    public sealed class DesktopPlayer : MonoBehaviour
    {
        // Review supplies legal inputs only. Neither cameras nor routes enter
        // the session. Frame data is borrowed until the next Advance.
        public static Func<PlaySnapshot, Command, Command> BeforeAdvance { get; set; }
        public static event Action<ViewFrame, IReadOnlyList<PlayContact>, Camera> RenderedSeat;
        public static string ReviewOutput { get; private set; }

        internal LaunchFlow Flow { get; private set; }
        internal Preferences Settings { get; private set; } = new Preferences();
        internal Journal Journal { get; private set; } = new Journal();
        internal PlaySnapshot Current => voyage?.Current ?? frame.Current;
        internal LauncherController Updates => installed?.Launcher;
        internal bool CanRecover => Updates?.Available == true && previous == null && retrying == null &&
            Flow?.Busy == false && Flow.Session == null && !closing;
        internal bool CanRestore => CanRecover && !photos.Pending;

        StartOptions options;
        InstalledLaunch launch;
        InstalledPlayer installed;
        Task<PlayRequest> preparing;
        Task<string> activating;
        Task publishing;
        Task<bool> previous, retrying;
        PhotoRoll photos;
        DeckUI ui;
        Camera lens;
        PanelSettings panel;
        PanelRenderer rendererUI;
        RenderTexture canvas, target;
        Voyage voyage;
        IslandPresentation district, opening;       // on show, and still being put up
        PlayerAssets assets;
        Task<SceneAssets> assembling;
        CancellationTokenSource assemblyCancel;
        ViewFrame frame;
        string launchProblem, profile;
        bool hosted, closing, shuttingDown, focus, presented, started, settingsChanged;
        bool mountedThisFrame;
        bool documentNotice, documentFailure;
        int lastFrame = -1, uiVersion = -1, exitCode;
#if UNITY_WEBGL && !UNITY_EDITOR
        internal BrowserRooms Rooms { get; private set; }
#if LABYRINTH_VALIDATION
        AtlasFlight flight;
        CrowdStudy crowd;
#endif
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
#if LABYRINTH_VALIDATION
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--serve") >= 0) return;
#endif
            // Play Mode test scenes have their own entry point.
            if (SceneManager.GetActiveScene().name == "Startup")
                new GameObject("Labyrinth").AddComponent<DesktopPlayer>();
        }

        void Awake()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // Only the public room code can arrive from the page. Browser seats
            // and return credentials are kept inside the session transport.
            var url = Application.absoluteURL;
            int split = url.IndexOf('#');
            var args = split >= 0 ? new[] { "Labyrinth", "--join", url.Substring(split + 1) } :
                new[] { "Labyrinth" };
            Application.runInBackground = true;
            Rooms = new BrowserRooms();
#else
            launch = InstalledLaunch.Take(Environment.GetEnvironmentVariable, Environment.SetEnvironmentVariable);
            string[] args = Environment.GetCommandLineArgs();
#endif
            focus = Application.isFocused;
            try { options = StartOptions.Parse(args, Application.persistentDataPath); }
            catch (Exception error)
            {
                launchProblem = error is FormatException ? error.Message : "Check the launch options and data folder.";
                if (Array.IndexOf(args, "--offscreen") >= 0) { Application.Quit(2); return; }
            }
            ReviewOutput = options?.ReviewOutput;
            Application.wantsToQuit += WantsToQuit;
            Application.deepLinkActivated += OpenDocument;
            RenderPipelineManager.endCameraRendering += Rendered;
#if LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR
            RenderPipelineManager.beginCameraRendering += Rendering;
#endif

            lens = new GameObject("Deck camera", typeof(Camera)).GetComponent<Camera>();
            lens.transform.SetParent(transform, false);
            lens.tag = "MainCamera";
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color32(16, 47, 60, 255);
            lens.nearClipPlane = 0.035f;

            panel = ScriptableObject.CreateInstance<PanelSettings>();
            panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("Labyrinth/Tideglass");
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = MenuReference;
            panel.screenMatchMode = PanelScreenMatchMode.Expand;
            if (options?.Offscreen == true)
            {
                // Keep UI in its own surface. The review camera remains readable
                // without drawing into a desktop window or sampling its own HUD.
                target = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
                canvas = new RenderTexture(Screen.width, Screen.height, 24, RenderTextureFormat.ARGB32);
                lens.targetTexture = target;
                panel.targetTexture = canvas;
                panel.clearColor = true;
            }
            var visual = new GameObject("Voyage book");
            visual.SetActive(false);
            visual.transform.SetParent(transform, false);
            rendererUI = visual.AddComponent<PanelRenderer>();
            rendererUI.panelSettings = panel;
            rendererUI.RegisterUIReloadCallback(Mount);
            visual.SetActive(true);
        }

        void Mount(PanelRenderer component, VisualElement root, int version)
        {
            if (uiVersion == version) return;
            uiVersion = version;
            ui = new DeckUI(this, root);
            if (launchProblem != null) { ui.Fatal(launchProblem); return; }
            if (started)
            {
                if (Flow?.Pending != null) ui.Busy(Flow.Pending);
                else if (installed != null && !installed.Active || previous != null || retrying != null)
                    ui.Waiting("Checking installation");
                else if (assembling != null || opening != null) ui.Waiting("Preparing the island");
                else if (voyage != null) Resume();
                else if (Flow != null) ui.Title();
                else ui.Waiting("Preparing…");
                return;
            }
            started = true;
            try
            {
#if !UNITY_WEBGL || UNITY_EDITOR
                photos = new PhotoRoll(options.DataRoot);
#endif
                try { Settings = Preferences.Load(options.DataRoot); }
                catch (Exception) { ui.Notice("Couldn't read settings. Using defaults."); }
                Journal = DesktopInput.ReadJournal(options.DataRoot);
                ApplySettings();
                var request = options.TakeRequest();
                installed = InstalledPlayer.Connect(launch, options);
                launch = null;
                if (installed != null)
                {
                    ui.Waiting("Checking installation");
                    preparing = installed.Prepare(request);
                }
                else
                {
#if !UNITY_WEBGL || UNITY_EDITOR
                    if (request == null && !string.IsNullOrEmpty(Application.absoluteURL))
                        request = Invitations.Document(Application.absoluteURL);
#endif
                    Open(options.Profiles, request);
                }
            }
            catch (Exception) { Fatal("Couldn't open the installation. Reopen Labyrinth from its launcher."); }
        }

        void Open(string root, PlayRequest request)
        {
            Flow = new LaunchFlow(root, PlaySession.Profiles, OpenProfileAsync);
            Flow.Refresh();
            if (request != null) Begin(request);
            else if (installed == null) ui.Title();
            else if (!Flow.Trial((folder, progress, token) => OpenProfileAsync(folder, null, progress, token)))
                Fatal("Couldn’t verify the installation’s saved voyages.");
        }

        async Task<IPlaySession> OpenProfileAsync(string root, PlayRequest request,
            IProgress<PlayProgress> progress, CancellationToken token)
        {
            // Check content before creating a save or presenting a private seat.
            // Only the two Unity lookups and the completed session use the main thread.
            if (assets == null)
            {
                progress?.Report(new PlayProgress("Checking game content", 0));
                var pin = Resources.Load<TextAsset>("Labyrinth/Ingredients");
                string digest = pin ? pin.text : null;
                string folder = Application.streamingAssetsPath;
                var body = Resources.Load<TextAsset>("LabyrinthFigure");
                byte[] figure = body ? body.bytes : null;
                if (body) Resources.UnloadAsset(body);
                try
                {
#if UNITY_WEBGL && !UNITY_EDITOR
                    assets = await BrowserAssets(folder, digest, figure, token);
#else
                    assets = await Task.Run(() => PlayerAssets.Load(folder, digest, figure, token), token);
#endif
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception)
                {
                    throw new PlayException("Couldn’t read the game content. Check the installation and try again.");
                }
            }
            token.ThrowIfCancellationRequested();
            if (request == null)
            {
                if (installed == null || installed.Active) throw new InvalidOperationException();
                return await PlaySession.TrialAsync(root, progress, token);
            }
            Task<IPlaySession> OpenSession()
            {
                string storage = installed != null && request.Mode == PlayMode.Join ? installed.HostedRoot() : root;
                return PlaySession.OpenAsync(storage, request, progress, token);
            }
            return installed == null ? await OpenSession() :
                await Updates.Admit(root, request, installed.Running, progress, token, OpenSession);
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        // Web StreamingAssets are served over HTTPS. Read only the entries in
        // the pinned index. IngredientLibrary also verifies each payload digest.
        async Task<PlayerAssets> BrowserAssets(string root, string digest, byte[] figure, CancellationToken token)
        {
            var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            IngredientLibrary library = null;
            int busy = -1;
            bool unpacking = false;
            async Task Fetch(string relative, int bound, string family)
            {
                token.ThrowIfCancellationRequested();
                using var request = UnityEngine.Networking.UnityWebRequest.Get(root.TrimEnd('/') + "/" + relative);
                request.timeout = 45;
                var operation = request.SendWebRequest();
                while (!operation.isDone)
                {
                    token.ThrowIfCancellationRequested();
                    if (request.downloadedBytes > (ulong)bound) throw new InvalidDataException();
                    await Task.Yield();
                }
                if (request.result != UnityEngine.Networking.UnityWebRequest.Result.Success ||
                    request.downloadedBytes == 0 || request.downloadedBytes > (ulong)bound)
                    throw new InvalidDataException();
                // Downloads can finish together. Give the time budget and
                // scratch space to just one reader across its frame breaks.
                while (unpacking || busy == Time.frameCount)
                {
                    await Task.Yield();
                    token.ThrowIfCancellationRequested();
                }
                busy = Time.frameCount;
                PageMemory.StartWork();
                files.Add(relative, request.downloadHandler.data);
                if (family == null) return;
                unpacking = true;
                try { await Shape("ingredients", library.LoadSteps(family), token); }
                finally
                {
                    files.Remove(relative);
                    busy = Time.frameCount;
                    unpacking = false;
                }
            }
            await Fetch(IngredientLibrary.IndexPath, IngredientLibrary.IndexLimit, null);
            library = IngredientLibrary.Open(path => files[path], digest);
            var loads = new List<Task>();
            foreach (var entry in library.Entries) loads.Add(Fetch(entry.Path, entry.Bytes, entry.Family));
            await Task.WhenAll(loads);
            return await Shape("preload", PlayerAssets.Steps(library, figure, token), token);
        }

        // Some preparations produce a value on the last step. Intermediate
        // steps only mark a safe place to let the browser paint and poll.
        async Task<T> Shape<T>(string part, IEnumerable<T> steps, CancellationToken token)
        {
            T result = default;
            PageMemory.StartWork();
            foreach (var step in steps)
            {
                result = step;
                if (Time.realtimeSinceStartupAsDouble < loadingUntil && !PageMemory.Due()) continue;
                PageMemory.Mark(part);
                PageMemory.Measure(part);
                await Task.Yield();
                PageMemory.StartWork();
                token.ThrowIfCancellationRequested();
            }
            PageMemory.Mark(part);
            PageMemory.Measure(part);
            return result;
        }

        async Task<SceneAssets> BrowserScene(PlaySnapshot snapshot, PlayerAssets content, CancellationToken token)
        {
            // Even the first route pass can take a second without yielding.
            // Wait for a real change of run and the loading page. The deck
            // still needs camera, sound and input after the Tideglass banks.
            var shaped = new BrowserLand();
            PageMemory.Mark("chart");
            try
            {
                int chapter = 0;
#if LABYRINTH_VALIDATION
                chapter = AtlasFlight.RequestedChapter();
#endif
                await shaped.Shape(snapshot.Island, content.Library, Share, token, waterSheet: chapter != 0);
                token.ThrowIfCancellationRequested();
                PageMemory.StartWork();
#if LABYRINTH_VALIDATION
                flight = AtlasFlight.Prepare(chapter, snapshot.Island, shaped.Routes, shaped.Chunks);
                crowd = CrowdStudy.Prepare();
                if (crowd != null) snapshot = crowd.Fill(snapshot);
                if (crowd == null) // it asks for the size of every house
#endif
                shaped.Models.LetGo(shaped.Chunks);
                PageMemory.Measure("survey");
                var dressed = new Dressing(snapshot, content);
                while (dressed.Step())
                {
                    if (Time.realtimeSinceStartupAsDouble < loadingUntil && !PageMemory.Due()) continue;
                    PageMemory.Mark("people");
                    PageMemory.Measure("people");
                    await Task.Yield();
                    PageMemory.StartWork();
                    token.ThrowIfCancellationRequested();
                }
                // The maze is the crew's own, so it is shaped after the land is.
                PageMemory.Measure("people");
                MazeDrawing maze = null;
                if (snapshot.HuntPlan != null)
                {
                    maze = new MazeDrawing(snapshot.HuntPlan, snapshot.Island);
                    await Shape("maze", maze.Steps(shaped.Models), token);
                }
                var water = new WaterDrawing(snapshot.Island, snapshot.HuntPlan);
                await Shape("brooks", water.Steps(), token);
                await Shape("animal bodies", AnimalSheet.Prepare(), token);
                return await Shape("places", SceneAssets.Steps(snapshot, content, shaped.Chunks, token,
                    shaped.Routes, shaped.Supports, maze, shaped.Models, dressed, water), token);
            }
            catch { shaped.Models?.Dispose(); throw; }
        }
#endif

#if UNITY_WEBGL && !UNITY_EDITOR
        // Shader links, texture uploads and the async continuation all
        // run on one browser thread. Count them against the same frame.
        LoadingBudget loadingBudget;
        int normalInterval;
        double loadingUntil;

        double PaceLoading(double elapsed)
        {
            bool sparse = loadingBudget.Sparse;
            double budget = loadingBudget.Seconds(elapsed);
            if (sparse != loadingBudget.Sparse)
            {
                if (sparse) OnDemandRendering.renderFrameInterval = normalInterval;
                else
                {
                    normalInterval = OnDemandRendering.renderFrameInterval;
                    OnDemandRendering.renderFrameInterval = Math.Max(LoadingBudget.Interval, normalInterval);
                }
            }
            return budget;
        }

        void OnDisable() => PaceLoading(0);

        double Share() => Math.Max(0, loadingUntil - Time.realtimeSinceStartupAsDouble);
#else
        static double Share() => Math.Min(1, Math.Max(0.1, Time.unscaledDeltaTime * 0.75));
#endif

        bool CanOpen => Flow != null && !Flow.Busy && Flow.Session == null && voyage == null &&
            previous == null && retrying == null && !closing &&
            (installed == null || installed.Active);

        // Entry point for file associations and the desktop document-drop bridge.
        // An activation may never redirect an active crew or start a second job.
        public void OpenDocument(string pathOrUrl)
        {
            if (ui == null || string.IsNullOrEmpty(pathOrUrl)) return;
            if (!CanOpen)
            {
                ui.Notice("Return to the title screen to open an invitation.");
                return;
            }
            ui.Try(() => Invitations.Document(pathOrUrl));
        }

        // The optional reader has already checked the path and decoded the
        // private seat. Never reopen a potentially changed file on the UI thread.
        void OpenDocument(PlayRequest request)
        {
            if (CanOpen) Begin(request);
        }

        void ReceiveDocument()
        {
            var inbox = installed?.Documents;
            if (inbox == null || !installed.Active) return;
            var document = inbox.Take(CanOpen && ui.AcceptsDocuments);
            if (document != null)
            {
                documentNotice = false;
                OpenDocument(document);
            }
            else if (!documentNotice && voyage != null && presented && inbox.Pending)
            {
                documentNotice = true;
                ui.Notice("An invitation is waiting. Return to the title screen to open it.");
            }
            else if (!documentFailure && !inbox.Pending && inbox.Invalid)
            {
                documentFailure = true;
                ui.Notice("Couldn’t read the invitation. Reopen Labyrinth to receive more documents.");
            }
        }

        internal void Begin(PlayRequest request)
        {
            if (closing || Flow.Busy || voyage != null || previous != null || retrying != null) return;
            if (!Flow.Begin(request)) { Failed(Flow.Problem); return; }
#if UNITY_WEBGL && !UNITY_EDITOR
            if (request.Mode == PlayMode.Join && request.Room != null && request.Room.Length == 32)
                BrowserRooms.Address(request.Room);
#endif
            hosted = request.Mode == PlayMode.Join;
            profile = request.ProfileId;
            ui.Busy(request);
        }

        internal void Title()
        {
            if (Flow.Busy || closing || previous != null || retrying != null) return;
            if (voyage != null)
            {
                Leave();
                if (Flow.Problem != null) { Failed(Flow.Problem); return; }
            }
            Flow.Refresh();
            ui.Title();
        }

        internal void Resume()
        {
            if (voyage == null || closing || installed != null && !installed.Active) return;
            ui.Enter();
            DesktopInput.Capture(focus && !options.Offscreen);
        }

        internal void ChangeSettings()
        {
            settingsChanged = true;
            ApplySettings();
        }

        void ApplySettings()
        {
            // Keep the undisturbed lens identical to the district studies.
            float degrees = DistrictView.VerticalFov * Mathf.Rad2Deg;
            lens.fieldOfView = Settings.FieldOfView == Mathf.RoundToInt(degrees) ? degrees : Settings.FieldOfView;
            AudioListener.volume = options.Silent ? 0 : Settings.Volume * 0.01f;
            district?.Quality(Settings.Quality, Settings.AutoResolution);
        }

        internal void SaveSettings()
        {
            if (!settingsChanged) return;
            try { Settings.Save(options.DataRoot); settingsChanged = false; }
            catch (Exception) { ui.Notice("Couldn't save settings. Changes last for this session."); }
        }

        internal void Previous()
        {
            if (!CanRestore) return;
            ui.Waiting("Requesting recovery");
            previous = Updates.Previous();
        }

        internal void RetryUpdate()
        {
            if (!CanRecover) return;
            ui.Waiting("Requesting an update");
            retrying = Updates.Retry();
        }

        internal static Vector2Int MenuReference => new Vector2Int(
            Mathf.Clamp(Mathf.RoundToInt(720f * Screen.width / Mathf.Max(1, Screen.height)), 560, 1280), 720);

        void Update()
        {
            if (closing) { FinishExit(); return; }
            if (ui == null) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            if (district == null)
            {
                bool loading = Flow?.Busy == true || assembling != null || opening != null;
                loadingUntil = Time.realtimeSinceStartupAsDouble + PaceLoading(loading ? Time.unscaledDeltaTime : 0);
            }
#endif
            var reference = MenuReference;
            if (panel.referenceResolution != reference) panel.referenceResolution = reference;
            try
            {
                Updates?.Poll(Time.realtimeSinceStartupAsDouble);
                ui.Refresh();
                // The full textures take their time behind the loading page. A
                // mounted view goes on with what is left.
                PageMemory.Hidden = district == null;
                if (district == null)
                {
                    PageMemory.Mark(voyage == null ? "menu" : "between");
                    PageMemory.Due();
#if UNITY_WEBGL && !UNITY_EDITOR
                    if (opening == null && (Flow?.Busy == true || assembling != null))
                    {
                        PageMemory.StartWork();
                        if (assembling != null) BrowserShaders.Step(voyage.Current.HuntPlan);
                        else BrowserShaders.Step();
                        PageMemory.Measure("shaders");
                    }
#endif
                }
                if (assets != null && district == null)
                {
                    PageMemory.StartWork();
                    var materials = ScanTextures.For(assets.Library);
                    materials.Widest = SceneQuality.At(Settings.Quality).Scan;
#if UNITY_WEBGL && !UNITY_EDITOR
                    double milliseconds = Share() * 1000;
                    if (milliseconds > 0) ScanMeshes.For(assets.Library).Share(materials, milliseconds * .75, hidden: true);
                    double left = Share() * 1000;
                    if (left > 0) TreeShelf.For(assets.Library).Step(left);
#else
                    double share = Math.Min(150, Math.Max(20, Time.unscaledDeltaTime * 150));
                    ScanMeshes.For(assets.Library).Share(materials, share * 1.5, hidden: true);
                    TreeShelf.For(assets.Library).Step(share * .5);
#endif
                    PageMemory.Measure("textures");
                    PageMemory.Mark("textures");
                }
                if (photos != null)
                    while (photos.Result(out bool saved)) ui.Notice(saved ? "Photograph saved" : "Couldn't save photograph");
                if (focus && options?.Offscreen != true && Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                {
                    Release();
                    ui.Back();
                    return;
                }
                if (!Ready()) return;
                ReceiveDocument();
                if (Flow.Poll())
                {
                    if (Flow.Session == null)
                    {
                        if (Flow.Problem != null) Failed(Flow.Problem);
                        else if (installed != null && !installed.Active) Exit();
                        else Title();
                        return;
                    }
                    if (!hosted && Flow.Session is IProfileSession local) profile = local.ProfileId;
                    voyage = new Voyage(Flow.Session);
                    presented = false;
                }
                if (voyage != null) Play();
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                Leave(error);
                if (Flow == null || installed != null && !installed.Active) Fatal("Couldn't confirm the saved voyage.");
                else Failed(Flow.Problem);
            }
        }

        bool Ready()
        {
            if (preparing != null)
            {
                if (!preparing.IsCompleted) return false;
                var job = preparing;
                preparing = null;
                var request = job.GetAwaiter().GetResult();
                Open(installed.Data, request);
            }
            if (activating != null)
            {
                if (!activating.IsCompleted) return false;
                var job = activating;
                activating = null;
                installed.Confirm(job.GetAwaiter().GetResult());
                if (hosted) Resume();
                else Title();
            }
            if (previous != null)
            {
                if (!previous.IsCompleted) return false;
                var job = previous;
                previous = null;
                if (job.GetAwaiter().GetResult()) Exit();
                else ui.Recovery("The launcher couldn’t restore the previous build.");
                return false;
            }
            if (retrying != null)
            {
                if (!retrying.IsCompleted) return false;
                var job = retrying;
                retrying = null;
                ui.Recovery(job.GetAwaiter().GetResult()
                    ? "The launcher will prepare the update in the background."
                    : "The launcher couldn’t start the update. Try again later.");
                return false;
            }
            if (publishing != null && publishing.IsCompleted)
            {
                var job = publishing;
                publishing = null;
                job.GetAwaiter().GetResult();
            }
            return Flow != null;
        }

        void Play()
        {
            // Hold the admitted eye, confirmed contacts and command sequence
            // through loading. No catch-up inputs or extra ticks on the new run.
            if (assembling != null)
            {
                if (!assembling.IsCompleted) return;
                var job = assembling;
                assembling = null;
                assemblyCancel.Dispose();
                assemblyCancel = null;
                var scene = job.GetAwaiter().GetResult();
#if LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR
                opening = new IslandPresentation(scene, lens, options.Silent,
                    crowd == null ? null : chunk => CrowdStudy.Scenery(scene.Island, chunk));
#else
                opening = new IslandPresentation(scene, lens, options.Silent);
#endif
            }
            if (opening != null)
            {
                // First what was dropped, or the island would open on the pause
                // that takes. From here on nothing is collected by name.
                if (PageMemory.Due()) return;
#if UNITY_WEBGL && !UNITY_EDITOR
                // Leave the browser free to deliver any outstanding texture
                // jobs. The loading page advances all three arrays in Update.
                if (!ScanTextures.For(assets.Library).Complete || !ScanMeshes.For(assets.Library).Ready) return;
#endif
                for (double until = Time.realtimeSinceStartupAsDouble + Share(); !opening.Step();)
                    if (Time.realtimeSinceStartupAsDouble >= until || PageMemory.Due()) return;
                PageMemory.Hidden = false;
                district = opening;
                opening = null;
#if UNITY_WEBGL && !UNITY_EDITOR
                PaceLoading(0);
#endif
                // The island now has both sets of water measurements. Use the
                // held interval without sampling the room or sending another input.
                frame = voyage.View(Settings);
                mountedThisFrame = true;
                ApplySettings();
                if (installed == null || installed.Active) Resume();
                else ui.Waiting("Checking the saved voyage");
                Draw(0);
                return;
            }
            var keys = Keyboard.current;
            if (focus && !options.Offscreen && ui.Playing)
            {
                if (keys?.iKey.wasPressedThisFrame == true && (keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed))
                {
                    // The survey draws every wall. It opens once the run is over.
                    if (Current?.Hunt != null && !Current.Won && !Current.Wipe) ui.Notice("The survey stays shut until the run is over.");
                    else
                    {
                        Release();
                        ui.Inspect(lens, () => frame, hosted, district.Inspector);
                    }
                }
                else if (keys?.f1Key.wasPressedThisFrame == true)
                {
                    Release();
                    ui.Controls();
                }
                else
                {
#if !UNITY_WEBGL || UNITY_EDITOR
                    if (UnityEngine.Cursor.lockState != CursorLockMode.Locked)
                    {
                        voyage.Controls.Release();
                        DesktopInput.Capture(true);
                    }
#endif
                    DesktopInput.Read(voyage, Settings);
                    if (photos != null && keys?.f12Key.wasPressedThisFrame == true)
                    {
                        if (photos.Reserve()) StartCoroutine(Photograph.Capture(photos, target));
                        else ui.Notice("Finishing your photographs…");
                    }
                }
            }
            // The first camera frame is the exact admitted seat. In a trial no
            // commands or simulation time pass until activation is acknowledged.
            // The first delta after uploading the meshes includes that upload.
            // Deliver no input for the time spent behind the loading screen.
            double elapsed = !mountedThisFrame && presented && (installed == null || installed.Active)
                ? Time.unscaledDeltaTime : 0;
            mountedThisFrame = false;
            FrameCosts.Mark(FramePart.Begin);
            voyage.Advance(elapsed, ReviewOutput != null ? BeforeAdvance : null);
            var snapshot = voyage.Current;
            if (district == null || district.Island != snapshot.Island || district.Run != snapshot.Run)
            {
                Release();
                district?.Dispose();
                district = null;
                ui.Waiting("Preparing the island");
                frame = default;
                var content = assets;
                assemblyCancel = new CancellationTokenSource();
                var token = assemblyCancel.Token;
#if UNITY_WEBGL && !UNITY_EDITOR
                assembling = BrowserScene(snapshot, content, token);
#else
                assembling = Task.Run(() =>
                {
                    var routes = WildlifeRoutes.For(snapshot.Island, token);
                    var supports = new WildSupports();
                    return SceneAssets.Load(snapshot, content,
                        District.Build(snapshot.Island, content.Library, wildlife: routes, supports: supports), token, routes, supports);
                }, token);
#endif
                return;
            }
            frame = voyage.View(Settings);
            FrameCosts.Mark(FramePart.Room);
            Draw((float)elapsed);
        }

        void Draw(float elapsed)
        {
#if LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR
            var view = flight == null ? frame : flight.Observe(frame, focus && presented && ui.Playing);
            if (crowd != null) view = crowd.Show(view);
#else
            ref var view = ref frame;
#endif
            district.PrepareCrew(ref view, voyage.Contacts, elapsed);
            lens.transform.SetPositionAndRotation(new Vector3(view.Eye.X, view.Height, view.Eye.Z),
                Quaternion.Euler(-view.Pitch * Mathf.Rad2Deg, view.Yaw * Mathf.Rad2Deg, view.Roll * Mathf.Rad2Deg));
            FrameCosts.Mark(FramePart.Seat);
            district.Show(view, voyage.Contacts, elapsed);
            // Room motion can still be finishing the preceding step. Offers
            // and notes must follow the sample accepting the next command.
            Journal.Observe(voyage.Current);
            if (Journal.Dirty) DesktopInput.WriteJournal(Journal, options.DataRoot);
            ui.Show(voyage.Current, voyage.Controls.Slot);
            if (Keyboard.current?.f3Key.wasPressedThisFrame == true) ui.Meter.Toggle();
            if (ui.Meter.Sample()) ui.Meter.Show(district.Count(view));
            FrameCosts.Mark(FramePart.Panel);
        }

#if LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR
        void Rendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera == lens) FrameCosts.Mark(FramePart.Before);
        }
#endif

        void Rendered(ScriptableRenderContext context, Camera camera)
        {
            if (camera != lens || closing || district == null || voyage == null || lastFrame == Time.frameCount) return;
            FrameCosts.Mark(FramePart.Camera);
            lastFrame = Time.frameCount;
            // A trial needs an actual render before its exchange. Only the
            // acknowledged seat may publish a review receipt or accept input.
            if (activating != null) return;
            if (!presented)
            {
                if (installed != null && !installed.Active)
                {
                    if (lastFrame > 0) activating = installed.Activate(frame.Current.Authority, lastFrame);
                    return;
                }
                presented = true;
                if (ReviewOutput != null)
                {
                    if (!hosted && string.IsNullOrEmpty(profile)) { Fatal("The opened profile has no identity."); return; }
                    publishing = new ReadyReceipt
                    {
                        seed = StartOptions.Digits(frame.Current.Island.Seed), profile = hosted ? "" : profile,
                        seat = frame.Current.Seat, run = frame.Current.Run, tick = frame.Current.Tick,
                        frame = lastFrame, width = camera.pixelWidth, height = camera.pixelHeight,
                        offscreen = options.Offscreen, silent = options.Silent, hosted = hosted
                    }.Publish(ReviewOutput);
                }
                if (!hosted && Updates?.ProfileUnconfirmed == true)
                    ui.Notice("The launcher couldn’t select this save for the next launch.");
                else if (!options.Offscreen) ui.Notice("F1   Controls and settings");
            }
            RenderedSeat?.Invoke(frame, voyage.Contacts, lens);
        }

        void OnApplicationFocus(bool active)
        {
            focus = active;
            Release();
            if (active && ui?.Playing == true && !options.Offscreen) DesktopInput.Capture(true);
        }

        void Release()
        {
            if (options?.Offscreen != true) DesktopInput.Capture(false);
            voyage?.Controls.Release();
        }

        void Leave(Exception error = null)
        {
            if (error != null) Debug.LogException(error);
            Release();
            if (assemblyCancel != null)
            {
                assemblyCancel.Cancel();
                assemblyCancel.Dispose();
                assemblyCancel = null;
                if (assembling != null)
                    _ = assembling.ContinueWith(task =>
                        {
                            if (task.Status == TaskStatus.RanToCompletion) task.Result.Models.Dispose();
                            else _ = task.Exception;
                        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                assembling = null;
            }
            opening?.Dispose();
            opening = null;
            district?.Dispose();
            district = null;
            mountedThisFrame = false;
            voyage = null;
            frame = default;
            Flow?.Leave(error);
        }

        void Failed(string message)
        {
            if (options.Offscreen || installed != null && !installed.Active) Fatal(message);
            else ui.Failed(message);
        }

        void Fatal(string message)
        {
            exitCode = 1;
            launchProblem = message;
            ui.Fatal(message);
            if (options.Offscreen || installed != null) Exit();
        }

        internal void Exit()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (Flow?.Busy == true) { Flow.Cancel(); return; }
            Title();
#else
            Exit(0);
#endif
        }

        // The page calls this after a room-directory fetch. The cookie never arrives here.
        public void OnRooms(string message)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (Rooms == null || ui == null) return;
            string kind = Rooms.Kind;
            Rooms.Apply(message ?? "");
            if (!string.IsNullOrEmpty(Rooms.CreatedId))
            {
                string id = Rooms.CreatedId;
                Rooms.CreatedId = null;
                Begin(PlayRequest.Join(id));
                return;
            }
            if (kind == "delete" && Rooms.Problem == null) { Title(); return; }
            ui.RoomsReady();
#endif
        }

        // Carry the caller's failure through a deferred checkpoint/photo drain.
        // Unity's wantsToQuit callback does not include the requested exit code.
        internal void Exit(int code)
        {
            if (code != 0) exitCode = code;
            closing = true;
            assemblyCancel?.Cancel();
            Flow?.Cancel();
            Release();
        }

        bool WantsToQuit()
        {
            Exit();
            // A window-close or review stop uses the same checkpoint and photo
            // drain as Escape. FinishExit supplies the resulting process code.
            if (Flow?.Session != null || Flow?.Busy == true || photos?.Pending == true ||
                publishing != null || previous != null || retrying != null) return false;
            Shutdown();
            return true;
        }

        void FinishExit()
        {
            if (shuttingDown) return;
            if (assembling != null)
            {
                if (!assembling.IsCompleted) return;
                if (assembling.Exception != null) exitCode = 1;
            }
            if (Updates?.Active == true) Updates.Poll(Time.realtimeSinceStartupAsDouble, false);
            if (Flow?.Poll() == true && Flow.Problem != null) exitCode = 1;
            if (Flow?.Busy == true || photos?.Pending == true) return;
            if (publishing != null)
            {
                if (!publishing.IsCompleted) return;
                if (publishing.Status != TaskStatus.RanToCompletion) exitCode = 1;
                publishing = null;
            }
            if (previous != null)
            {
                if (!previous.IsCompleted) return;
                if (previous.Status != TaskStatus.RanToCompletion || !previous.Result) exitCode = 1;
                previous = null;
            }
            if (retrying != null)
            {
                if (!retrying.IsCompleted) return;
                retrying = null;
            }
            Shutdown();
            Application.Quit(exitCode);
        }

        void Shutdown()
        {
            if (shuttingDown) return;
            shuttingDown = true;
            SaveSettings();
            Leave();
            if (Flow?.Problem != null) exitCode = 1;
        }

        void OnDestroy()
        {
            Application.wantsToQuit -= WantsToQuit;
            Application.deepLinkActivated -= OpenDocument;
            RenderPipelineManager.endCameraRendering -= Rendered;
#if LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR
            RenderPipelineManager.beginCameraRendering -= Rendering;
#endif
            if (rendererUI) rendererUI.UnregisterUIReloadCallback(Mount);
            Shutdown();
            installed?.Dispose();
            if (target) Destroy(target);
            if (canvas) Destroy(canvas);
            if (panel) Destroy(panel);
            BeforeAdvance = null;
            RenderedSeat = null;
            ReviewOutput = null;
        }
    }
}

using System;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using PlayMode = Labyrinth.Contracts.PlayMode;
using UnityEngine;
using UnityEngine.UIElements;

namespace Labyrinth.Player
{
    // All navigation is built here. No scene references, inspector fields or
    // menu-only world are needed to reach an offline save.
    internal sealed class DeckUI
    {
        readonly DesktopPlayer player;
        readonly VisualElement cover, page;
        readonly ScrollView menu;
        readonly HeadsUp hud;
        readonly HuntHud hunt;
        bool hunting;
        readonly Label toast;
        Action back;
        AtlasPanel atlas;
        Label problem, phase, percent, updates;
        Button cancel, retryUpdate, previousBuild, join, createRoom;
        TextField roomName, islandSeed;
        VisualElement library;
        bool home;
        VisualElement level;
        double clearToast;
#if UNITY_WEBGL && !UNITY_EDITOR
        double joinStart;
        int lastSecond;
        string lastPhase;
        const string ExitLabel = "Back to rooms";
#else
        const string ExitLabel = "Quit";
#endif

        public DeckUI(DesktopPlayer player, VisualElement root)
        {
            this.player = player;
            root.AddToClassList("lab");
            cover = Add(root, new VisualElement(), "cover");
            cover.StretchToParentSize();
            var painting = Add(cover, new VisualElement());
            painting.StretchToParentSize();
            painting.pickingMode = PickingMode.Ignore;
            painting.generateVisualContent += TitlePainting.Paint;
            menu = Add(cover, new ScrollView(ScrollViewMode.Vertical), "menu");
            menu.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            menu.contentContainer.AddToClassList("lab-menu-content");
            page = Add(menu, new VisualElement(), "page");
            page.RegisterCallback<FocusInEvent>(evt =>
            {
                if (evt.target is VisualElement element && page.Contains(element))
                    menu.ScrollTo(element);
            });
            hud = new HeadsUp(root);
            hunt = new HuntHud(root);
            Meter = new FrameMeter(root);
            toast = Text(root, "", "prompt");
            toast.AddToClassList("lab-toast");
            toast.style.display = DisplayStyle.None;
            toast.pickingMode = PickingMode.Ignore;
        }

        public bool Playing { get; private set; }
        public FrameMeter Meter { get; }
        public bool AcceptsDocuments { get; private set; }

        internal static T Add<T>(VisualElement parent, T child, string style = null) where T : VisualElement
        {
            if (style != null) child.AddToClassList("lab-" + style);
            parent.Add(child);
            return child;
        }

        internal static Label Text(VisualElement parent, string copy, string style) =>
            Add(parent, new Label(copy) { enableRichText = false }, style);

        static Button Choice(VisualElement parent, string copy, Action action, bool primary = false)
        {
            var button = Add(parent, new Button(action) { text = copy, enableRichText = false }, "choice");
            if (primary) button.AddToClassList("lab-primary");
            return button;
        }

        void Pair(string first, Action choose, string second, Action other)
        {
            var row = Add(page, new VisualElement(), "row");
            Choice(row, first, choose).AddToClassList("lab-first");
            Choice(row, second, other);
        }

        void Page(string title, Action onBack, bool main = false, bool documents = false)
        {
            CloseAtlas();
            back = onBack;
            home = false;
            Playing = false;
            AcceptsDocuments = documents;
            hud.Hide();
            hunt.Hide();
            cover.style.display = DisplayStyle.Flex;
            page.Clear();
            menu.scrollOffset = Vector2.zero;
            problem = null;
            updates = null;
            retryUpdate = previousBuild = join = null;
            level = null;
            var mark = Add(page, new VisualElement(), "mark");
            Add(mark, new VisualElement(), "sun").generateVisualContent += TitlePainting.Sun;
            Text(mark, "SAFFRON MILL", "studio");
            var heading = Text(page, title, "heading");
            if (main) heading.AddToClassList("lab-name");
        }

        void Focus(VisualElement element) => element.schedule.Execute(() => element.Focus());
        public void Back() => back?.Invoke();

        public void Notice(string message)
        {
            toast.text = message;
            toast.style.display = DisplayStyle.Flex;
            clearToast = Time.unscaledTimeAsDouble + 3;
        }

        public void Refresh()
        {
            if (clearToast > 0 && Time.unscaledTimeAsDouble >= clearToast)
            {
                clearToast = 0;
                toast.style.display = DisplayStyle.None;
            }
            if (updates != null)
            {
                if (updates.text != player.Updates.Status) updates.text = player.Updates.Status;
                retryUpdate?.SetEnabled(player.CanRecover);
                previousBuild?.SetEnabled(player.CanRestore);
                join?.SetEnabled(player.Updates.Connected);
            }
            if (level == null) return;
            var job = player.Flow;
            var update = job.Progress;
            int amount = Mathf.FloorToInt(update.Fraction * 100);
            if (job.Cancelling) phase.text = "Cancelling…";
#if UNITY_WEBGL && !UNITY_EDITOR
            else if (job.Pending?.Mode == PlayMode.Join && !string.IsNullOrEmpty(update.Phase))
            {
                int elapsed = (int)(Time.realtimeSinceStartupAsDouble - joinStart);
                if (lastSecond != elapsed || lastPhase != update.Phase)
                {
                    lastSecond = elapsed;
                    lastPhase = update.Phase;
                    phase.text = LaunchFlow.JoinCaption(update.Phase, elapsed);
                }
            }
#endif
            else if (!string.IsNullOrWhiteSpace(update.Phase)) phase.text = update.Phase;
            if (amount != lastPercent)
            {
                lastPercent = amount;
                level.style.width = Length.Percent(amount);
                percent.text = amount + "%";
            }
            cancel.SetEnabled(!job.Cancelling);
        }

        int lastPercent;

        void UpdateStatus()
        {
            if (player.Updates?.Active != true) return;
            updates = Text(page, player.Updates.Status, "note");
            Refresh();
        }

        public void Title()
        {
            Page("Labyrinth", player.Exit, main: true, documents: true);
            Text(page, "Find the Tideglass. Bring it home.", "intro");
#if UNITY_WEBGL && !UNITY_EDITOR
            BrowserHome();
#else
            var profiles = player.Flow.Profiles;
            if (profiles.Count > 0)
            {
                Focus(Choice(page, "Continue solo", () => player.Begin(PlayRequest.Continue(profiles[0].Id)), true));
                Pair("Saved voyages", Profiles, "Create world", Create);
            }
            else Focus(Choice(page, "Play solo", Create, true));
            Choice(page, "Join a room", Join);
            Pair("Settings", () => Settings(Title), "Quit", player.Exit);
            if (player.Updates?.Active == true)
            {
                Choice(page, "Updates and recovery", () => Recovery());
                UpdateStatus();
            }
            if (player.Flow.Problem != null)
            {
                Problem(player.Flow.Problem);
                Choice(page, "Refresh saved voyages", player.Title);
            }
#endif
        }

        void Profiles()
        {
            Page("Saved voyages", Title);
            Text(page, "Each crew keeps its own history, even on the same chart.", "note");
            var list = Add(page, new VisualElement(), "library");
            var profiles = player.Flow.Profiles;
            for (int i = 0; i < profiles.Count; ++i)
            {
                var p = profiles[i];
                string name = string.IsNullOrWhiteSpace(p.Name) ? "Voyage " + (i + 1) : p.Name;
                // A missing seed can mean an unreadable history. Keep the
                // session's label without making a guess about the chart.
                if (p.Seed.HasValue)
                {
                    string digits = StartOptions.Digits(p.Seed.Value);
                    if (Array.IndexOf(name.Split(' '), digits) < 0)
                        name += "\nSeed  " + digits;
                }
                var button = Choice(list, name, () => player.Begin(PlayRequest.Continue(p.Id)));
                if (i == 0) Focus(button);
            }
            Choice(page, "Back", Title);
        }

        TextField Field(string label, string value, Action submit, bool focus = true)
        {
            Text(page, label, "subtitle");
            var field = Add(page, new TextField { value = value }, "field");
            // Never truncate an overlong paste into a different valid seed.
            field.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.KeypadEnter) return;
                evt.StopPropagation();
                submit();
            }, TrickleDown.TrickleDown);
            if (focus) Focus(field);
            return field;
        }

        void Create()
        {
            Page("Create world", Title);
            Text(page, "Start a new solo voyage. Your earlier saves stay separate.", "intro");
            TextField seed = null;
            void Submit() => Try(() => StartOptions.Create(seed.value));
            seed = Field("World seed", StartOptions.Digits(Rules.DrawSeed()), Submit);
            Text(page, "Enter a whole number from 0 to 18446744073709551615.", "note");
            Choice(page, "Create world", Submit, true);
            Pair("Draw another seed", () =>
            {
                seed.value = StartOptions.Digits(Rules.DrawSeed());
                seed.Focus();
                seed.SelectAll();
                Problem("");
            }, "Back", Title);
        }

        void Join()
        {
            Page("Join a room", Title, documents: true);
            Text(page, "Bring an invitation for a crew of up to four.", "intro");
            TextField invite = null;
#if UNITY_WEBGL && !UNITY_EDITOR
            void Submit() => Try(() =>
            {
                string code = DesktopInput.BrowserRoom(invite.value);
                if (code.Length == 0) throw new FormatException("Paste a room code or an invitation.");
                return Invitations.Parse(code);
            });
#else
            void Submit() => Try(() => Invitations.Parse(invite.value));
#endif
            invite = Field("Invitation or room code", "", Submit);
            join = Choice(page, "Join room", Submit, true);
#if !UNITY_WEBGL || UNITY_EDITOR
            Choice(page, "Open a private return ticket", Ticket);
#endif
            Choice(page, "Back", Title);
            UpdateStatus();
        }

        void Ticket()
        {
            Page("Return to a crew", Join, documents: true);
            Text(page, "Open your .labyrinth file with Labyrinth, or enter its full path here. Keep this ticket private.", "intro");
            TextField file = null;
            void Submit() => Try(() => Invitations.ReadTicket(file.value));
            file = Field("Local ticket file", "", Submit);
            join = Choice(page, "Rejoin", Submit, true);
            Choice(page, "Back", Join);
            UpdateStatus();
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        void BrowserHome()
        {
            home = true;
            // Typing starts here, for keyboard players and the browser voyage.
            roomName = Field("Room name (optional)", "", SubmitRoom);
            islandSeed = Field("Island seed (optional)", "", SubmitRoom, focus: false);
            createRoom = Choice(page, "Create room", SubmitRoom, true);
            createRoom.SetEnabled(false);
            problem = Text(page, "", "problem");
            problem.style.display = DisplayStyle.None;
            Pair("Join with a code", Join, "Settings", () => Settings(Title));
            if (player.Journal.Played > 0) Choice(page, "Journal of past runs", () => Journal(Title));
            library = Add(page, new VisualElement(), "library");
            Text(library, "Your rooms", "section-title");
            Text(library, "Loading your rooms…", "note");
            player.Rooms.List();
        }

        void SubmitRoom()
        {
            if (player.Rooms.Busy || player.Rooms.Rooms == null) return;
            string name = roomName.value.Trim();
            if (name.Length == 0) name = UnusedName();
            if (name.Length > 48 || Control(name))
            {
                Problem("Check the room name and island seed, then try again.");
                return;
            }
            string seed = null;
            if (!string.IsNullOrWhiteSpace(islandSeed.value))
            {
                try { seed = StartOptions.Digits(Rules.ParseSeed(islandSeed.value.Trim())); }
                catch (FormatException error) { Problem(error.Message); return; }
            }
            Problem("");
            createRoom.SetEnabled(false);
            player.Rooms.Create(name, seed);
        }

        static bool Control(string value)
        {
            for (int i = 0; i < value.Length; ++i)
                if (value[i] < ' ') return true;
            return false;
        }

        string UnusedName()
        {
            string pick = "Saltwater Bay";
            int number = 1;
            while (Taken(pick)) pick = "Saltwater Bay " + (++number).ToString();
            return pick;
        }

        bool Taken(string name)
        {
            var rooms = player.Rooms.Rooms;
            for (int i = 0; i < rooms.Length; ++i)
                if (rooms[i].Name == name) return true;
            return false;
        }

        public void RoomsReady()
        {
            if (player.Rooms.Kind == "delete" && player.Rooms.Problem != null) Problem(player.Rooms.Problem);
            if (!home) return;
            FillRooms();
        }

        void FillRooms()
        {
            library.Clear();
            Text(library, "Your rooms", "section-title");
            createRoom.SetEnabled(!player.Rooms.Busy && player.Rooms.Rooms != null);
            if (player.Rooms.Problem != null) Problem(player.Rooms.Problem);
            var rooms = player.Rooms.Rooms;
            if (rooms == null)
            {
                Choice(library, "Try again", () => player.Rooms.List());
                return;
            }
            if (rooms.Length == 0)
            {
                Text(library, "No saved rooms yet.", "note");
                return;
            }
            for (int i = 0; i < rooms.Length; ++i)
            {
                var room = rooms[i];
                var card = Add(library, new VisualElement(), "room");
                var open = Choice(card, room.Name, () => player.Begin(PlayRequest.Join(room.Id)));
                open.AddToClassList("lab-room-name");
                open.tooltip = room.Name;
                if (!string.IsNullOrEmpty(room.Seed)) Text(card, "Seed " + room.Seed, "room-seed");
                var row = Add(card, new VisualElement(), "row");
                Choice(row, "Copy invite", () => CopyInvite(room)).AddToClassList("lab-first");
                Choice(row, "Delete", () => ConfirmDelete(room));
            }
        }

        void CopyInvite(BrowserRooms.Entry room)
        {
            string link = BrowserRooms.Invite(room.Id);
            if (player.Rooms.Copy(link)) Notice("Invitation copied.");
            else Problem(link);
        }

        void ConfirmDelete(BrowserRooms.Entry room)
        {
            Page("Delete this room?", Title);
            Text(page, "This permanently deletes " + room.Name + " and its saved game for everyone.", "intro");
            Choice(page, "Delete room", () => player.Rooms.Delete(room.Id), true);
            Choice(page, "Cancel", Title);
        }
#endif

        public void Try(Func<PlayRequest> select)
        {
            try { player.Begin(select()); }
            catch (FormatException error) { Problem(error.Message); }
        }

        void Problem(string message)
        {
            problem ??= Text(page, "", "problem");
            problem.text = message;
            problem.style.display = string.IsNullOrEmpty(message) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        public void Busy(PlayRequest request)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            joinStart = Time.realtimeSinceStartupAsDouble;
            lastSecond = -1;
#endif
            Page(request.Mode switch
            {
                PlayMode.Create => "Surveying the island",
                PlayMode.Join => "Joining the crew",
                _ => "Opening the chart"
            }, player.Flow.Cancel);
            Text(page, request.Mode switch
            {
                PlayMode.Create => "Seed  " + StartOptions.Digits(request.Seed),
#if UNITY_WEBGL && !UNITY_EDITOR
                PlayMode.Join => "Keep this tab open. A new island may need two minutes to start.",
#else
                PlayMode.Join => "Room  " + request.Room,
#endif
                _ => "Restoring your saved expedition"
            }, "intro");
            var row = Add(page, new VisualElement(), "row");
            phase = Text(row, "Preparing…", "note");
            phase.AddToClassList("lab-phase");
            percent = Text(row, "", "caption");
            level = Add(Add(page, new VisualElement(), "track"), new VisualElement(), "level");
            lastPercent = -1;
            cancel = Choice(page, "Cancel", player.Flow.Cancel);
            Refresh();
        }

        public void Waiting(string title)
        {
            Page(title, player.Exit);
        }

        public void Fatal(string message)
        {
            Page("Unable to start", player.Exit);
            Text(page, message, "intro");
            Focus(Choice(page, ExitLabel, player.Exit, true));
        }

        public void Failed(string message)
        {
            Page("Voyage interrupted", player.Title);
            Text(page, message, "intro");
            var retry = player.Flow.Retry;
            if (retry != null && (retry.Mode != PlayMode.Join || player.Updates?.Connected != false))
                Focus(Choice(page, "Try again", () => player.Begin(retry), true));
            Choice(page, "Return to title", player.Title);
            if (player.Updates?.Active == true) Choice(page, "Updates and recovery", () => Recovery());
            Choice(page, ExitLabel, player.Exit);
        }

        public void Recovery(string message = null)
        {
            Page("Updates and recovery", Title);
            Text(page, "Updates download while you play and take effect when you next open Labyrinth.", "intro");
            retryUpdate = Choice(page, "Retry update", player.RetryUpdate);
            Text(page, "Reopening the previous verified build restores its local saves. Shared rooms stay as they are.", "note");
            previousBuild = Choice(page, "Reopen previous build", player.Previous);
            Focus(Choice(page, "Back", Title, true));
            UpdateStatus();
            if (message != null) Problem(message);
        }

        public void Inspect(Camera lens, Func<ViewFrame> current, bool hosted, AtlasWildlife wildlife)
        {
            try
            {
                atlas = new AtlasPanel(cover.parent, lens, current, hosted, wildlife, player.Resume);
                Playing = AcceptsDocuments = false;
                hud.Hide();
                hunt.Hide();
                back = player.Resume;
            }
            catch (Exception error)
            {
                Debug.LogWarning(error.Message);
                player.Resume();
                Notice("Could not open the survey.");
            }
        }

        // Review capture can advance a book it explicitly opened. This
        // never changes the camera, player commands or authority state.
        internal void InspectPage(AtlasPage page) => atlas?.Switch(page);

        void CloseAtlas()
        {
            atlas?.Dispose();
            atlas = null;
        }

        public void Enter()
        {
            CloseAtlas();
            Playing = true;
            AcceptsDocuments = false;
            cover.style.display = DisplayStyle.None;
            page.Clear();
            updates = null;
            level = null;
            hud.Reset();
            hunt.Reset();
#if UNITY_WEBGL && !UNITY_EDITOR
            back = Controls;
#else
            back = player.Exit;
#endif
        }

        public void Show(PlaySnapshot view, byte selected)
        {
            hunting = view.Hunt != null;
            if (!Playing) return;
            if (!hunting) { hud.Show(view, selected, player.Settings.Prompts); return; }
            hud.Hide();
            hunt.Show(view, selected, player.Settings.Prompts);
        }

        public void Controls()
        {
            Page("Controls", player.Resume);
            Text(page, "The world keeps moving while you read.", "note");
            void Binding(string key, string action)
            {
                var row = Add(page, new VisualElement(), "row");
                Text(row, key, "key");
                Text(row, action, "binding");
            }
            Binding("WASD", "Move   /   Mouse to look");
            Binding("Shift", "Run");
            if (hunting) HuntControls(Binding);
            else
            {
            Binding("E", "Use, trade, strike, pass, help or secure");
            Binding("Q", "Set down or cancel a reach");
            Binding("1 to 3", "Food   /   Spear   /   Foot wraps");
            Binding("4", "Talk to a resident or use the job box");
            Binding("F", "Call out");
            Binding("R", "Recover the barrel");
            Binding("Z", "Sleep");
            Binding("N", "Next voyage or retry");
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            Binding("Esc", "Release the mouse");
#else
            Binding("F12", "Take a photograph");
            Binding("Esc", "Exit while playing");
#endif
            if (hunting)
            {
                string notes = HuntWords.Notes(player.Current);
                Text(page, "What you know", "section-title").style.marginTop = 14;
                Text(page, notes.Length > 0 ? notes : "Nothing yet. People and old stones know things.", "note");
            }
            Focus(Choice(page, "Resume", player.Resume, true));
            if (hunting) Choice(page, "Journal of past runs", () => Journal(Controls));
            Pair("Settings", () => Settings(Controls), "Return to title", player.Title);
            UpdateStatus();
        }

        void HuntControls(Action<string, string> binding)
        {
            binding("Click or C", "Strike with the weapon in hand");
            binding("Space", "Dodge the way you are moving");
            binding("E", "Talk, search, take, climb, lift or help up");
            binding("1 to 4", "Choose a pocket, or an answer");
            binding("X", "Use, throw or drink what is in that pocket");
            binding("Q", "Set down the Tideglass, or empty that pocket");
            binding("L", "Lantern on or off");
            binding("F", "Call out");
            binding("Z", "Sleep until dawn, by a bed or a fire");
            binding("N", "Start again when a run has ended");
        }

        void Journal(Action done)
        {
            Page("Journal", done);
            Text(page, "Nothing carries over between runs except what you know.", "note");
            foreach (string line in player.Journal.Pages()) Text(page, line, "binding");
            var past = player.Journal.Runs;
            if (past.Count > 0) Text(page, "Past runs", "section-title").style.marginTop = 14;
            for (int i = 0; i < past.Count; i++) Text(page, Player.Journal.Line(past[i]), "note");
            Focus(Choice(page, "Back", done, true));
        }

        void Settings(Action done)
        {
            var settings = player.Settings;
            void Save() { player.SaveSettings(); done(); }
            Page("Settings", Save);
            void Range(string label, int value, int low, int high, string unit, Action<int> apply)
            {
                var row = Add(page, new VisualElement(), "row");
                Text(row, label, "subtitle");
                var caption = Text(row, value + unit, "caption");
                var slider = Add(page, new SliderInt(low, high) { value = value }, "slider");
                slider.tooltip = label;
                slider.RegisterValueChangedCallback(evt =>
                {
                    apply(evt.newValue);
                    caption.text = evt.newValue + unit;
                    player.ChangeSettings();
                });
            }
            void Switch(string label, bool value, Action<bool> apply)
            {
                var toggle = Add(page, new Toggle { text = label, value = value }, "toggle");
                toggle.RegisterValueChangedCallback(evt =>
                {
                    apply(evt.newValue);
                    player.ChangeSettings();
                });
            }
#if UNITY_WEBGL && !UNITY_EDITOR
            {
                var row = Add(page, new VisualElement(), "row");
                Text(row, "Picture quality", "subtitle");
                string Grade() => settings.AutoResolution ? "Auto (up to High)" : SceneQuality.Names[settings.Quality];
                var caption = Text(row, Grade(), "caption");
                var slider = Add(page, new SliderInt(0, SceneQuality.Names.Length) { value = settings.PictureOption }, "slider");
                slider.tooltip = "Auto adjusts 3D resolution to aim for 60 FPS";
                slider.RegisterValueChangedCallback(evt =>
                {
                    settings.PictureOption = evt.newValue;
                    caption.text = Grade();
                    player.ChangeSettings();
                });
            }
#endif
            Range("Look sensitivity", settings.Sensitivity, 25, 300, "%", x => settings.Sensitivity = x);
            Range("Vertical field of view", settings.FieldOfView, 50, 90, "°", x => settings.FieldOfView = x);
            Range("Deck motion", settings.DeckMotion, 0, 100, "%", x => settings.DeckMotion = x);
            Range("Volume", settings.Volume, 0, 100, "%", x => settings.Volume = x);
            Switch("Invert vertical look", settings.InvertY, x => settings.InvertY = x);
            Switch("Show interaction prompts", settings.Prompts, x => settings.Prompts = x);
            Choice(page, "Done", Save, true);
        }
    }
}

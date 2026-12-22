using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.UIElements;

namespace Labyrinth.Player
{
    // The hunter's own body and pockets, whoever is talking, and the two
    // moments a run stops to say something. Nothing here marks the world.
    internal sealed class HuntHud
    {
        readonly MazeSigns signs = new MazeSigns();

        readonly VisualElement group, body, boss, bossBar, talk, card, ending, flash;
        readonly Label peril, day, gear, coins, company, status, prompt, bossName, speaker, how, speech, cardText, cardKeys, endTitle, endText, endKey;
        readonly Label[] pockets = new Label[RunRules.Pockets], answers = new Label[4];
        readonly VisualElement bar, vitals;
        PlaySnapshot view, shown;
        int health, most, oil, warmth, threat, bossHealth, keeper = -1;
        byte dawn;
        bool lit;
        byte slot = byte.MaxValue;
        uint run = uint.MaxValue;
        bool awake;
        double cardUntil, chosen, struck = double.NegativeInfinity;
        Ware inside;
        readonly Label[] everything;
        int width, height;

        public HuntHud(VisualElement root)
        {
            group = DeckUI.Add(root, new VisualElement(), "hunt");
            group.pickingMode = PickingMode.Ignore;
            flash = DeckUI.Add(group, new VisualElement(), "flash");
            flash.pickingMode = PickingMode.Ignore;

            var top = vitals = DeckUI.Add(group, new VisualElement(), "vitals");
            body = DeckUI.Add(top, new VisualElement(), "hearts");
            body.generateVisualContent += Body;
            peril = DeckUI.Text(top, "", "small");
            day = DeckUI.Text(top, "", "small");
            gear = DeckUI.Text(top, "", "small");
            coins = DeckUI.Text(top, "", "small");
            company = DeckUI.Text(top, "", "small");

            boss = DeckUI.Add(group, new VisualElement(), "boss");
            bossName = DeckUI.Text(boss, "", "boss-name");
            bossBar = DeckUI.Add(boss, new VisualElement(), "boss-bar");
            bossBar.generateVisualContent += Boss;

            card = DeckUI.Add(group, new VisualElement(), "card");
            cardText = DeckUI.Text(card, "", "speech");
            cardKeys = DeckUI.Text(card, "", "small");

            var low = DeckUI.Add(group, new VisualElement(), "low");
            talk = DeckUI.Add(low, new VisualElement(), "talk");
            var line = DeckUI.Add(talk, new VisualElement(), "row");
            speaker = DeckUI.Text(line, "", "speaker");
            how = DeckUI.Text(line, "1 to 4 to answer   /   Walk off to leave", "how");
            speech = DeckUI.Text(talk, "", "speech");
            for (int i = 0; i < answers.Length; i++) answers[i] = DeckUI.Text(talk, "", "answer");
            status = DeckUI.Text(low, "", "prompt");
            status.AddToClassList("lab-status");
            prompt = DeckUI.Text(low, "", "prompt");
            prompt.AddToClassList("lab-act");
            bar = DeckUI.Add(low, new VisualElement(), "inventory");
            for (int i = 0; i < pockets.Length; i++)
            {
                pockets[i] = DeckUI.Text(bar, "", "prompt");
                pockets[i].AddToClassList("lab-slots");
            }

            ending = DeckUI.Add(group, new VisualElement(), "ending");
            endTitle = DeckUI.Text(ending, "", "heading");
            endText = DeckUI.Text(ending, "", "speech");
            endKey = DeckUI.Text(ending, "", "speaker");
            everything = new[] { peril, day, gear, coins, company, status, prompt, speaker, how, speech, cardText, cardKeys, endText, endKey, bossName };
            foreach (var label in group.Query<Label>().ToList()) label.pickingMode = PickingMode.Ignore;
            Hide();
        }

        static string Capital(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);
        static void On(VisualElement e, bool on)
        {
            var want = on ? DisplayStyle.Flex : DisplayStyle.None;
            if (e.style.display != want) e.style.display = want;
        }

        static void Set(Label label, string value)
        {
            if (label.text != value) label.text = value;
            On(label, value.Length > 0);
        }

        public void Hide() => On(group, false);
        public void Reset() { shown = null; slot = byte.MaxValue; }

        void Fit()
        {
            if (width == Screen.width && height == Screen.height) return;
            width = Screen.width;
            height = Screen.height;
            var reference = DesktopPlayer.MenuReference;
            float scale = Mathf.Min((float)width / reference.x, (float)height / reference.y);
            float size = Mathf.Clamp(14 / scale, 18, 30);
            foreach (var label in everything) label.style.fontSize = size;
            foreach (var label in answers) label.style.fontSize = size;
            foreach (var label in pockets) label.style.fontSize = size * .9f;
            speaker.style.fontSize = size * 1.1f;
        }

        public void Show(PlaySnapshot next, byte selected, bool prompts)
        {
            view = next;
            On(group, true);
            Fit();
            double now = Time.unscaledTimeAsDouble;
            var state = next.Hunt;
            var v = state.Crew[next.Seat];
            bool over = next.Won || next.Wipe;
            if (run != next.Run)
            {
                run = next.Run;
                awake = state.Awake;
                dawn = state.Day;
                health = v.Health;
                bool fresh = state.Ticks < 60 * Rules.Hz && !over;
                cardUntil = fresh ? now + 16 : 0;
                if (fresh)
                {
                    Set(cardText, HuntWords.Start(next));
                    Set(cardKeys, "Click or C   Strike     Space   Dodge     X   Use pocket     L   Lantern     F1   Help");
                }
            }
            if (state.Awake && !awake)
            {
                cardUntil = now + 9;
                Set(cardText, HuntWords.Stolen(next.HuntPlan));
                Set(cardKeys, "Q   Put it down to fight     E   Lift it again");
            }
            awake = state.Awake;
            if (state.Day != dawn)
            {
                // What the night did, and what another one would do.
                dawn = state.Day;
                string news = HuntWords.DawnCard(next.HuntPlan, state);
                if (news.Length > 0 && !over)
                {
                    cardUntil = now + 14;
                    Set(cardText, news);
                    Set(cardKeys, "");
                }
            }
            if (v.Health < health) struck = now;
            float red = Mathf.Clamp01(1 - (float)(now - struck) / .45f);
            // Two points left is one bad bite. Say so without a sound.
            float low = v.Health > 0 && v.Health <= 2 && !over ? .16f + .08f * Mathf.Sin((float)(now % 100) * 4.2f) : 0;
            flash.style.opacity = Mathf.Max(red * .5f, low);

            int fought = over ? -1 : FoeWords.Keeper(state, next.Crew[next.Seat].Position);
            On(boss, fought >= 0);
            if (fought >= 0 && (keeper != fought || bossHealth != state.Foes[fought].Health))
            {
                if (keeper != fought) bossName.text = Capital(Foes.Card(state.Foes[fought].Kind).Name);
                keeper = fought;
                bossHealth = state.Foes[fought].Health;
                bossBar.MarkDirtyRepaint();
            }
            int fill = Mathf.CeilToInt(v.Oil / (float)RunRules.MostOil * 60);
            int warm = next.HuntPlan.Edition > 1 && next.HuntPlan.Card.Cold ? Mathf.CeilToInt(state.Warmth[next.Seat] / (float)IslandRules.MostWarmth * 60) : -1;
            if (health != v.Health || most != v.Most || oil != fill || warmth != warm || lit != v.Lit || threat != state.Threat)
            {
                health = v.Health; most = v.Most; oil = fill; warmth = warm; lit = v.Lit; threat = state.Threat;
                body.MarkDirtyRepaint();
            }

            On(card, now < cardUntil && !over && v.Speaker < 0);
            if (slot == selected && !HuntWords.Stale(shown, next)) return;
            shown = next;
            if (slot != selected || v.Pocket[selected] != inside) { chosen = now; inside = v.Pocket[selected]; }
            slot = selected;

            // The summary says how it went. The gauges would only sit behind it.
            On(ending, over);
            On(vitals, !over);
            On(bar, !over);
            if (over)
            {
                endTitle.text = next.Won ? "You got away with it" : "The run is over";
                Set(endText, HuntWords.Summary(next));
                Set(endKey, "N   Start a new run");
                On(talk, false);
                Set(status, ""); Set(prompt, "");
                return;
            }
            Set(peril, HuntWords.Peril(state));
            Set(day, "Day " + state.Day + "   /   " + HuntWords.Hour(next.Clock, state.Awake));
            Set(gear, HuntWords.Gear(v));
            Set(coins, state.Coins + (state.Coins == 1 ? " coin" : " coins"));
            Set(company, HuntWords.Company(state));
            On(talk, v.Speaker >= 0);
            if (v.Speaker >= 0)
            {
                speaker.text = HuntWords.Speaker(next);
                speech.text = HuntWords.Speech(next);
                for (int i = 0; i < answers.Length; i++)
                {
                    Set(answers[i], HuntWords.Answer(next, i));
                    answers[i].EnableInClassList("lab-chosen", i == selected);
                }
            }
            for (int i = 0; i < pockets.Length; i++)
            {
                pockets[i].text = HuntWords.Slot(next, i);
                pockets[i].EnableInClassList("lab-chosen", i == selected);
            }
            string message = HuntWords.Status(next), here = signs.Read(next);
            if (message.Length == 0) message = here;
#if UNITY_WEBGL && !UNITY_EDITOR
            if (prompts && !DesktopInput.Pointing && message.Length == 0)
                message = "Click to look around     WASD to move     Shift to run";
#endif
            Set(status, message);
            Set(prompt, prompts && next.Crew[next.Seat].Life != Condition.Down ? Action(next, v, selected, now - chosen < 5) : "");
        }

        // A pocket says what it is for when it is chosen, and when it is wanted.
        static string Action(PlaySnapshot view, Vital v, byte slot, bool fresh)
        {
            // The answers carry their own numbers. Say only what went wrong.
            if (v.Speaker >= 0) return v.Hint == RunHint.Choose ? "" : HuntWords.Use(view);
            string line = HuntWords.Use(view);
            for (int i = 0; i < view.Offers.Count; i++)
            {
                string offer = HuntWords.Offer(view, view.Offers[i]);
                if (offer.Length == 0) continue;
                if (line.Length == 0) line = offer;
                else if (offer[0] != 'E') line += "     " + offer;
            }
            return line.Length == 0 && v.Count[slot] > 0 && view.Holder != view.Seat && (fresh || HuntWords.Wanted(view, slot))
                ? HuntWords.Pocket(view, slot) : line;
        }

        static readonly Color blood = new Color32(214, 74, 66, 255), hollow = new Color32(10, 35, 46, 210),
            pale = new Color32(255, 227, 162, 255), amber = new Color32(244, 172, 80, 255), frost = new Color32(150, 205, 224, 255);

        static void Heart(Painter2D p, float x, float y, float s, Color ink, float share)
        {
            void Shape()
            {
                p.BeginPath();
                p.MoveTo(new Vector2(x + s * .5f, y + s * .95f));
                p.BezierCurveTo(new Vector2(x - s * .18f, y + s * .45f), new Vector2(x + s * .08f, y - s * .12f), new Vector2(x + s * .5f, y + s * .24f));
                p.BezierCurveTo(new Vector2(x + s * .92f, y - s * .12f), new Vector2(x + s * 1.18f, y + s * .45f), new Vector2(x + s * .5f, y + s * .95f));
                p.ClosePath();
            }
            p.fillColor = hollow;
            Shape();
            p.Fill();
            p.strokeColor = pale;
            p.lineWidth = 1.6f;
            if (share >= 1) { p.fillColor = ink; Shape(); p.Fill(); }
            else if (share > 0)
            {
                p.fillColor = ink;
                p.BeginPath();
                p.MoveTo(new Vector2(x + s * .5f, y + s * .95f));
                p.BezierCurveTo(new Vector2(x - s * .18f, y + s * .45f), new Vector2(x + s * .08f, y - s * .12f), new Vector2(x + s * .5f, y + s * .24f));
                p.ClosePath();
                p.Fill();
            }
            Shape();
            p.Stroke();
        }

        void Body(MeshGenerationContext context)
        {
            var p = context.painter2D;
            const float size = 22, step = 27;
            for (int i = 0; i * 2 < most; i++) Heart(p, 2 + i * step, 2, size, blood, (health - i * 2) / 2f);
            // Oil, under a small flame that is out when the lantern is.
            float y = 38;
            p.fillColor = lit ? amber : hollow;
            p.BeginPath();
            p.MoveTo(new Vector2(9, y - 7));
            p.BezierCurveTo(new Vector2(17, y + 1), new Vector2(15, y + 8), new Vector2(9, y + 8));
            p.BezierCurveTo(new Vector2(3, y + 8), new Vector2(1, y + 1), new Vector2(9, y - 7));
            p.ClosePath();
            p.Fill();
            Bar(p, 24, y - 2, 140, 8, oil / 60f, amber);
            if (warmth >= 0) Bar(p, 24, y + 9, 140, 5, warmth / 60f, warmth < 15 ? pale : frost);
            // How bad the island has become.
            for (int i = 0; i < RunRules.MostThreat; i++)
            {
                float x = 9 + i * 18, top = 56;
                p.fillColor = i < threat ? blood : hollow;
                p.BeginPath();
                p.MoveTo(new Vector2(x - 6, top));
                p.LineTo(new Vector2(x + 6, top));
                p.LineTo(new Vector2(x, top + 13));
                p.ClosePath();
                p.Fill();
            }
        }

        static void Bar(Painter2D p, float x, float y, float wide, float tall, float share, Color ink)
        {
            void Box(float w)
            {
                p.BeginPath();
                p.MoveTo(new Vector2(x, y)); p.LineTo(new Vector2(x + w, y));
                p.LineTo(new Vector2(x + w, y + tall)); p.LineTo(new Vector2(x, y + tall));
                p.ClosePath();
                p.Fill();
            }
            p.fillColor = hollow;
            Box(wide);
            p.fillColor = ink;
            if (share > 0) Box(wide * Mathf.Min(1, share));
        }

        void Boss(MeshGenerationContext context)
        {
            var area = context.visualElement.contentRect;
            int crew = 0;
            foreach (var p in view.Crew) if (p.Occupied) crew++;
            float full = keeper < 1 ? 0 : Mathf.Max(bossHealth, RunState.Whole(view.Hunt.Foes[keeper].Kind, view.Hunt.Threat, crew, keeper == 1));
            Bar(context.painter2D, 0, 0, area.width, area.height, full > 0 ? bossHealth / full : 0, blood);
        }
    }
}

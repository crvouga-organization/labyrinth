using System.Text;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // Everything a run says on screen. It reads the hunter's own hint and
    // never works out range, price or permission for itself.
    public static partial class HuntWords
    {
        static readonly string[] Rings = { "the island", "the hedge ring", "the stone ring", "the heart of the maze" };

        const int Refresh = 6; // ticks between readings that nothing forced

        // The words follow what a sailor does, and otherwise every few ticks.
        // The clock stops on the tick that loses a run, so waiting for it to
        // move on would leave somebody dead in front of a screen that says nothing.
        public static bool Stale(PlaySnapshot shown, PlaySnapshot next)
        {
            if (shown == null || shown.Run != next.Run || shown.Won != next.Won || shown.Wipe != next.Wipe ||
                shown.Crew[shown.Seat].Life != next.Crew[next.Seat].Life) return true;
            if (next.Tick < shown.Tick || next.Tick >= shown.Tick + Refresh) return true;
            Vital a = shown.Hunt.Crew[shown.Seat], b = next.Hunt.Crew[next.Seat];
            return a.Hint != b.Hint || a.HintArg != b.HintArg || a.Page != b.Page || a.Speaker != b.Speaker;
        }

        public static string Thing(SpotKind kind) => kind switch
        {
            SpotKind.Chest => "the chest", SpotKind.Barrel => "the barrel", SpotKind.Fallen => "the body",
            SpotKind.Herb => "the herbs", SpotKind.RuneCoffer => "the carved coffer", SpotKind.KeyCoffer => "the iron coffer",
            SpotKind.BellCoffer => "the bronze coffer", SpotKind.Wreck => "the wreck", SpotKind.HollowTree => "the hollow tree",
            SpotKind.Cairn => "the cairn", SpotKind.Camp => "the camp", SpotKind.Board => "the notice board",
            SpotKind.Tablet => "the tablet", SpotKind.Lore => "the old stone", SpotKind.Mural => "the painted stone", SpotKind.TurnCoffer => "the coffer behind the door", SpotKind.Prize => "the sealed coffer", SpotKind.Grave => "the tomb", _ => "it"
        };

        static string Many(Ware ware, int count) => count > 1 ? count + " " + Wares.Card(ware).Name : Wares.Card(ware).Name;

        public static string Use(PlaySnapshot view)
        {
            var plan = view.HuntPlan;
            var run = view.Hunt;
            var v = run.Crew[view.Seat];
            int i = v.HintArg;
            Spot spot = i >= 0 && i < plan.Spots.Count ? plan.Spots[i] : default;
            if (v.Hint == RunHint.Search && plan.Creel is Fishery gear && gear.Index == i && gear.Pair)
            {
                if (gear.ByPeg(view.Crew[view.Seat].Position)) return "E   Unhook the snare by the water";
                if (gear.Available(run, false)) return "E   Take the snare from the workbench";
            }
            if (plan.Lookout is TimberLookout tower && tower.Index == i)
            {
                if (v.Hint == RunHint.Crowded) return "Someone is on the ladder or in the way";
                if (v.Hint == RunHint.Climb)
                    return tower.Above(view.Crew[view.Seat].Y) ? "E   Climb down the ladder" : "E   Climb to the lookout";
                if (v.Hint == RunHint.Search)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        var lot = spot.Lot(k);
                        if (lot.Empty || run.Has(i, (byte)(1 << k))) continue;
                        if (lot.Ware == Ware.Chart) return "E   Take the survey chart";
                        if (lot.Ware == Ware.Spear) return "E   Take the spear from the rack";
                        return "E   Take " + Many(lot.Ware, lot.Count) + " from the desk";
                    }
                }
            }
            switch (v.Hint)
            {
                case RunHint.Talk: return "E   Talk to " + RunStory.Names[spot.Arg];
                case RunHint.Read: return "E   " + (spot.Kind == SpotKind.Riddle ? PuzzleWords.Slab(spot) : "Read " + Thing(spot.Kind));
                case RunHint.Search: return (run.Has(i, RunState.Opened) ? "E   Take the next thing from " : "E   Search ") +
                    (spot.Kind is SpotKind.Place or SpotKind.Wreck ? plan.Called(i) : Thing(spot.Kind));
                case RunHint.Take: return i < run.Piles.Count ? "E   Pick up " + Many(run.Piles[i].Ware, run.Piles[i].Count) : "";
                case RunHint.Full: return "No room   /   Q sets down the pocket you have selected";
                case RunHint.Turn: return "E   Turn the pillar   /   It shows a " + RunStory.Symbols[run.Dials[spot.Arg]];
                case RunHint.Ring: return "E   Ring this bell";
                case RunHint.Listen: return "E   Wind the chime and listen";
                case RunHint.Warm: return "E   Warm your hands   /   Nothing hunts beside a fire";
                case RunHint.Offer: return "E   Leave 3 coins   /   One more heart for everybody";
                case RunHint.Climb: return spot.Kind == SpotKind.Ladder ? "E   Climb the ladder" : v.Find(Ware.Ladder) >= 0 ? "E   Put up the ladder and climb" :
                    run.Has(i, RunState.Opened) ? "E   Climb the rope" : "E   Hang your rope and climb";
                case RunHint.NeedRope: return "Iron staples in the wall   /   A rope and hook would hold here";
                case RunHint.NeedKey: return "Locked   /   It wants an iron key";
                case RunHint.NeedRunes: return "Sealed   /   Three pillars, and an order";
                case RunHint.NeedBells: return "Sealed   /   The chime knows the order";
                case RunHint.Work: return "E   " + PuzzleWords.Work(plan.Puzzles[spot.Link], run.Puzzles[spot.Link], spot.Arg);
                case RunHint.NeedPuzzle: return PuzzleWords.Sealed(plan.Puzzles[spot.Link]);
                case RunHint.Bars: return PuzzleWords.Bars(plan, i);
                case RunHint.Sealed: return "The coffer will not open while its keeper stands";
                case RunHint.Choose: return v.Page == Talk.None ? "E   Step away" : "E   Say it   /   1 to 4 to choose   /   Walk off to leave";
                case RunHint.Broke: return v.Speaker >= 0 ? "Not enough coins   /   You have " + run.Coins : "The bowl asks for 3 coins";
                case RunHint.Lacking: return "You are not carrying that";
                case RunHint.Empty: return "1 to 4 to choose";
                default: string built = MazeUse(view, spot, i); return built.Length > 0 ? built : UseIsland(view, spot, i);
            }
        }

        // Offers the older rules still make, in the words of a run.
        public static string Offer(PlayOffer offer) => offer.Kind switch
        {
            OfferKind.OpenChest => "E   Open the coffer",
            OfferKind.Lift => "E   Lift the Tideglass   /   The maze will know",
            OfferKind.DropCargo => "Q   Put it down to fight",
            OfferKind.Rescue => "E   Help them up",
            OfferKind.Sleep => "Z   Sleep until dawn   /   The island grows worse",
            OfferKind.Next => "N   Sail on to a new run",
            OfferKind.Retry => "N   Give the others up and start again",
            OfferKind.TakeFruit => "E   Take the apple",
            OfferKind.DropFruit => "Q   Put down the apple",
            OfferKind.Buy or OfferKind.BuySpear or OfferKind.BuyWraps or OfferKind.NeedCredit or OfferKind.Equipped or
                OfferKind.Packed or OfferKind.SoldOut or OfferKind.TooDear or OfferKind.Working or
                OfferKind.Talk or OfferKind.Report => "",
            _ => Prompts.Describe(offer, default)
        };

        // What the selected pocket would do, and how.
        public static string Pocket(PlaySnapshot view, int slot)
        {
            var v = view.Hunt.Crew[view.Seat];
            if ((uint)slot >= RunRules.Pockets || v.Count[slot] == 0) return "Empty pocket";
            var card = Wares.Card(v.Pocket[slot]);
            string how = card.Use switch
            {
                WareUse.None or WareUse.Carry => "", WareUse.Throw => v.Pocket[slot] == Ware.Handbell ? "X   Ring" : "X   Throw",
                WareUse.Oil => "X   Fill the lantern", WareUse.Set => "X   Set down", WareUse.Look => "", WareUse.Mend => "X   Sharpen", _ => "X   Use"
            };
            // The key has already said to throw it.
            string blurb = card.Use == WareUse.Throw ? card.Blurb.Substring(card.Blurb.IndexOf('.') + 2) : card.Blurb;
            return (how.Length > 0 ? how + "   /   " : "") + blurb;
        }

        // What the row of marks under the lantern means.
        public static string Peril(RunState run) =>
            $"Danger {run.Threat} of {RunRules.MostThreat}" + (run.Awake || run.Threat == RunRules.MostThreat ? "" : "   /   Worse each day");

        // Whether using it now would do any good.
        public static bool Wanted(PlaySnapshot view, int slot)
        {
            var v = view.Hunt.Crew[view.Seat];
            if ((uint)slot >= RunRules.Pockets || v.Count[slot] == 0) return false;
            return Wares.Card(v.Pocket[slot]).Use switch
            {
                WareUse.Heal => v.Health < v.Most,
                WareUse.Cure => v.Health < v.Most || v.Fever > 0,
                WareUse.Oil => v.Oil < RunRules.MostOil / 8,
                _ => false
            };
        }

        public static string Slot(PlaySnapshot view, int slot)
        {
            var v = view.Hunt.Crew[view.Seat];
            if (v.Count[slot] == 0) return slot + 1 + "   -";
            string name = Wares.Card(v.Pocket[slot]).Name;
            return slot + 1 + "   " + name + (v.Count[slot] > 1 ? " x" + v.Count[slot] : "");
        }

        public static string Gear(Vital v)
        {
            var card = Wares.Card(v.Weapon);
            string left = Worn(v.WeaponWear, card.Wear);
            string text = Capital(card.Name) + (v.Edge == 1 ? ", sharp" : v.Edge == 2 ? ", balanced" : v.Edge == 3 ? ", silvered" : "") + left;
            if (v.Armour == Ware.None) return text;
            card = Wares.Card(v.Armour);
            return text + "\n" + Capital(card.Name) + Worn(v.ArmourWear, card.Wear);
        }

        static string Worn(int wear, int most)
        {
            if (most == 0) return "";
            float left = 1 - wear / (float)most;
            return left > .85f ? "" : left > .5f ? ", worn" : left > .2f ? ", badly worn" : ", about to break";
        }

        static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);

        public static string Hour(int clock, bool awake)
        {
            if (awake && clock >= Rules.Night) return "Night   /   The gate is open";
            if (awake && clock >= Rules.Dusk) return "Dusk   /   The gate is open";
            if (clock >= Rules.Night) return "Night   /   The maze gate is shut";
            if (clock >= Rules.Dusk) return "Dusk   /   The gate is closing";
            float t = clock / (float)Rules.Dusk;
            return t < .3f ? "Morning" : t < .6f ? "Midday" : t < .85f ? "Afternoon" :
                awake ? "Late afternoon" : "Late afternoon   /   The gate shuts at nightfall";
        }

        public static string Opening(RunPlan plan)
        {
            return Trouble(plan);
        }

        public static string Cause(byte killer)
        {
            if (killer < (byte)FoeKind.Count)
                return (FoeKind)killer switch
                {
                    FoeKind.Briar => "Torn down by a briar", FoeKind.Moth => "Smothered by gloam moths",
                    FoeKind.Rat => "Brought down by cellar rats", FoeKind.Sentinel => "Crushed by a sentinel. You looked away",
                    FoeKind.Acolyte => "Burned by an acolyte's ember", FoeKind.Hound => "Run down by hounds",
                    FoeKind.Rival => "Robbed and beaten by rival hunters", FoeKind.Hunter => "Caught by the Hunter",
                    FoeKind.Warden => "Broken by the Drowned Warden", _ => FoeWords.Cause((FoeKind)killer)
                };
            return (Harm)killer switch
            {
                Harm.Spikes => "Caught by the spikes", Harm.Fever => "Taken by fever",
                Harm.Thirst => "Drunk dry by the Tideglass", Harm.Cold => "Frozen where they stood",
                Harm.Thorns => "Bled out in the brambles", Harm.Greed => "Eaten by the Tideglass, a little at a time", _ => MazeCause(killer)
            };
        }

        public static string Lesson(byte killer) => killer < (byte)FoeKind.Count ? (FoeKind)killer switch
        {
            FoeKind.Warden => "Somebody on the island knows what he cannot bear.",
            FoeKind.Hunter => "It crouches before it leaps. Dodge late.",
            FoeKind.Porter => "", _ => FoeWords.Lesson((FoeKind)killer)
        } : (Harm)killer switch
        {
            Harm.Spikes => "They click before they rise.", Harm.Fever => "A tonic or a warm fire breaks a fever.",
            Harm.Thirst => "Put it down between sips.", Harm.Cold => "Fires, broth and a wool cloak. Running helps. Wading does not.",
            Harm.Thorns => "An axe or a firepot opens brambles for nothing.", Harm.Greed => "Keep something in your pockets for it.", _ => MazeLesson(killer)
        };

        // The first moments of a run. Everything a newcomer has to know.
        public static string Start(PlaySnapshot view) => Start(view.HuntPlan);
        public static string Start(RunPlan plan) => Opening(plan) +
            "\n\nThe Tideglass lies under the horned tower, at the heart of the maze.\nBring it back to this ship. If you die, the run is over.\nThe maze gate shuts at nightfall.";

        public static string Stolen(RunPlan plan)
        {
            var curse = RunStory.Curses[(int)plan.Curse];
            return curse.Name + "\n" + curse.Text + "\n\nThe maze is awake. Get it to the ship.";
        }

        public static string Status(PlaySnapshot view)
        {
            if (view.Won || view.Wipe) return "";
            var p = view.Crew[view.Seat];
            var v = view.Hunt.Crew[view.Seat];
            if (p.Life == Condition.Down) return "Down   /   A crewmate can help you up, if they are quick";
            if (p.Life == Condition.Dead) return "Dead   /   Watching the others";
            if (p.Life == Condition.Asleep) return "Resting   /   Waiting for the crew";
            if (v.Mercy == RunRules.Returning) return "Welcome back   /   Nothing can touch you until you move";
            if (v.Weapon != Ware.Maul)
                for (int i = 0; i < view.Hunt.FoeCount; i++)
                {
                    ref Foe f = ref view.Hunt.Foes[i];
                    if (f.Kind == FoeKind.Sentinel && f.State is FoeState.Chase or FoeState.Windup && f.At.Distance(p.Position) < 4.5f)
                        return "It is stone while you look at it   /   Only a maul breaks stone";
                }
            string maze = MazeStatus(view);
            if (maze.Length > 0) return maze;
            if (view.HuntPlan.Edition > 1 && IslandStatus(view, v) is var island && island.Length > 0) return island;
            string lodging = Prompts.BedStatus(view);
            if (lodging.Length > 0) return lodging;
            if (v.Fever > 0) return "Fever   /   A tonic or a fire will break it";
            if (v.Oil == 0) return "The lantern is dry";
            return v.Oil < 30 * Rules.Hz && v.Lit ? "The lantern is nearly dry" : "";
        }

        // Who is speaking, what they say and what may be answered.
        public static string Speaker(PlaySnapshot view)
        {
            var v = view.Hunt.Crew[view.Seat];
            var spot = view.HuntPlan.Spots[v.Speaker];
            if (spot.Kind == SpotKind.Riddle) return PuzzleWords.Speaker(view.HuntPlan, spot);
            return v.Page != Talk.None ? RunStory.Names[spot.Arg] : spot.Kind == SpotKind.Lore ? Lore.Title(spot.Arg) : RunStory.Stone(spot.Arg).Title;
        }

        public static string Speech(PlaySnapshot view)
        {
            var v = view.Hunt.Crew[view.Seat];
            var spot = view.HuntPlan.Spots[v.Speaker];
            if (spot.Kind == SpotKind.Riddle) return PuzzleWords.Speech(view.HuntPlan, spot);
            if (v.Page == Talk.None && view.HuntPlan.Edition > 1)
            {
                if (spot.Kind == SpotKind.Lore) return Lore.Read(spot.Arg);
                if (spot.Kind == SpotKind.Board) return Board(view.HuntPlan, view.Hunt);
            }
            return RunStory.Fill(v.Page == Talk.None ? RunStory.Stone(spot.Arg).Text : view.HuntPlan.Read(v.Page).Line, view.HuntPlan);
        }

        public static string Answer(PlaySnapshot view, int nth)
        {
            var v = view.Hunt.Crew[view.Seat];
            if (v.Page == Talk.None) return "";
            int i = view.Hunt.Reply(v.Page, nth);
            if (i < 0) return "";
            var c = view.HuntPlan.Read(v.Page).Choices[i];
            string text = nth + 1 + "   " + c.Text;
            int cost = view.Hunt.Price(c);
            if (cost > 0) text += "   /   " + cost + (cost == 1 ? " coin" : " coins");
            if (c.Give != Ware.None && c.Cost > 0) text += "   /   " + Wares.Card(c.Give).Blurb;
            if (c.Take != Ware.None) text += "   /   gives " + Wares.Card(c.Take).Name;
            return text;
        }

        // What the crew has learned on this island, for the page behind F1.
        public static string Notes(PlaySnapshot view)
        {
            var run = view.Hunt;
            var plan = view.HuntPlan;
            var text = new StringBuilder(256);
            void Note(bool known, string line) { if (known) text.Append(text.Length > 0 ? "\n" : "").Append(RunStory.Fill(line, plan)); }
            Note(run.Knows(Mark.Runes) && !run.Knows(Mark.RunesOpen), "The three pillars: {runes}.");
            Note(run.Knows(Mark.Weakness), "{boss-known}");
            Note(run.Knows(Mark.Rumour) && !run.Knows(Mark.Weakness), "Tavern talk about what waits at the heart. {tales}");
            Note(run.Knows(Mark.RedThread), "A red thread at the wrist means they serve the maze.");
            Note(run.Knows(Mark.MoonwortJob) && !run.Knows(Mark.MoonwortDone), "Odile wants moonwort from the shrine in the trees.");
            Note(run.Knows(Mark.MaulJob) && !run.Knows(Mark.MaulReturned), "Marrow's apprentice went to the hollow tree.");
            Note(run.Knows(Mark.TobinJob) && !run.Knows(Mark.TobinFound), "Hesper's brother Tobin is lost in the maze.");
            Note(run.Knows(Mark.TobinFound) && !run.Knows(Mark.TobinDone), "Tobin is alive. Hesper should hear it.");
            for (int i = 0; i < run.Puzzles.Length; i++)
                if (PuzzleWords.Note(plan.Puzzles[i], run.Puzzles[i]) is string told) Note(true, told);
            if (plan.Edition > 1) IslandNotes(run, plan, Note);
            Note(run.Awake, RunStory.Curses[(int)plan.Curse].Text);
            return text.ToString();
        }

        public static string Time(int ticks)
        {
            int minutes = ticks / (60 * Rules.Hz), seconds = ticks / Rules.Hz % 60;
            return minutes + " min " + seconds.ToString("00") + " s";
        }

        public static string Depth(byte ring) => Rings[ring < Rings.Length ? ring : Rings.Length - 1];
        public static string Seed(PlaySnapshot view) => view.Island.Seed.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            (view.Run > 1 ? "   /   visit " + ((view.Run >> 1) + 1) : "");

        public static string Summary(PlaySnapshot view)
        {
            var run = view.Hunt;
            var line = new StringBuilder(256);
            int kills = 0;
            foreach (var v in run.Crew) kills += v.Kills;
            if (view.Won) line.Append(RunStory.Curses[(int)view.HuntPlan.Curse].Name).Append(" is aboard.\n");
            else
            {
                line.Append(Cause(run.Killer)).Append(".\n");
                string lesson = Lesson(run.Killer);
                if (lesson.Length > 0) line.Append(lesson).Append('\n');
            }
            line.Append("\nTime   ").Append(Time(run.Ticks)).Append("     Day ").Append(run.Day)
                .Append("\nDeepest   ").Append(Depth(run.Deepest))
                .Append("\nFound   ").Append(run.Taken).Append(run.Taken == 1 ? " thing" : " things").Append(" and ").Append(run.Coins).Append(" coins in hand")
                .Append("\nBeaten   ").Append(kills)
                .Append("\nIsland   ").Append(Seed(view));
            return line.ToString();
        }
    }
}

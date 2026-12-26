using System;
using System.Text;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // The island's own words: what kind of place it is, what changed in the
    // night, what waiting costs and who has been asked to do what.
    public static partial class HuntWords
    {
        // What is wrong here, said once on arrival and again on the board.
        static string Trouble(RunPlan plan) => plan.Edition < 2
            ? RunStory.Themes[(int)plan.Theme].Name + "\n" + RunStory.Themes[(int)plan.Theme].Text
            : plan.Card.Name + "\n" + plan.Card.Omen + "\n" + plan.Card.Rule + "\n" + plan.Card.Folk;

        static string UseIsland(PlaySnapshot view, in Spot spot, int i)
        {
            var plan = view.HuntPlan;
            var v = view.Hunt.Crew[view.Seat];
            switch (v.Hint)
            {
                case RunHint.Errand: return "E   " + plan.Jobs[spot.Arg].Card.Act;
                case RunHint.NeedThing:
                    return plan.Jobs[spot.Arg].Card.Act + "   /   It wants " + A(plan.Jobs[spot.Arg].Card.Needs);
                case RunHint.Cut: return "E   Cut the brambles away";
                case RunHint.Burn: return "E   Burn the brambles away   /   Uses a firepot";
                case RunHint.Tear: return "E   Tear the brambles apart   /   Costs a heart. An axe or a fire would not";
                case RunHint.Bridge: return "E   Lay planks across   /   They stay";
                case RunHint.NeedPlanks: return "Slow, and loud   /   Planks would bridge it for good";
                case RunHint.Pull: return plan.Edition < 3 ? "E   Pull the blind apart   /   Nobody can wait here then" :
                    "E   Rip out the brush   /   The branches will crack";
                case RunHint.Crowded: return "Two is company   /   Hesper can send somebody home";
                case RunHint.Refused: return "Nothing to do there";
                default: return "";
            }
        }

        static string A(Ware ware)
        {
            string name = Wares.Card(ware).Name;
            return ware is Ware.Bread or Ware.Planks or Ware.Salt or Ware.Rum ? name : ("aeiou".IndexOf(name[0]) >= 0 ? "an " : "a ") + name;
        }

        // The offer to sleep says what it buys.
        public static string Offer(PlaySnapshot view, PlayOffer offer)
        {
            if (offer.Kind != OfferKind.Sleep || view.HuntPlan == null || view.HuntPlan.Edition < 2) return Offer(offer);
            return "Z   Sleep until dawn   /   " + Tomorrow(view.HuntPlan, view.Hunt);
        }

        static string Tomorrow(RunPlan plan, RunState run)
        {
            int next = run.Day - 1;
            if (plan.Edition >= 3)
            {
                if (next < plan.Dawns.Count && plan.Dawns[next] is Dawn.Prices or Dawn.Fog or Dawn.Hounds)
                    return "By then " + Dawns.Card(plan.Dawns[next]).Will + ".";
                foreach (var mate in run.Party)
                    if (mate.Here && run.Wage(mate.Kind) != 0) return "Wages are due in the morning.";
                return run.Day < 6 ? "Supplies cost more in the morning." : "The daylight will be yours.";
            }
            string price = next < plan.Dawns.Count ? "By then " + plan.Overnight(Dawns.Card(plan.Dawns[next]).Will) : "It only gets worse";
            return price + ". The maze will be stronger.";
        }

        // What the night did, for the card at dawn and for the board.
        public static string Overnight(RunPlan plan, RunState run)
        {
            int day = run.Day;
            if (plan.Edition < 2 || day < 2) return "";
            var text = new StringBuilder(256);
            int now = day - 2;
            if (plan.Edition >= 3)
            {
                if (now < plan.Dawns.Count && plan.Dawns[now] is Dawn.Prices or Dawn.Fog or Dawn.Hounds)
                    return Dawns.Card(plan.Dawns[now]).Was;
                return day <= 6 ? "Supplies cost more this morning." : "The day shift has begun.";
            }
            text.Append(now < plan.Dawns.Count ? plan.Overnight(Dawns.Card(plan.Dawns[now]).Was) : "Nothing new came in the night. Nothing old left.");
            int woken = 0;
            foreach (var l in plan.Lairs) if (!l.Woken && l.Threat == day) woken++;
            text.Append("\nIn the maze ").Append(woken == 0 ? "everything" : woken == 1 ? "one more thing is up, and everything" : woken + " more things are up, and everything")
                .Append(" is harder to kill. Prices rise.");
            return text.ToString();
        }

        public static string DawnCard(RunPlan plan, RunState run) => plan.Edition < 2 ? "" : "Day " + run.Day + "\n" + Overnight(plan, run) +
            (run.Awake ? "" : "\n\nWait another day? " + Tomorrow(plan, run));

        public static string Board(RunPlan plan, RunState run)
        {
            string text = (run.Awake ? "THE MAZE GATE STANDS OPEN.\n" :
                "THE MAZE GATE SHUTS AT NIGHTFALL AND OPENS AT DAWN.\n") + plan.Card.Rule;
            if (plan.Card.Masked)
                text += "\nKNOW YOUR TRADERS: Marrow cannot help rhyming. Odile will not look at blood. Pim counts. Hesper has a brother.";
            string night = Overnight(plan, run);
            return night.Length > 0 ? text + "\nLAST NIGHT: " + night : text + "\nWaiting costs. " + Tomorrow(plan, run);
        }

        // Something that is happening to this hunter now.
        static string IslandStatus(PlaySnapshot view, Vital v)
        {
            var plan = view.HuntPlan;
            var run = view.Hunt;
            Point here = view.Crew[view.Seat].Position;
            foreach (var m in run.Party)
                if (m.Kind == plan.FalseMate && m.Mood == Mate.Turning && run.Foes[m.Foe].At.Distance(here) < 20)
                    return Mates.Card(m.Kind).Name + ": Set it down, please. I did say I only wanted to see you get there";
            for (int i = 0; i < plan.Jobs.Count; i++)
            {
                if (run.Clocks[i] <= 0) continue;
                if (plan.Jobs[i].Card.Kind == QuestKind.Race) return "Pim is counting   /   " + Seconds(run.Clocks[i]) + " left";
                if (plan.Jobs[i].Card.Kind == QuestKind.Stand && plan.Spots[plan.Jobs[i].Spots[0]].At.Distance(here) < 14)
                    return "Stand by the fire   /   " + Seconds(run.Clocks[i]) + " more";
            }
            if (plan.Card.Cold)
            {
                if (run.Warmth[view.Seat] == 0) return "Freezing   /   Fire, broth or rum, and soon";
                if (run.Warmth[view.Seat] < IslandRules.MostWarmth / 4) return "You are getting cold   /   Find a fire, or something hot to drink";
            }
            bool corin = run.Beside(MateKind.Corin, here, 12);
            if (corin && plan.FalseMate != MateKind.Corin)
                for (int i = 1; i < run.FoeCount; i++)
                    if (run.Foes[i].Alive && run.Foes[i].Home == -2 && run.Foes[i].State == FoeState.Rest && run.Foes[i].At.Distance(here) < 28)
                        return "Corin: Somebody is waiting " + Toward(view, run.Foes[i].At) + ". Go round, or go in ready";
            if ((corin || v.Count[view.Crew[view.Seat].Selected] > 0 && v.Pocket[view.Crew[view.Seat].Selected] == Ware.Chart) && Lead(view, out string way)) return way;
            if (run.Numb[view.Seat] > 0) return "Rum   /   The next " + (run.Numb[view.Seat] > 1 ? "two blows" : "blow") + " will hurt less";
            return "";
        }

        static string Seconds(int ticks) => (ticks + Rules.Hz - 1) / Rules.Hz + " s";

        static string Toward(PlaySnapshot view, Point to)
        {
            var p = view.Crew[view.Seat];
            Point d = to - p.Position, face = Point.Forward(p.Yaw);
            float ahead = d.Dot(face), side = d.Dot(face.Right);
            string across = side > 0 ? "right" : "left";
            return MathF.Abs(ahead) > 2 * MathF.Abs(side) ? ahead > 0 ? "ahead" : "behind you" :
                MathF.Abs(side) > 2 * MathF.Abs(ahead) ? "on your " + across : (ahead > 0 ? "ahead, to the " : "behind, to the ") + across;
        }

        // A chart knows the walls as they stood. It says which way, never how safe.
        static bool Lead(PlaySnapshot view, out string text)
        {
            var plan = view.HuntPlan;
            text = "";
            int bay = plan.Maze.Find(view.Crew[view.Seat].Position);
            if (bay < 0) return false;
            bool out_ = view.Hunt.Awake;
            int gate = out_ ? plan.Maze.Entry : plan.Maze.Bays[bay].Ring == Ring.Hedge ? plan.Maze.Gate : plan.Maze.Heart;
            var route = plan.Route(bay, gate, fallen: out_);
            if (route.Length < 2) return false;
            int turn = Math.Min(route.Length - 1, 1);
            text = (out_ ? "The way out lies " : plan.Maze.Bays[bay].Ring == Ring.Hedge ? "The next gate lies " : "The heart lies ") +
                Toward(view, plan.Maze.Bays[route[turn]].At) + "   /   " + (route.Length - 1) + (route.Length == 2 ? " court" : " courts");
            return true;
        }

        // The clothes of a companion, and how they are.
        public static string Company(RunState run)
        {
            var text = new StringBuilder(64);
            foreach (var m in run.Party)
            {
                if (!m.Here || m.Kind == MateKind.Friend) continue;
                if (text.Length > 0) text.Append('\n');
                float left = run.Foes[m.Foe].Health / (float)Mates.Card(m.Kind).Health;
                text.Append(Mates.Card(m.Kind).Name).Append(left > .8f ? "" : left > .4f ? ", hurt" : ", barely standing");
            }
            return text.ToString();
        }

        static void IslandNotes(RunState run, RunPlan plan, Action<bool, string> note)
        {
            for (int i = 0; i < plan.Jobs.Count; i++)
            {
                var card = plan.Jobs[i].Card;
                string who = RunStory.Names[(int)card.Giver].Split(',')[0];
                note(run.Knows(Mark.Asked0 + (byte)i) && !run.Knows(Mark.Ready0 + (byte)i), card.Note);
                note(run.Knows(Mark.Ready0 + (byte)i) && !run.Knows(Mark.Paid0 + (byte)i), card.Name + ": done. " + who + " should hear of it.");
            }
            note(run.Knows(Mark.Liar), plan.LiarName + " steals spoons, and swears by it.");
            note(run.Knows(Mark.RedThread) && !run.Knows(Mark.Liar), "No pay, hidden cuffs, a mother's life: one of those is a habit. Two is a red thread.");
            foreach (var m in run.Party)
                if (m.Kind != MateKind.None && m.Kind != MateKind.Friend)
                    note(m.Here, Mates.Card(m.Kind).Name + " " + Lower(Mates.Card(m.Kind).Gift));
            note(run.LegacyAlarm, "The town has shut its doors. People will be waiting along the road.");
        }

        static string Lower(string s) => char.ToLowerInvariant(s[0]) + s.Substring(1);
    }
}

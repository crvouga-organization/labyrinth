using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks.Run
{
    // What the bot knows about the island: who to pay, when to come in from
    // the cold, and how to do somebody a favour. All of it with legal input.
    internal sealed partial class HuntBot
    {
        static Mark Of(Mark first, int i) => first + (byte)i;
        static Talk Of(Talk first, int i) => first + (byte)i;

        string Wild(QuestPlan job)
        {
            string all = "";
            for (int k = 0; k < job.Foes; k++) { var f = Run.Foes[job.FirstFoe + k]; all += $", {f.Kind} {f.State} {f.Health} at {f.At} home {f.Home}"; }
            return all;
        }

        // One errand, from the ship to the thanks.
        internal string Oblige(int i, bool log)
        {
            var job = plan.Jobs[i];
            string end;
            try
            {
                Aground();
                Enter("Errand");
                bool ok = Favour(i);
                end = Run.Knows(Of(Mark.Paid0, i)) ? $"done in {report.Minutes:F1} min, now with {Kit()}" : "STUCK " + (ok ? "unpaid" : "not finished") + $" at {Here}, page {Me.Page}, hint {Me.Hint}{Wild(job)}";
            }
            catch (RunOver e) { end = e.Message; }
            catch (Blocked e) { end = "STUCK " + e.Message; }
            if (log || end.StartsWith("STUCK")) foreach (string line in report.Log) Console.WriteLine("    " + line);
            return end;
        }

        void Aground()
        {
            Enter("Crossing");
            Straight(Harbor.Boat(0) + new Point(-.28f, 1));
            Press(UseAction.Ashore);
            Until(() => game.Phase == Harbor.Journey, 2 * Harbor.Journey, "launch");
            Straight(Harbor.Landing);
            Toll();
        }

        void Toll()
        {
            if (!plan.Tolled || Run.Knows(Mark.TollPaid)) return;
            // The ferry steps are on the town's side of the gate.
            if (Meet(Person.Captain) && Reply(c => c.Set == Mark.TollPaid)) Say("paid the toll");
            Leave();
        }

        static Talk NeedPage(Person who) => who switch
        {
            Person.Smith => Talk.SmithNeed, Person.Healer => Talk.HealerNeed, Person.Builder => Talk.BuilderNeed,
            Person.Keeper => Talk.KeeperNeed, _ => Talk.SedgeNeed
        };

        // Where a thing can be had, nearest first, and who sells it.
        bool Fetch(Ware ware, int count)
        {
            int Have() { int n = 0; for (int k = 0; k < Me.Pocket.Length; k++) if (Me.Pocket[k] == ware) n += Me.Count[k]; return n; }
            foreach (int i in Nearest(s => s.Ring == Ring.None && s.Holds && (s.A.Ware == ware || s.B.Ware == ware || s.C.Ware == ware)))
            {
                if (Have() >= count) return true;
                if (!plan.Shut(i)) Search(i);
            }
            foreach (var (who, page) in new[] { (Person.Builder, Talk.Builder), (Person.Builder, Talk.BuilderShelf), (Person.Healer, Talk.HealerShelf) })
            {
                if (Have() >= count) break;
                if (!plan.Read(page).Choices.Any(c => c.Give == ware) || !Meet(who)) continue;
                if (page != Talk.Builder) Turnto(page);
                while (Have() < count && Buy(ware)) { }
                Leave();
            }
            return Have() >= count;
        }

        bool Favour(int i)
        {
            var job = plan.Jobs[i];
            var card = job.Card;
            if (!Run.Knows(Of(Mark.Asked0, i)))
            {
                bool met = Meet(card.Giver);
                // A pack that lies by the road may be dead before anybody has asked.
                if (met && Run.Knows(Of(Mark.Ready0, i))) { Leave(); return Favour(i); }
                if (!met || !Turnto(NeedPage(card.Giver)) || !Turnto(Of(Talk.Ask0, i))) { Leave(); return false; }
                if (card.Kind == QuestKind.Riddle)
                {
                    bool right = Reply(c => c.Set == Of(Mark.Ready0, i));
                    if (right) Thanks(i);
                    Leave();
                    return right;
                }
                // Everything that can be got ready is got ready before Pim starts counting.
                Reply(c => c.Text == card.Yes);
                Leave();
            }
            if (card.Needs != Ware.None && !Fetch(card.Needs, card.Count)) { Say("cannot find " + card.Needs); return false; }
            switch (card.Kind)
            {
                case QuestKind.Visit:
                    foreach (int spot in job.Spots) Do(spot);
                    break;
                case QuestKind.Clear:
                    for (int k = 0; k < job.Foes; k++)
                        for (int tries = 0; tries < 40 && Run.Foes[job.FirstFoe + k].Alive && !Run.Knows(Of(Mark.Ready0, i)); tries++)
                        {
                            int at = job.FirstFoe + k;
                            Go(Run.Foes[at].At, 1.6f, () => Run.Foes[at].State > FoeState.Prowl || !Run.Foes[at].Alive);
                            for (int t = 0; t < 40 && Run.Foes[at].Alive; t++)
                                if (!Defend())
                                {
                                    Point d = Run.Foes[at].At - Here;
                                    bool near = d.Length < 2.2f && Me.Ready == 0 && Me.Swing == 0;
                                    Tick(d.Length > 1.2f ? d.Unit * .6f : default, d, near ? Verb.Attack : Verb.None);
                                }
                        }
                    break;
                case QuestKind.Stand:
                    for (int tries = 0; tries < 5 && !Run.Knows(Of(Mark.Ready0, i)); tries++)
                    {
                        Do(job.Spots[0]);
                        while (Run.Clocks[i] > 0)
                            if (!Defend()) { Point d = plan.Spots[job.Spots[0]].At - Here; Tick(d.Length > 3 ? d.Unit * .8f : default, d); }
                    }
                    break;
                case QuestKind.Lead:
                    Go(plan.Spots[job.Spots[0]].At + plan.Spots[job.Spots[0]].Facing * 1.4f, .3f);
                    if (Meet(Person.Perrin)) Reply(c => c.Deed == Deed.Enlist);
                    Go(job.Goal, 1.2f);
                    for (int t = 0; t < 150 * Rules.Hz && !Run.Knows(Of(Mark.Ready0, i)); t++)
                    {
                        if (t % 300 == 0)
                            foreach (var m in Run.Party)
                                if (m.Kind == MateKind.Perrin) Say($"Perrin {m.Mood} at {Run.Foes[m.Foe].At}, {Run.Foes[m.Foe].State}, home is {job.Goal}");
                        if (!Defend()) Tick();
                    }
                    break;
                case QuestKind.Race:
                    for (int tries = 0; tries < 4 && !Run.Knows(Of(Mark.Ready0, i)); tries++)
                    {
                        if (Run.Clocks[i] == 0 && Meet(card.Giver) && Turnto(NeedPage(card.Giver)) && Turnto(Of(Talk.Wait0, i))) Reply(c => c.Deed == Deed.Wager);
                        Leave();
                        Do(job.Spots[0]);
                    }
                    break;
            }
            if (!Run.Knows(Of(Mark.Ready0, i))) return false;
            Say($"finished {card.Name}");
            if (!Meet(card.Giver) || !Turnto(NeedPage(card.Giver)) || !Turnto(Of(Talk.Done0, i))) { Leave(); return false; }
            Thanks(i);
            Leave();
            return true;
        }

        void Thanks(int i)
        {
            Wait(8);
            var card = plan.Jobs[i].Card;
            // Something has to be left behind when the pockets are full.
            if (!Me.Fits(card.Give, card.GiveCount) && (card.Or == Ware.None || !Me.Fits(card.Or, card.OrCount)))
            {
                Leave();
                int least = 0;
                for (int k = 1; k < Me.Pocket.Length; k++) if (Wares.Card(Me.Pocket[k]).Price * Me.Count[k] < Wares.Card(Me.Pocket[least]).Price * Me.Count[least]) least = k;
                Tick(verb: Verb.Drop, slot: least);
                Tick();
                if (!Meet(card.Giver) || !Turnto(NeedPage(card.Giver)) || !Turnto(Of(Talk.Done0, i))) return;
            }
            bool first = Me.Fits(card.Give, card.GiveCount) && !(Wares.IsArmour(card.Give) && Me.Armour != Ware.None && card.Or != Ware.None);
            if (!Reply(c => c.Set == Of(Mark.Paid0, i) && c.Give == (first ? card.Give : card.Or))) Reply(c => c.Set == Of(Mark.Paid0, i));
        }

        void Do(int spot)
        {
            for (int tries = 0; tries < 4 && !Run.Has(spot, RunState.Opened); tries++)
            {
                if (!Approach(spot)) continue;
                if (Me.Hint != RunHint.Errand) { Say($"offered {Me.Hint} at {plan.Spots[spot].Kind}"); if (Me.Hint == RunHint.NeedThing) return; continue; }
                Tick(verb: Verb.Use);
                Wait(4);
                if (plan.Jobs[plan.Spots[spot].Arg].Card.Kind == QuestKind.Stand) return;
            }
        }

        // -------------------------------------------------------- keeping warm

        bool warming;
        void Thaw(int least = 80 * Rules.Hz)
        {
            if (warming || !plan.Card.Cold || Loaded || Run.Warmth[seat] > least || plan.Edition < 2) return;
            warming = true;
            try
            {
                foreach (int i in Nearest(s => s.Kind == SpotKind.Hearth || s.Kind == SpotKind.Person && s.Arg == (byte)Person.Smith).Where(i => plan.Spots[i].Kind == SpotKind.Person || Run.Burning(i)).Take(2).ToList())
                {
                    Spot s = plan.Spots[i];
                    bool forge = s.Kind == SpotKind.Person;
                    try { Go(s.At + (Here - s.At).Unit * (s.Solid + (forge ? 1.6f : 2)), forge ? 1 : 2.4f, () => Run.Warmth[seat] > IslandRules.MostWarmth - 300); }
                    catch (Blocked) { continue; }
                    for (int t = 0; t < 40 * Rules.Hz && Run.Warmth[seat] < IslandRules.MostWarmth - 300; t++) if (!Defend()) Tick();
                    Say("warmed through");
                    break;
                }
            }
            finally { warming = false; }
        }

        // ----------------------------------------------------- before the maze

        // Bring somebody. The careful one looks at their hands first.
        void Company()
        {
            MateKind pick = MateKind.None;
            int least = habit.Nerve > .9f ? 2 : 9;
            for (var who = MateKind.Issa; who <= MateKind.Wren; who++)
            {
                int spot = Find(SpotKind.Person, (int)Person.Issa + (int)who - (int)MateKind.Issa);
                if (spot < 0 || !Run.Present(spot)) continue;
                int signs = System.Numerics.BitOperations.PopCount((uint)plan.Signs(who));
                var card = Mates.Card(who);
                int cost = (plan.Signs(who) & Sign.Free) != 0 ? 0 : card.Fee;
                if (cost > Run.Coins - 2) continue;
                // Whoever does not look takes whoever is cheapest.
                int merit = habit.Nerve > .9f ? signs : cost;
                if (merit < least) { least = merit; pick = who; }
            }
            if (pick == MateKind.None) return;
            var person = (Person)((int)Person.Issa + (int)pick - (int)MateKind.Issa);
            if (Meet(person) && Reply(c => c.Deed == Deed.Enlist)) Say($"hired {pick}, {(pick == plan.FalseMate ? "who is false" : "who is honest")}");
            Leave();
        }

        void Favours()
        {
            Enter("Errands");
            var order = Enumerable.Range(0, plan.Jobs.Count).OrderBy(i => plan.Jobs[i].Spots.Count == 0 ? 0 : plan.Spots[plan.Jobs[i].Spots[0]].At.Distance(Here)).ToList();
            foreach (int i in order)
            {
                var job = plan.Jobs[i];
                if (game.Clock > Rules.Dusk - 240 * Rules.Hz || Me.Health < 6) break;
                if (job.Card.Kind == QuestKind.Clear && Me.Weapon == Ware.Knife || job.Card.Only >= 0 && job.Card.Count > 2) continue;
                try { Say(Favour(i) ? $"did {job.Quest}" : $"gave up on {job.Quest}"); }
                catch (Blocked e) { Say("gave up: " + e.Message); }
            }
        }
    }
}

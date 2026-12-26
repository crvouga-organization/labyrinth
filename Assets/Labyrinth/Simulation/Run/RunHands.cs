using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        static int Code(RunHint hint, int arg) => (int)hint | (arg + 1) << 8;

        // The one thing the use key would do. The same query answers the
        // prompt and admits the command.
        RunHint HuntOffer(int seat, out int arg)
        {
            arg = -1;
            Sailor p = crew[seat];
            Vital v = Of(seat);
            if (!p.Active || v.Climb > 0 || Holder == seat) return RunHint.None;
            if (v.Speaker >= 0)
            {
                arg = v.Speaker;
                if (v.Page == Talk.None) return RunHint.Choose;
                int reply = run.Reply(v.Page, p.Selected);
                if (reply < 0) return RunHint.Empty;
                var c = plan.Read(v.Page).Choices[reply];
                if (run.Price(c) > run.Coins) return RunHint.Broke;
                if (c.Take != Ware.None && v.Find(c.Take) < 0) return RunHint.Lacking;
                return c.Give != Ware.None && !v.Fits(c.Give, c.Count) ? RunHint.Full : plan.Edition < 2 ? RunHint.Choose : Refusal(v, c);
            }
            Point face = Point.Forward(p.Yaw);
            float best = float.MaxValue;
            RunHint offer = RunHint.None;
            bool loaded = HeldBy(seat);
            var fishing = plan.Creel;
            if (!loaded && fishing != null && fishing.Available(run, true) && fishing.ByPeg(p.Position))
            {
                Point line = fishing.Loop - p.Position;
                if (MathF.Abs(p.Y - fishing.Hook) < 1.65f && (line.Squared < .16f || line.Dot(face) >= .45f * line.Length) &&
                    contacts.Clear(p.Position, p.Y + 1.56f, fishing.Loop, fishing.Hook, .03f))
                {
                    arg = fishing.Index;
                    best = line.Squared;
                    offer = v.Fits(Ware.Snare) ? RunHint.Search : RunHint.Full;
                }
            }
            for (int i = 0; i < plan.Spots.Count; i++)
            {
                Spot s = plan.Spots[i];
                if (plan.Lookout is TimberLookout tower && tower.Index == i)
                {
                    if (loaded || (p.Position - tower.Center).Squared > 9) continue;
                    var use = AtLookout(tower, seat, face, out float distance);
                    if (use != RunHint.None && distance < best) { best = distance; offer = use; arg = i; }
                    continue;
                }
                if (s.Kind == SpotKind.Hut && !loaded && AtHandbell(p, face, out float bell) && bell < best)
                {
                    best = bell; offer = RunHint.Ring; arg = i;
                    continue;
                }
                if (s.Kind == SpotKind.Person && s.Arg == (byte)Person.Sedge && run.Host.Rest > 0) continue;
                Point at = run.Address(s, out float y);
                bool bench = fishing?.Index == i && fishing.Available(run, false) &&
                    (!plan.Shut(i) || run.Has(i, RunState.Cut));
                if (bench) at = Fishery.AtBenchHook(s);
                Point d = at - p.Position;
                float reach = Reach(s);
                float range = d.Squared;
                if (range > reach * reach || range >= best || MathF.Abs(y - p.Y) > 1.8f ||
                    range > .25f && d.Dot(face) < .45f * d.Length) continue;
                if (bench && !contacts.Clear(p.Position, p.Y + 1.56f, at, y + Fishery.BenchHook, .03f)) continue;
                if (!AcrossCounter(p, s, at, y)) continue;
                if (s.Kind == SpotKind.Hearth && s.Ring != Ring.None && plan.Edition >= 3 &&
                    (!run.Burning(i) || !plan.ByHearth(s, p.Position, p.Y, run))) continue;
                var hint = At(s, i, v, loaded);
                if (hint == RunHint.None) continue;
                best = range; offer = hint; arg = i;
            }
            if (loaded) return offer;
            for (int i = 0; i < run.Piles.Count; i++)
            {
                var pile = run.Piles[i];
                Point d = pile.At - p.Position;
                if (d.Squared > 1.9f * 1.9f || d.Squared >= best || MathF.Abs(pile.Y - p.Y) > 1.5f ||
                    d.Squared > .3f && d.Dot(face) < .3f * d.Length) continue;
                bool onWatch = plan.Lookout is TimberLookout deck && deck.Over(pile.At) && MathF.Abs(pile.Y - deck.Deck) < .1f;
                if (onWatch && (!this[(BodyId)seat].On(Support.Other) || !plan.Lookout.Over(p.Position) ||
                    MathF.Abs(p.Y - plan.Lookout.Deck) > .1f)) continue;
                // A bundle at the helm must leave room to cast off.
                // Look down to gather it, or out over the bow to sail.
                if (p.Pitch > -.52f && this[(BodyId)seat].On(Support.Boat) &&
                    pile.OnLaunch(Harbor, Harbor.Passage(Phase)) && crew.CanCastOff(seat)) continue;
                if (!GearReach(p, pile.At, pile.Y)) continue;
                best = d.Squared; arg = i;
                offer = v.Fits(pile.Ware, pile.Count) ? RunHint.Take : RunHint.Full;
            }
            return offer;
        }

        void Answer(in Spot s)
        {
            if (s.Kind != SpotKind.Person) return;
            var cart = plan.Keeper(s);
            Point at = run.Address(s, out float y);
            if (cart == null && s.Arg != (byte)Person.Sedge) at = s.PersonAt;
            float mouth = cart == null ? 1.5f : Peddler.Eye(run.Spots[cart.Index]) - .06f;
            Tell(VoyageEventKind.Voice, at, y + mouth, target: RunStory.VoiceSource((Person)s.Arg), value: 45);
        }

        // A short distance across the counter can also be a short
        // distance through the wall behind it. Talk across clear air.
        bool AcrossCounter(in Sailor p, in Spot s, Point at, float y)
        {
            var cart = plan.Keeper(s);
            if (cart == null && !s.AtCounter) return true;
            float eye = cart == null ? 1.56f : Peddler.Eye(run.Spots[cart.Index]);
            return contacts.Clear(p.Position, p.Y + 1.56f, at, y + eye, .03f);
        }

        // Next thing left inside, or 3 for the coins, or -1 when empty.
        int Left(in Spot s, int i)
        {
            if (s.Coins > 0 && !run.Has(i, RunState.CoinsTaken)) return 3;
            var fishing = plan.Creel;
            int first = fishing?.Index == i && fishing.Pair && !fishing.Available(run, false) ? 1 : 0;
            for (int k = first; k < 3; k++)
                if (!s.Lot(k).Empty && !run.Has(i, (byte)(1 << k))) return k;
            return -1;
        }

        RunHint At(in Spot s, int i, Vital v, bool loaded)
        {
            if (s.Kind is SpotKind.Ladder or SpotKind.Swing or SpotKind.TurnCoffer or SpotKind.Grave && MazeHint(s, i, loaded, out var maze)) return maze;
            if (loaded) return s.Kind != SpotKind.Hold ? RunHint.None :
                run.Has(i, RunState.Opened) || v.Find(Ware.Rope) >= 0 || v.Find(Ware.Ladder) >= 0 ? RunHint.Climb : RunHint.None;
            if (!run.Present(i)) return RunHint.None;
            if (plan.Edition > 1)
            {
                var hint = IslandOffer(s, i, v);
                if (hint != RunHint.None) return hint;
            }
            if (s.Holds)
            {
                int left = Left(s, i);
                if (left < 0) return RunHint.None;
                if (s.Kind == SpotKind.KeyCoffer && !run.Has(i, RunState.Opened) && v.Find(Ware.Key) < 0 && v.Find(Ware.Picks) < 0) return RunHint.NeedKey;
                if (s.Kind == SpotKind.RuneCoffer && !run.Knows(Mark.RunesOpen)) return RunHint.NeedRunes;
                if (s.Kind == SpotKind.BellCoffer && !run.Knows(Mark.BellsOpen)) return RunHint.NeedBells;
                if (s.Kind == SpotKind.Prize && !run.Puzzles[s.Link].Solved) return RunHint.NeedPuzzle;
                return left < 3 && !v.Fits(s.Lot(left).Ware) ? RunHint.Full : RunHint.Search;
            }
            switch (s.Kind)
            {
                case SpotKind.Person:
                    return RunHint.Talk;
                case SpotKind.Board: case SpotKind.Tablet: case SpotKind.Mural: case SpotKind.Riddle: return RunHint.Read;
                case SpotKind.Rune: return run.Knows(Mark.RunesOpen) ? RunHint.None : RunHint.Turn;
                case SpotKind.Bell: return run.Knows(Mark.BellsOpen) || run.ChimePlay > 0 ? RunHint.None : RunHint.Ring;
                case SpotKind.Chime: return run.Knows(Mark.BellsOpen) || run.ChimePlay > 0 ? RunHint.None : RunHint.Listen;
                case SpotKind.Hearth: return run.Has(i, RunState.Warmed) || plan.Edition >= 3 && !run.Burning(i) ? RunHint.None : RunHint.Warm;
                case SpotKind.Brazier: return run.Has(i, RunState.Warmed) || !Burning(i) ? RunHint.None : RunHint.Warm;
                case SpotKind.Part: return Contracts.Puzzles.Usable(plan.Puzzles[s.Link], run.Puzzles[s.Link], s.Arg) ? RunHint.Work : RunHint.None;
                case SpotKind.Shrine: return run.Knows(Mark.Blessed) ? RunHint.None : run.Coins < 3 ? RunHint.Broke : RunHint.Offer;
                case SpotKind.Hold: return run.Has(i, RunState.Opened) || v.Find(Ware.Rope) >= 0 || v.Find(Ware.Ladder) >= 0 ? RunHint.Climb : RunHint.NeedRope;
                default: return RunHint.None;
            }
        }

        static bool Acts(RunHint hint) => hint is RunHint.Talk or RunHint.Read or RunHint.Search or RunHint.Take or
            RunHint.LetDown or RunHint.SwingOver or RunHint.Turn or RunHint.Ring or RunHint.Listen or RunHint.Warm or RunHint.Offer or RunHint.Climb or RunHint.Choose or RunHint.Work or RunHint.Pry || Handled(hint);

        void PublishHints()
        {
            for (int seat = 0; seat < Rules.Crew; seat++)
            {
                Vital v = Of(seat);
                int arg = -1;
                v.Hint = crew[seat].Active && !Won && !Wipe ? HuntOffer(seat, out arg) : RunHint.None;
                v.HintArg = (short)arg;
                // The coffer looks locked, and says why, while its keeper stands.
                if (v.Hint == RunHint.None && Lid == 0 && !run.Knows(Mark.WardenDown) && crew[seat].Active &&
                    crew[seat].Position.Distance(Island.Works.Chest) < 2.4f) v.Hint = RunHint.Sealed;
                int bar = v.Hint == RunHint.None && crew[seat].Active ? AtBars(crew[seat]) : -1;
                if (bar >= 0) { v.Hint = RunHint.Bars; v.HintArg = (short)bar; }
            }
        }

        void UseRun(int seat, int code)
        {
            var hint = (RunHint)(code & 255);
            int i = (code >> 8) - 1;
            ref Sailor p = ref crew.Mutable(seat);
            Vital v = Of(seat);
            if (hint == RunHint.Choose) { Choose(seat, v); return; }
            if (hint == RunHint.Take)
            {
                var pile = run.Piles[i];
                run.Piles.RemoveAt(i);
                Receive(seat, pile.Ware, pile.Count);
                Tell(VoyageEventKind.Gained, pile.At, pile.Y, seat, (int)pile.Ware);
                return;
            }
            if (Handled(hint)) { UseIsland(seat, hint, i); return; }
            Spot s = plan.Spots[i];
            switch (hint)
            {
                case RunHint.Talk:
                    v.Speaker = (short)i;
                    v.Page = (Person)s.Arg switch
                    {
                        Person.Smith => Talk.Smith, Person.Healer => Talk.Healer, Person.Builder => Talk.Builder,
                        Person.Keeper => Talk.Keeper, Person.Sedge => Talk.Sedge, Person.Peddler => Talk.Peddler,
                        Person.Tobin => Talk.Tobin, Person.Quint => Talk.Quint, _ => Talk.Ansel
                    };
                    if (plan.Edition > 1 && Opening(i) is var opening && opening != Talk.None) v.Page = opening;
                    if (v.Page == Talk.Sedge) run.Learn(Mark.SedgeMet);
                    if (plan.Edition >= 3) Answer(s);
                    else Tell(VoyageEventKind.Voice, s.At, s.Y + 1.5f, value: 45);
                    break;
                case RunHint.Read:
                    v.Speaker = (short)i;
                    v.Page = Talk.None;
                    if (s.Kind == SpotKind.Riddle)
                    {
                        var puzzle = plan.Puzzles[s.Link];
                        var live = run.Puzzles[s.Link];
                        live.Read |= s.Arg == 1 || !RunPlan.Remote(puzzle.Kind);
                        if (puzzle.Kind == PuzzleKind.Heads && s.Arg >= 2)
                        {
                            int head = s.Arg - 2;
                            var (turn, rise) = Puzzles.HeadPose(puzzle, live, head);
                            Point lip = s.At + Point.Forward(puzzle.Ahead.Yaw + turn) * Puzzles.Lip(head);
                            Tell(VoyageEventKind.Chimed, lip, s.Y + rise + Puzzles.Mouth, seat, Puzzles.HeadVoice(head), 45);
                        }
                    }
                    else if (s.Kind == SpotKind.Lore) run.Lore |= 1u << s.Arg;
                    else run.Learn(RunStory.Stone(s.Arg).Set);
                    break;
                case RunHint.Search:
                    bool high = plan.Lookout?.Index == i;
                    var fishing = plan.Creel;
                    bool split = fishing?.Index == i && fishing.Pair;
                    bool peg = split && fishing.ByPeg(p.Position);
                    int left = peg ? 0 : Left(s, i);
                    bool single = split && left == 0;
                    if (left < 0 || single && !fishing.Take(run, peg)) break;
                    Point storage = high ? plan.Lookout.Desk : s.At;
                    float top = high ? plan.Lookout.Deck + TimberLookout.Work : s.Y + .5f;
                    float raised = top + .1f;
                    if (single)
                    {
                        storage = peg ? fishing.Loop : Fishery.AtBenchHook(s);
                        raised = top = peg ? fishing.Hook : s.Y + Fishery.BenchHook;
                    }
                    if (s.Kind == SpotKind.KeyCoffer && !run.Has(i, RunState.Opened)) v.Spend(v.Find(v.Find(Ware.Key) >= 0 ? Ware.Key : Ware.Picks));
                    if (!run.Has(i, RunState.Opened))
                    {
                        run.Spots[i] |= RunState.Opened;
                        Tell(VoyageEventKind.Opened, storage, top, seat);
                    }
                    if (left == 3)
                    {
                        run.Spots[i] |= RunState.CoinsTaken;
                        Earn(s.Coins);
                        Tell(VoyageEventKind.Gained, storage, raised, seat, 0);
                        break;
                    }
                    if (!single) run.Spots[i] |= (byte)(1 << left);
                    run.Taken++;
                    Receive(seat, s.Lot(left).Ware, single ? (byte)1 : s.Lot(left).Count);
                    Tell(VoyageEventKind.Gained, storage, raised, seat, (int)s.Lot(left).Ware);
                    break;
                case RunHint.Turn:
                    run.Dials[s.Arg] = (byte)((run.Dials[s.Arg] + 1) % 4);
                    Tell(VoyageEventKind.Moving, s.At, s.Y + .8f, seat);
                    if (run.Dials[0] == plan.Rune(0) && run.Dials[1] == plan.Rune(1) && run.Dials[2] == plan.Rune(2))
                    {
                        run.Learn(Mark.RunesOpen);
                        Tell(VoyageEventKind.Unsealed, s.At, s.Y + 1, seat);
                    }
                    break;
                case RunHint.Listen:
                    run.ChimePlay = 4 * ChimeBeat + 12;
                    run.ChimeStep = 0;
                    break;
                case RunHint.Ring:
                    if (s.Kind == SpotKind.Hut) RingForService(seat);
                    else RingBell(s, seat);
                    break;
                case RunHint.Work: WorkPuzzle(i, seat); break;
                case RunHint.LetDown: LetDown(s, i, seat); break;
                case RunHint.Pry: Pry(seat, i); break;
                case RunHint.SwingOver: Mount(seat, s.Link); break;
                case RunHint.Warm:
                    run.Spots[i] |= RunState.Warmed;
                    Mend(seat, s.Ring == Ring.Heart ? RunRules.Embers : 2);
                    v.Fever = 0;
                    break;
                case RunHint.Offer:
                    run.Coins -= 3;
                    run.Learn(Mark.Blessed);
                    for (int k = 0; k < Rules.Crew; k++)
                    {
                        if (!crew[k].Occupied) continue;
                        run.Crew[k].Most = (byte)Math.Min(RunRules.MostHealth, run.Crew[k].Most + 2);
                        Mend(k, 2);
                    }
                    Tell(VoyageEventKind.Chimed, s.At, s.Y + 1, seat, 2);
                    break;
                case RunHint.Climb:
                    if (plan.Lookout?.Index == i) { Mount(seat, i); break; }
                    bool ladder = v.Find(Ware.Ladder) >= 0;
                    if (!run.Has(i, RunState.Opened) && !ladder)
                    {
                        v.Spend(v.Find(Ware.Rope));
                        run.Spots[i] |= RunState.Opened;
                        run.Spots[s.Link] |= RunState.Opened;
                    }
                    if (plan.Edition > 1) { Mount(seat, s.Link, ladder); break; }
                    v.Climb = (byte)(HeldBy(seat) ? 2 * RunRules.ClimbTicks : RunRules.ClimbTicks);
                    v.ClimbTo = s.Link;
                    break;
            }
        }

        void Earn(int coins) => run.Coins = (ushort)Math.Min(RunRules.MostCoins, run.Coins + coins);

        // A new weapon or coat goes on at once. The old one stays on the ground.
        void Receive(int seat, Ware ware, int count)
        {
            Vital v = Of(seat);
            Sailor p = crew[seat];
            if (Wares.IsWeapon(ware))
            {
                if (v.Weapon != Ware.Knife) Lay(v.Weapon, 1, p);
                v.Weapon = ware; v.WeaponWear = v.Edge = 0;
            }
            else if (Wares.IsArmour(ware))
            {
                if (v.Armour != Ware.None) Lay(v.Armour, 1, p);
                v.Armour = ware; v.ArmourWear = 0;
            }
            else v.Stow(ware, count);
        }

        void Lay(Ware ware, int count, in Sailor p)
        {
            if (run.Piles.Count == RunState.MostPiles) run.Piles.RemoveAt(0);
            Point at;
            float y;
            if (plan.Lookout is TimberLookout watch && watch.Over(p.Position) && MathF.Abs(p.Y - watch.Deck) < .1f)
            {
                // When swapping a weapon or emptying a pocket, set the
                // old thing on the boards inside the rail, clear of the desk.
                const float edge = TimberLookout.Rail - .34f;
                Point local = watch.Local(p.Position + Point.Forward(p.Yaw) * .8f);
                at = watch.At(Rules.Clamp(local.X, -edge, edge), Rules.Clamp(local.Z, TimberLookout.TableLip + .22f, edge));
                y = watch.Deck;
            }
            else SetDown(p, out at, out y);
            run.Piles.Add(new Pile { Ware = ware, Count = (byte)count, At = at, Y = y });
        }

        public bool CanLay(int seat) => run != null && crew[seat].Active && Of(seat).Count[crew[seat].Selected] > 0 &&
            Of(seat).Speaker < 0 && plan.Lookout?.OccupiedBy(Of(seat)) != true;

        void LayPocket(int seat)
        {
            Vital v = Of(seat);
            Sailor p = crew[seat];
            Lay(v.Pocket[p.Selected], v.Count[p.Selected], p);
            v.Spend(p.Selected, v.Count[p.Selected]);
            Tell(VoyageEventKind.Dropped, p.Position, p.Y, seat);
        }

        void Choose(int seat, Vital v)
        {
            if (v.Page == Talk.None) { v.Speaker = -1; return; }
            Sailor p = crew[seat];
            int reply = run.Reply(v.Page, p.Selected);
            if (reply < 0) return;
            var c = plan.Read(v.Page).Choices[reply];
            if (c.Deed == Deed.Repair && c.Cost > 0 && v.WeaponWear == 0 && v.ArmourWear == 0 ||
                c.Deed == Deed.Heal && v.Health == v.Most && v.Fever == 0 ||
                c.Deed == Deed.Meal && v.Health == v.Most ||
                c.Deed == Deed.Sharpen && c.Cost > 0 && v.Edge > 0) return;
            if (c.Take != Ware.None) v.Spend(v.Find(c.Take));
            int cost = run.Price(c);
            if (cost > run.Coins) return;
            run.Coins -= (ushort)cost;
            if (cost > 0) Tell(VoyageEventKind.Bought, p.Position, p.Y + 1, seat, 0, cost);
            if (c.Give != Ware.None) Receive(seat, plan.Edition < 2 ? c.Give : Goods(v, c), Math.Max((int)c.Count, 1));
            if (plan.Edition > 1) Agree(seat, v, c);
            run.Learn(c.Set);
            switch (c.Deed)
            {
                case Deed.Heal: v.Health = v.Most; v.Fever = 0; break;
                case Deed.Meal: Mend(seat, 4); run.Learn(Mark.Fed); break;
                case Deed.Repair: v.WeaponWear = v.ArmourWear = 0; break;
                case Deed.Sharpen: v.Edge = 1; break;
                case Deed.Hire: HirePorter(plan.Spots[v.Speaker], seat); break;
                case Deed.Ambush:
                    if (plan.Edition >= 3) Challenge(v.Speaker, seat, FoeKind.Acolyte);
                    else Betray(plan.Spots[v.Speaker]);
                    break;
                default: MazeDeed(c.Deed, seat, v.Speaker); break;
            }
            if (plan.Edition >= 3 && v.Speaker >= 0 && c.Next != Talk.None && c.Next != v.Page)
                Answer(plan.Spots[v.Speaker]);
            v.Page = c.Next;
            if (c.Next == Talk.None) v.Speaker = -1;
        }

        void Climbed(int seat)
        {
            Vital v = Of(seat);
            Spot to = plan.Spots[v.ClimbTo];
            ref Sailor p = ref crew.Mutable(seat);
            Point from = p.Position;
            Body b = this[(BodyId)seat];
            bool onDeck = false;
            if (plan.Lookout is TimberLookout tower && tower.Index == v.ClimbTo)
            {
                onDeck = tower.Above(b.Y);
                p.Position = onDeck ? tower.Head : tower.Toe;
                p.Y = onDeck ? tower.Deck : tower.Floor + .02f;
            }
            else { p.Position = to.At; p.Y = to.Y + .02f; }
            bodies[seat] = new Body(p.Position, p.Y, b.Yaw, support: onDeck ? Support.Other : Support.Ground);
            if (HeldBy(seat) && plan.Lookout?.Index != v.ClimbTo)
            {
                Body item = this[BodyId.Tideglass];
                // Away from the stone, whichever way they look. The hands bring it round.
                Point hand = to.At + (to.At - plan.Spots[to.Link].At).Unit * .55f;
                bodies[(int)BodyId.Tideglass] = new Body(hand, p.Y + Harbor.GripHeight, item.Yaw);
            }
            Point planted = plan.Lookout?.Index == v.ClimbTo ? p.Position : from;
            v.ClimbTo = -1;
            Tell(VoyageEventKind.Foot, planted, p.Y, seat, value: 3);
        }

        const int ChimeBeat = 24;

        void PlayChime()
        {
            if (run.ChimePlay <= 0) return;
            run.ChimePlay--;
            int at = 4 * ChimeBeat - run.ChimePlay;
            if (at < 0 || at % ChimeBeat != 0 || at / ChimeBeat >= 4) return;
            GlowBell(plan.Chime(at / ChimeBeat), 16);
        }

        void GlowBell(int bell, byte ticks)
        {
            run.BellLit = (byte)bell;
            run.BellGlow = ticks;
            for (int i = 0; i < plan.Spots.Count; i++)
                if (plan.Spots[i].Kind == SpotKind.Bell && plan.Spots[i].Arg == bell)
                    Tell(VoyageEventKind.Chimed, plan.Spots[i].At, plan.Spots[i].Y + 1.4f, target: bell);
        }

        void RingBell(in Spot s, int seat)
        {
            GlowBell(s.Arg, 14);
            if (plan.Chime(run.ChimeStep) == s.Arg)
            {
                if (++run.ChimeStep < 4) return;
                run.ChimeStep = 0;
                run.Learn(Mark.BellsOpen);
                Tell(VoyageEventKind.Unsealed, s.At, s.Y + 1, seat);
                return;
            }
            // A wrong bell costs a visitor, never the puzzle.
            run.ChimeStep = 0;
            Draw(s.At, 34, seat);
        }
    }
}

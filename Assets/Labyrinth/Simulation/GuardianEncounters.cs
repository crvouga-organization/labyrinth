using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        IReadOnlyList<GuardianHome> guardians;

        Interaction GuardianOffer(in Sailor p)
        {
            if (p.StrikeTicks > 0) return default;
            for (int i = 0; i < guardians.Count; i++)
            {
                var home = guardians[i];
                Point d = home.At - p.Position;
                float reach = 1.1f + home.Radius;
                if (d.Squared > reach * reach || d.Dot(Point.Forward(p.Yaw)) <= .5f * d.Length ||
                    !Near(p, home.At, home.Y) ||
                    !contacts.Clear(p.Position, p.Y + 1.6f, home.At, home.Mouth)) continue;
                return new Interaction(UseAction.Guardian, i);
            }
            return default;
        }

        // A single command cannot turn, select Trade and pay. The same
        // speaker must already have been offering these terms last tick.
        int GuardianQuotes(ReadOnlySpan<Command> inputs)
        {
            int quotes = 0;
            if (guardians.Count == 0 || inputs.Length > Rules.Crew) return 0;
            for (int i = 0; i < inputs.Length; i++)
            {
                if (inputs[i].Action != Verb.Use || inputs[i].Slot != Outfitter.TalkSlot ||
                    crew[i].Selected != Outfitter.TalkSlot || inputs[i].Sequence <= crew[i].Ack) continue;
                var offer = Hint(i);
                if (offer.Action == UseAction.Guardian && guardians[offer.Target].CanTrade(crew[i]))
                    quotes |= 1 << i;
            }
            return quotes;
        }

        bool Replied(int source)
        {
            for (int i = 0; i < eventCount; i++)
                if (events[i].Kind == VoyageEventKind.Voice && events[i].Target == source) return true;
            return false;
        }

        void AnswerGuardian(int seat, int index)
        {
            var home = guardians[index];
            if (Replied(home.Source)) return;
            ref Sailor p = ref crew.Mutable(seat);
            bool trade = home.CanTrade(p);
            if (trade && home.Kind == GuardianKind.Vey)
            {
                p.Gear &= ~Gear.Spear;
                p.Provisions = home.RationSeconds;
            }
            else if (trade)
            {
                p.Provisions -= home.RationSeconds;
                p.Gear |= Gear.Wraps;
            }
            Notify(VoyageEventKind.Voice, home.At, seat, home.Source, trade ? 94 : 72, home.Mouth);
        }

        void ListenAtRefuges()
        {
            for (int i = 0; i < guardians.Count; i++)
            {
                var home = guardians[i];
                bool gallery = home.Kind == GuardianKind.Vey;
                // Vey listens into a sheltered passage. Wind and rain
                // shorten the distance Orro can pick a call out of the reeds.
                float range = gallery ? 9 : 13 - 4 * Weather.Wind - 3 * Weather.Rain;
                int caller = -1;
                for (int j = 0; j < Rules.Crew; j++)
                {
                    if (crew.Intent(j).Action != Verb.Call || !crew[j].Active) continue;
                    var p = crew[j];
                    float dy = p.Y + 1.5f - home.Mouth;
                    float d = (home.At - p.Position).Squared + dy * dy;
                    if (d >= range * range || !contacts.Clear(p.Position, p.Y + 1.5f, home.At, home.Mouth)) continue;
                    caller = j;
                    range = MathF.Sqrt(d);
                }
                // Damp galleries resonate after dusk. Orro works in
                // daylight, resting more often in rain. Crest of the breath
                // determines the opening even when no one is listening.
                bool active = gallery ? Clock >= Rules.Dusk : Clock < Rules.Dusk && Weather.Rain < .6f;
                int cycle = home.BreathTicks * (active ? 3 : 7);
                if (caller < 0 && eventTick % (ulong)cycle != (ulong)(home.BreathTicks / 2)) continue;
                if (!Replied(home.Source))
                    Notify(VoyageEventKind.Voice, home.At, caller, home.Source,
                        caller >= 0 ? 68 : active ? 38 : 24, home.Mouth);
            }
        }
    }
}

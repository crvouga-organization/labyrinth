using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // What a tomb shows to whoever stops to look at it before lifting the lid.
    public enum GraveSign : byte { Sealed, Flowers, Name, Flies, Draught, Scratches, Count }

    // A tomb of the Crypt with something in it. Spot is where it is opened,
    // Box the tomb itself. Restless, its owner is not finished with it.
    public readonly struct Grave
    {
        public readonly short Spot, Box, Bay;
        public readonly GraveSign Sign;
        public readonly bool Restless;
        public readonly FoeKind Owner;
        public Grave(int spot, int box, int bay, GraveSign sign, bool restless, FoeKind owner)
        {
            Spot = (short)spot; Box = (short)box; Bay = (short)bay; Sign = sign; Restless = restless; Owner = owner;
        }

        // How often the owner gets up, in a hundred. The signs never lie about
        // the odds, so whoever learns to read them once can always read them.
        public static int Odds(GraveSign sign) => sign switch
        {
            GraveSign.Name => 25, GraveSign.Flies => 50, GraveSign.Draught => 80, GraveSign.Scratches => 100, _ => 0
        };
    }

    public sealed partial class RunPlan
    {
        readonly List<Grave> graves = new List<Grave>();
        public IReadOnlyList<Grave> Graves => graves;

        // One tomb in every court of the Crypt that has nothing else to do in
        // it, and in some of the others.
        void LayGraves(Pitches land, Dice dice)
        {
            foreach (var area in areas)
            {
                if (area.Kind != AreaKind.Crypt) continue;
                var idle = new List<int>();
                var busy = new List<int>();
                Idle(area, dice, idle, busy);
                int most = Math.Min(RunRules.Graves, idle.Count + busy.Count / 2);
                idle.AddRange(busy);
                foreach (int bay in idle)
                {
                    if (graves.Count >= most) return;
                    LayGrave(land, bay, dice);
                }
            }
        }

        void LayGrave(Pitches land, int bay, Dice dice)
        {
            var place = Maze.Bays[bay];
            var court = new Pitches.Court(land, place.At);
            var tombs = new List<int>();
            for (int i = 0; i < Built.All.Count; i++) if (Built.All[i].Bay == bay && Built.All[i].Kind == BuiltKind.Tomb) tombs.Add(i);
            dice.Shuffle(tombs);
            foreach (int box in tombs)
            {
                var b = Built.All[box];
                // From one of its long sides, whichever has room to stand.
                bool longX = b.Half.X > b.Half.Z;
                Point face = longX ? new Point(0, MathF.Sign(place.At.Z - b.At.Z)) : new Point(MathF.Sign(place.At.X - b.At.X), 0);
                if (face.Squared < .5f) continue;
                Point stand = b.At + face * (MathF.Min(b.Half.X, b.Half.Z) + .7f);
                if (court.Taken(stand, .5f) || MathF.Abs(island.Sample(stand).Y - (b.Top - .86f)) > .7f) continue;
                bool crowded = false;
                foreach (var s in spots) crowded |= s.At.Distance(stand) < s.Solid + (s.Kind == SpotKind.Person ? 3 : s.Kind == SpotKind.Hearth ? 5 : 2.2f);
                foreach (var h in hazards) crowded |= h.At.Distance(stand) < h.Reach + 1;
                foreach (var s in spikes) crowded |= s.At.Distance(stand) < 2.4f;
                for (int i = 0; i < Built.All.Count; i++) crowded |= i != box && Built.All[i].Bay == bay && Built.All[i].Gap(stand) < .42f;
                if (crowded) continue;
                int roll = dice.Below(100);
                var sign = roll < 20 ? GraveSign.Sealed : roll < 33 ? GraveSign.Flowers : roll < 53 ? GraveSign.Name : roll < 70 ? GraveSign.Flies : roll < 86 ? GraveSign.Draught : GraveSign.Scratches;
                bool restless = dice.Below(100) < Grave.Odds(sign);
                var owner = dice.Below(100) < 45 ? FoeKind.Sentinel : FoeKind.Acolyte;
                Buried(sign, dice, out Lot a, out Lot c);
                int spot = PutAt(SpotKind.Grave, place.Ring, b.At, island.Sample(stand).Y, face, MathF.Min(b.Half.X, b.Half.Z) + .1f, graves.Count, -1, 0, a, c);
                graves.Add(new Grave(spot, box, bay, sign, restless, owner));
                return;
            }
        }

        // Nothing in here is worth money. What the uneasy ones were given
        // helps to get out again, or is a weight to carry.
        static void Buried(GraveSign sign, Dice dice, out Lot a, out Lot b)
        {
            int roll = dice.Below(3);
            b = default;
            switch (sign)
            {
                case GraveSign.Sealed: a = roll == 0 ? new Lot(Ware.Rope) : new Lot(Ware.Salt, 2); break;
                case GraveSign.Flowers: a = roll == 0 ? new Lot(Ware.Bread, 2) : new Lot(Ware.Honey); break;
                case GraveSign.Name: a = roll == 0 ? new Lot(Ware.Tonic) : roll == 1 ? new Lot(Ware.Bandage) : new Lot(Ware.Flask); break;
                case GraveSign.Flies: a = roll == 0 ? new Lot(Ware.Mail) : new Lot(Ware.Smokepot); break;
                case GraveSign.Draught: a = roll == 0 ? new Lot(Ware.Ladder) : roll == 1 ? new Lot(Ware.Songbird) : new Lot(Ware.Snare, 2); break;
                default: a = roll == 0 ? new Lot(Ware.Charm) : new Lot(Ware.Smokepot, 2); b = roll == 0 ? default : new Lot(Ware.Snare); break;
            }
        }
    }
}

using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // What grows between the surveyed walls. The walls never move: each court
    // keeps a lane to walk down the middle, and its corners and blind sides
    // are lots that its area builds on in its own way.
    public sealed partial class RunPlan
    {
        const float Inner = 5.42f; // from the middle of a court to just inside its walls
        // Trap boards, in the order the state keeps them.
        public int Boards { get; private set; }
        public int Turning { get; private set; } = -1;   // the coffer in the court that turns
        public int Laps { get; private set; }            // times round, and the sign is the way
        public Point TurningAt { get; private set; }

        // One court being built on.
        sealed class Nook
        {
            internal readonly int Bay;
            internal readonly MazeBay Place;
            internal readonly AreaKind Area;
            internal readonly Pitches.Court Court;
            internal readonly float Lane;
            internal readonly float[] Out = new float[4];  // how far a lot may run each way
            internal readonly List<Built> Pending = new List<Built>();
            readonly List<(Point At, float Radius)> foes = new List<(Point, float)>();
            internal Point At => Place.At;
            internal bool Open(int d) => (Place.Links & 1 << (d & 3)) != 0;
            // The way in from outside is no link between two courts.
            readonly int door = -1;
            internal bool Through(int d) => Open(d) || d == door;

            internal Nook(RunPlan plan, Pitches land, int bay)
            {
                Bay = bay; Place = plan.Maze.Bays[bay]; Area = plan.AreaOf(bay);
                Court = new Pitches.Court(land, Place.At);
                Lane = MazeAreas.Card(Area).Lane;
                for (int d = 0; d < 4; d++)
                {
                    Out[d] = Open(d) ? Maze.Pitch * .5f : Inner;
                    Point edge = Place.At + Maze.Ways[d] * (Maze.Pitch * .5f);
                    if (plan.island.Works.Entrance.Center.Distance(edge) < 1) door = d;
                    foreach (var s in plan.spikes) if (s.At.Distance(edge) < 5) Out[d] = 4.7f;
                    foreach (var f in plan.falls) if (f.At.Distance(edge) < 1) Out[d] = 5.2f;
                    foreach (var r in plan.risers) if (r.At.Distance(edge) < 1) Out[d] = 5.2f;
                    // Room to walk past while they are shut. What stands
                    // close to them makes a corner nobody gets out of.
                    foreach (var b in plan.bars) if (b.Wall.At.Distance(edge) < 1) Out[d] = 4.3f;
                }
                foreach (var den in plan.lairs) if (den.At.Distance(Place.At) < 7) foes.Add((den.At, .85f));
            }

            internal bool Try(in Built b, float pad = .3f)
            {
                foreach (var (at, r) in foes) if (b.Gap(at) < r) return false;
                // Whoever climbs it wants to stand up there.
                float head = b.Kind is BuiltKind.Stairs or BuiltKind.Deck or BuiltKind.Plinth or BuiltKind.Trap ? 1.85f : 0;
                return Court.Room(b.At, b.Half, pad, b.Top + b.Rise.Length + head);
            }
        }

        readonly struct Plot
        {
            internal readonly Point At, Half;
            internal readonly int Front;    // the way it looks out, 0 to 3
            internal readonly bool Corner, Blind;
            internal Plot(Point at, Point half, int front, bool corner, bool blind) { At = at; Half = half; Front = front; Corner = corner; Blind = blind; }
        }

        // The blind sides, then the four corners.
        static List<Plot> Plots(Nook n)
        {
            var plots = new List<Plot>();
            float lane = n.Lane;
            for (int d = 0; d < 4; d++)
            {
                if (n.Open(d)) continue;
                Point way = Maze.Ways[d], side = new Point(MathF.Abs(way.Z), MathF.Abs(way.X));
                float deep = (n.Out[d] - lane) * .5f;
                plots.Add(new Plot(n.At + way * (lane + deep), new Point(MathF.Abs(way.X), MathF.Abs(way.Z)) * deep + side * lane, (d + 2) & 3, false, false));
            }
            for (int d = 0; d < 4; d++)
            {
                int e = (d + 1) & 3;
                Point a = Maze.Ways[d], b = Maze.Ways[e];
                float x = (n.Out[d] - lane) * .5f, z = (n.Out[e] - lane) * .5f;
                Point half = new Point(MathF.Abs(a.X) * x + MathF.Abs(b.X) * z, MathF.Abs(a.Z) * x + MathF.Abs(b.Z) * z);
                int front = n.Open(d) ? (e + 2) & 3 : (d + 2) & 3;
                plots.Add(new Plot(n.At + a * (lane + x) + b * (lane + z), half, front, true, !n.Open(d) && !n.Open(e)));
            }
            return plots;
        }

        IEnumerable<object> FillCourts(Pitches land, Dice dice)
        {
            var bays = Maze.Bays;
            for (int i = 0; i < bays.Count; i++)
            {
                if (i != 0 && i % 8 == 0) yield return null;
                var kind = AreaOf(i);
                if (kind == AreaKind.None || kind == AreaKind.Heart || lofty.Contains(i) || dials.Contains(i) || Puzzling(i)) continue;
                var n = new Nook(this, land, i);
                beside.Clear();
                foreach (var s in spots) if (s.At.Distance(n.At) < 8) beside.Add(s);
                // Where the survey left masonry in front of something, leave
                // the ways round it alone.
                foreach (var s in beside)
                {
                    Point to = n.At - s.At;
                    for (float t = .3f; t < MathF.Min(to.Length, 3.6f); t += .3f)
                        if (n.Court.Taken(s.At + to.Unit * t, .5f)) { land.Keep(s.At + to.Unit * t, 2.6f); n.Court.Keep(s.At, 2.6f); break; }
                }
                if (beside.Count > 0) n = new Nook(this, land, i);
                bool half = storeyed.TryGetValue(i, out int back);
                foreach (var plot in Plots(n)) if (!half || (plot.At - n.At).Dot(Maze.Ways[back]) < 2) Furnish(n, plot, dice);
                Commit(n);
                if (kind == AreaKind.Crypt) Entomb(n, dice);
            }
            LayHazards(land, dice);
            LayGraves(land, dice);
        }

        // A box standing on whatever ground lies under it.
        bool Stand(Nook n, BuiltKind kind, Point at, Point half, float height, int face = 0, float pad = .3f)
        {
            if (half.X < .1f || half.Z < .1f) return false;
            n.Court.Ground(at, half, out float low, out float high);
            float top = MathF.Min(high + height, n.Court.Ceiling);
            // A pillar bears any roof. A wall ends under it. A giant does not fit.
            if (kind == BuiltKind.Statue ? top < high + height : top < high + 1.2f && top < high + height) return false;
            var b = new Built(kind, n.Area, n.Bay, at, half, low - .4f, top, face);
            if (!n.Try(b, pad)) return false;
            n.Pending.Add(b);
            return true;
        }

        // Half extents given across the front and away from it.
        static Point Turned(int front, float across, float deep) => (front & 1) == 0 ? new Point(deep, across) : new Point(across, deep);
        static float Across(in Plot p) => (p.Front & 1) == 0 ? p.Half.Z : p.Half.X;
        static float Deep(in Plot p) => (p.Front & 1) == 0 ? p.Half.X : p.Half.Z;

        void Furnish(Nook n, in Plot p, Dice dice)
        {
            Point front = Maze.Ways[p.Front], side = front.Right;
            float across = Across(p), deep = Deep(p);
            int roll = dice.Below(100), look = dice.Below(4);
            float vary = dice.Below(100) / 100f;
            switch (n.Area)
            {
                case AreaKind.Hedges:
                    // Clipped yew, grown out of true. Now and then a gap where somebody hid.
                    if (roll < 84) Stand(n, BuiltKind.Hedge, p.At, p.Half, 2.1f + vary * 1.5f, look);
                    else if (roll < 92) Stand(n, BuiltKind.Statue, p.At - front * (deep * .3f), new Point(.55f, .55f), 2.1f, look);
                    break;
                case AreaKind.Garden:
                    if (roll < 46)
                    {
                        float inset = .25f + vary * .3f;
                        Stand(n, BuiltKind.Bed, p.At, p.Half - new Point(inset, inset), .62f, look);
                    }
                    else if (roll < 64) Stand(n, BuiltKind.Hedge, p.At - front * (deep * .35f), Turned(p.Front, across, deep * .62f), 1.35f + vary * .5f, look);
                    else if (roll < 76) Stand(n, BuiltKind.Basin, p.At, new Point(1.05f, 1.05f), .68f, look);
                    else if (roll < 90) Stand(n, BuiltKind.Statue, p.At, new Point(.5f, .5f), 2.3f, look);
                    break;
                case AreaKind.Ruins:
                {
                    // A front with a doorway in it, or most of one, and a party
                    // wall. What was behind them is open to the sky.
                    const float thick = .2f;
                    float door = .75f, wing = (across - door) * .5f;
                    float high = 1.1f + vary * 2.3f;
                    Point line = p.At + front * (deep - thick);
                    if (wing > .3f)
                    {
                        if (roll < 88) Stand(n, BuiltKind.Ruin, line + side * (door + wing), Turned(p.Front, wing, thick), high, look);
                        if (roll > 14) Stand(n, BuiltKind.Ruin, line - side * (door + wing), Turned(p.Front, wing, thick), 3.6f - high * .6f, (look + 1) & 3);
                    }
                    if (roll % 3 != 0) Stand(n, BuiltKind.Ruin, p.At + side * (across - thick) - front * thick, Turned(p.Front, thick, deep - thick), 1.6f + vary * 1.6f, (look + 2) & 3);
                    if (roll % 4 == 1) Stand(n, BuiltKind.Crate, p.At - front * (deep * .4f) - side * (across * .3f), new Point(.6f, .5f), .8f, look);
                    break;
                }
                case AreaKind.Alleys:
                {
                    // Housefronts, no two of them quite in line.
                    float back = dice.Below(100) / 100f * .4f, height = 3.5f + vary * 2.6f;
                    Stand(n, BuiltKind.House, p.At - front * (back * .5f), Turned(p.Front, across, deep - back * .5f), height, look);
                    break;
                }
                case AreaKind.Halls:
                    if (p.Corner)
                    {
                        // Columns along the lane and an aisle behind them.
                        Point toward = new Point(MathF.Sign(n.At.X - p.At.X), MathF.Sign(n.At.Z - p.At.Z));
                        Point inner = p.At + new Point(toward.X * (p.Half.X - .55f), toward.Z * (p.Half.Z - .55f));
                        Stand(n, BuiltKind.Column, inner, new Point(.55f, .55f), 7.4f, look);
                        if (roll < 40) Stand(n, BuiltKind.Statue, p.At - new Point(toward.X * .6f, toward.Z * .6f), new Point(.6f, .6f), 3.1f, look);
                        else if (roll < 60) Stand(n, BuiltKind.Ruin, p.At - new Point(toward.X * .5f, toward.Z * .5f), new Point(.8f, .7f), .9f, look);
                    }
                    else if (roll < 45) Stand(n, BuiltKind.Statue, p.At - front * (deep * .35f), new Point(.95f, .95f), 4.2f, look);
                    else if (roll < 80)
                    {
                        // The column is 1.10 m across. Leave that much
                        // aisle at either end for someone coming round it.
                        float span = Edition >= 3 ? across - 1.10f : across * .85f;
                        Stand(n, BuiltKind.Plinth, p.At - front * (deep * .55f), Turned(p.Front, span, deep * .35f), .62f, look);
                    }
                    break;
                case AreaKind.Flood:
                    Bank(n, p, look, roll < 80);
                    break;
                case AreaKind.Library:
                    if (p.Blind) { Stand(n, BuiltKind.Shelf, p.At, p.Half, 3.4f, look); break; }
                    if (roll < 82)
                    {
                        // Stacks end on, with room to squeeze between them.
                        Stand(n, BuiltKind.Shelf, p.At - side * (across - .32f), Turned(p.Front, .3f, deep), 2.7f + vary * .9f, look);
                        Stand(n, BuiltKind.Shelf, p.At - front * (deep - .26f) + side * .32f, Turned(p.Front, across - .32f, .26f), 3.5f + vary * .6f, look);
                        if (roll < 30) Stand(n, BuiltKind.Shelf, p.At + side * (across - .32f), Turned(p.Front, .3f, deep), 2.7f + vary * .9f, look);
                        else if (roll < 48) Stand(n, BuiltKind.Table, p.At + side * (across * .35f) + front * (deep * .1f), Turned(p.Front, .55f, .8f), .8f, look);
                    }
                    else Stand(n, BuiltKind.Table, p.At, Turned(p.Front, MathF.Min(1.3f, across * .7f), .55f), .8f, look);
                    break;
                case AreaKind.Crypt:
                    if (p.Blind) { Stand(n, BuiltKind.House, p.At, p.Half, 3.1f, look); break; }
                    if (roll < 26) Stand(n, BuiltKind.House, p.At, p.Half, 2.9f + vary, look);
                    else
                    {
                        Stand(n, BuiltKind.Tomb, p.At + front * (deep - .75f), Turned(p.Front, 1.15f, .55f), .86f, look);
                        if (deep > 1.4f) Stand(n, BuiltKind.Tomb, p.At - front * (deep - .75f), Turned(p.Front, 1.15f, .55f), .86f, (look + 1) & 3);
                    }
                    break;
                case AreaKind.Clock:
                    if (roll < 58) Stand(n, BuiltKind.Engine, p.At, p.Half - new Point(.2f, .2f), 1.7f + vary * 2.4f, look);
                    else if (roll < 86)
                    {
                        Stand(n, BuiltKind.Column, p.At + front * (deep - .5f), new Point(.45f, .45f), 5.2f + vary * 2, look);
                        Stand(n, BuiltKind.Engine, p.At - front * (deep * .5f), Turned(p.Front, across * .8f, deep * .45f), 1.2f + vary, look);
                    }
                    break;
            }
        }

        // No court of the Crypt goes without a tomb if there is room for one.
        void Entomb(Nook n, Dice dice)
        {
            foreach (var b in n.Pending) if (b.Kind == BuiltKind.Tomb) return;
            int look = dice.Below(4), first = n.Pending.Count;
            foreach (var p in Plots(n))
            {
                // Bars and falling walls want the ground before them clear.
                bool clear = true;
                for (int d = 0; d < 4; d++) clear &= !n.Open(d) || n.Out[d] >= 5.4f || (p.At - n.At).Dot(Maze.Ways[d]) < 1;
                if (!clear) continue;
                Point front = Maze.Ways[p.Front], half = Turned(p.Front, 1.15f, .55f);
                foreach (float far in new[] { 1, 0, -1 })
                {
                    Point at = p.At + front * (far * MathF.Max(0, Deep(p) - .75f));
                    bool room = true;
                    // Against something, or with room to walk between.
                    for (int i = 0; i < first; i++)
                    {
                        Point d = n.Pending[i].At - at, sum = n.Pending[i].Half + half;
                        float x = MathF.Abs(d.X) - sum.X, z = MathF.Abs(d.Z) - sum.Z;
                        room &= MathF.Max(x, z) > .95f;
                    }
                    if (!room || !Stand(n, BuiltKind.Tomb, at, half, .86f, look, .15f)) continue;
                    if (!Blocks(n, true, out _)) { Built.Add(n.Pending[first]); return; }
                    n.Pending.RemoveAt(first);
                }
            }
        }

        // A step to stand on, and the stair up its side.
        void Bank(Nook n, in Plot p, int look, bool stairs)
        {
            Point front = Maze.Ways[p.Front], side = front.Right;
            // Always at the end towards the lane. At the other one the old
            // wall's corner reaches in, and leaves less than a body's width
            // between itself and the bank.
            if ((n.At - p.At).Dot(side) > .5f) side = side * -1;
            float across = Across(p), deep = Deep(p);
            n.Court.Ground(p.At, p.Half, out float low, out float high);
            float top = high + RunRules.BankHeight;
            const float tread = .62f;
            if (!stairs || p.Blind || across < 1.5f)
            {
                Stand(n, BuiltKind.Plinth, p.At, p.Half, .9f, look);
                return;
            }
            // The stair runs in from the lane along one end of the bank.
            Point at = p.At - side * (across - tread), half = Turned(p.Front, tread, deep);
            Point lip = at + front * deep;
            n.Court.Ground(lip, Turned(p.Front, tread, .1f), out _, out float foot);
            float head = top - .06f, rise = (head - foot - .1f) * .5f;
            if (rise * 2 > 2.4f) { Stand(n, BuiltKind.Plinth, p.At, p.Half, .9f, look); return; }
            var ramp = new Built(BuiltKind.Stairs, n.Area, n.Bay, at, half, low - .4f, head - rise, look, front * -rise);
            var bank = new Built(BuiltKind.Plinth, n.Area, n.Bay, p.At + side * tread, Turned(p.Front, across - tread, deep), low - .4f, top, look);
            if (!n.Try(ramp) || !n.Try(bank)) return;
            n.Pending.Add(bank);
            n.Pending.Add(ramp);
        }

        // Keep what leaves the court as easy to cross as the survey left it.
        void Commit(Nook n)
        {
            for (int tries = 0; n.Pending.Count > 0 && Blocks(n, tries == 0, out Point where); tries++)
            {
                int worst = 0;
                for (int i = 1; i < n.Pending.Count; i++) if (n.Pending[i].Gap(where) < n.Pending[worst].Gap(where)) worst = i;
                // A stair without its bank is no use to anybody.
                var gone = n.Pending[worst];
                n.Pending.RemoveAt(worst);
                if (gone.Kind == BuiltKind.Plinth || gone.Kind == BuiltKind.Stairs)
                    n.Pending.RemoveAll(b => b.Kind != gone.Kind && b.Kind is BuiltKind.Plinth or BuiltKind.Stairs && b.Gap(gone.At) < MathF.Max(gone.Half.X, gone.Half.Z) + .3f);
            }
            foreach (var b in n.Pending) Built.Add(b);
        }

        internal const int Cells = 31;
        readonly bool[] wide = new bool[Cells * Cells], slim = new bool[Cells * Cells], shut = new bool[Cells * Cells], reach = new bool[Cells * Cells],
            wideBefore = new bool[Cells * Cells], slimBefore = new bool[Cells * Cells];
        readonly float[] level = new float[Cells * Cells];
        readonly int[] line = new int[Cells * Cells];

        // Whether anything that could be reached no longer can, on the way
        // through with the treasure or up to a spot with empty hands.
        bool Blocks(Nook n, bool fresh, out Point where)
        {
            where = default;
            const float step = Maze.Pitch / (Cells - 1);
            Point corner = n.At - new Point(6, 6);
            // The apron can reach the sill around one shoulder of a steep
            // bank. A clear centreline alone does not leave it walkable.
            bool apron = Edition >= 3 && n.Place.Gates != 0;
            Point Cell(int i) => corner + new Point(i % Cells, i / Cells) * step;
            for (int pass = 0; pass < 2; pass++)
            {
                float pad = pass == 0 ? .98f : .78f;
                bool[] stone = pass == 0 ? wide : slim, before = pass == 0 ? wideBefore : slimBefore;
                if (fresh)
                {
                    if (pass == 0) Array.Fill(level, float.NaN);
                    for (int i = 0; i < stone.Length; i++)
                    {
                        // The narrower traveller also fits anywhere the
                        // wider one could stand on this same survey.
                        if (pass == 1 && !wide[i]) { stone[i] = false; continue; }
                        Point p = Cell(i), d = p - n.At;
                        // The surveyed walls along the blind sides.
                        float edge = 5.35f - pad;
                        bool solid = MathF.Abs(d.X) > edge
                            ? MathF.Abs(d.Z) > edge || !n.Through(d.X > 0 ? 0 : 2)
                            : MathF.Abs(d.Z) > edge && !n.Through(d.Z > 0 ? 1 : 3);
                        for (int k = 0; k < beside.Count && !solid; k++) solid = beside[k].Solid > 0 && beside[k].At.Distance(p) < beside[k].Solid + pad;
                        // Reuse the ground read for depth when testing
                        // the heights of the furnishings and gate apron.
                        stone[i] = solid || n.Court.Taken(p, pad, out level[i]);
                    }
                    Spread(stone, before);
                }
                Array.Copy(stone, shut, stone.Length);
                foreach (var b in n.Pending)
                {
                    int x0 = Math.Max(0, (int)((b.At.X - b.Half.X - pad - corner.X) / step)), x1 = Math.Min(Cells - 1, (int)((b.At.X + b.Half.X + pad - corner.X) / step) + 1);
                    int z0 = Math.Max(0, (int)((b.At.Z - b.Half.Z - pad - corner.Z) / step)), z1 = Math.Min(Cells - 1, (int)((b.At.Z + b.Half.Z + pad - corner.Z) / step) + 1);
                    for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int i = z * Cells + x;
                        if (shut[i]) continue;
                        Point p = Cell(i);
                        if (b.Gap(p) >= pad) continue;
                        if (float.IsNaN(level[i])) level[i] = island.Sample(p).Y;
                        shut[i] = b.Bottom < level[i] + 1.75f && b.TopAt(p - b.At) > level[i] + Buildings.Step;
                    }
                }
                Spread(shut, reach);
                // Where the survey left no room for the treasure, there is still
                // somebody with empty hands to let through.
                for (int d = 0; d < 4; d++)
                {
                    if (!n.Through(d)) continue;
                    Point edge = n.At + Maze.Ways[d] * 6;
                    int i = Nearest(edge);
                    if (before[i] && !reach[i]) { where = edge; return true; }
                }
                if (pass == 0) continue;
                foreach (var s in beside)
                {
                    bool was = false, still = false;
                    // Something the survey left may stand right in front of
                    // it. Then the ground around both has to stay open.
                    for (int wider = 0; wider < 2 && !was; wider++)
                    for (int i = 0; i < stone.Length; i++)
                    {
                        if (!before[i] || Cell(i).Distance(s.At) > (wider == 0 ? s.Solid + 1.2f : 2.4f) || wider == 0 && (Cell(i) - s.At).Dot(Front(s)) < -.1f) continue;
                        was = true;
                        if (reach[i]) { still = true; break; }
                    }
                    if (was && !still) { where = s.At; return true; }
                }
                // Nor half of the floor. In some courts an old wall stands in
                // the middle, and lots at both of its ends would close it off.
                int lost = 0;
                for (int i = 0; i < stone.Length; i++)
                {
                    if (!before[i] || shut[i] || reach[i]) continue;
                    Point d = Cell(i) - n.At;
                    if (MathF.Abs(d.X) > n.Lane || MathF.Abs(d.Z) > n.Lane || ++lost < 4) continue;
                    where = Cell(i);
                    return true;
                }
            }
            return false;

            Point Front(in Spot s) => s.Kind is SpotKind.Hold or SpotKind.Ladder ? s.Facing * -1f : s.Facing;
            int Nearest(Point p)
            {
                Point d = (p - corner) * (1 / step);
                return (int)MathF.Round(d.Z) * Cells + (int)MathF.Round(d.X);
            }
            void Spread(bool[] walls, bool[] seen)
            {
                Array.Clear(seen, 0, seen.Length);
                // A clear centre wins immediately. Otherwise keep the
                // original row order for cells at equal distances.
                int start = Cells * Cells / 2;
                if (walls[start] || !Cell(start).Equals(n.At))
                {
                    start = -1;
                    float best = float.MaxValue;
                    for (int i = 0; i < walls.Length; i++)
                    {
                        if (walls[i]) continue;
                        float gap = Cell(i).Distance(n.At);
                        if (gap < best) { best = gap; start = i; }
                    }
                    if (start < 0) return;
                }
                if (!apron) { SpreadRows(walls, seen, start, line); return; }
                int tail = 1;
                line[0] = start; seen[start] = true;
                for (int head = 0; head < tail; head++)
                {
                    int i = line[head], x = i % Cells, z = i / Cells;
                    if (x > 0) Step(i, i - 1);
                    if (x < Cells - 1) Step(i, i + 1);
                    if (z > 0) Step(i, i - Cells);
                    if (z < Cells - 1) Step(i, i + Cells);
                }
                void Step(int from, int i)
                {
                    if (walls[i] || seen[i]) return;
                    if (float.IsNaN(level[from])) level[from] = island.Sample(Cell(from)).Y;
                    if (float.IsNaN(level[i])) level[i] = island.Sample(Cell(i)).Y;
                    if (MathF.Abs(level[from] - level[i]) > step * Maze.LaneGrade) return;
                    seen[i] = true;
                    line[tail++] = i;
                }
            }
        }

        // Away from the sloping gates, a whole open run across a row
        // connects at once. Queue its first cell and try the rows to
        // either side. Each run enters the queue at most once.
        internal static void SpreadRows(bool[] walls, bool[] seen, int start, int[] line)
        {
            int tail = 0;
            Add(start);
            for (int head = 0; head < tail; head++)
            {
                int i = line[head], end = i - i % Cells + Cells;
                for (; i < end && !walls[i]; i++)
                {
                    if (i >= Cells && !walls[i - Cells] && !seen[i - Cells]) Add(i - Cells);
                    if (i + Cells < walls.Length && !walls[i + Cells] && !seen[i + Cells]) Add(i + Cells);
                }
            }

            void Add(int i)
            {
                int row = i - i % Cells, first = i;
                while (first > row && !walls[first - 1]) first--;
                while (i + 1 < row + Cells && !walls[i + 1]) i++;
                Array.Fill(seen, true, first, i - first + 1);
                line[tail++] = first;
            }
        }

        readonly List<Spot> beside = new List<Spot>();   // of the court being built on
    }
}

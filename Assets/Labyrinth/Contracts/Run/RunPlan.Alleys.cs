using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public enum AlleyUse : byte { Broken, Windlass, Shelter, Loom, Stores, Winder, Cloth }

    // Air between the jambs is shared by sight, missiles, and the sky.
    // The sill below remains part of the rear wall.
    public sealed class GalleryLight
    {
        public readonly Built Left, Right, Header;
        public readonly float X, Width;
        public readonly Point View;
        public readonly float Height;

        internal GalleryLight(AlleyHouse h, float x, float width, float sill, float top, Point view, float height)
        {
            X = x; Width = width; View = view; Height = height;
            const float back = AlleyHouse.Back;
            float z = h.Depth - back / 2, half = (h.Width - width) / 2;
            Header = h.Box(0, z, h.Width, back, top, h.Rear.Top);
            Left = h.Box((x + half) * .5f - h.Width * .5f, z, half + x, back, sill, top);
            Right = h.Box((x - half) * .5f + h.Width * .5f, z, half - x, back, sill, top);
        }
    }

    // One former dwelling in the Empty Houses. Its X runs along the
    // mouth, Z in from the lane. The footprints are in metres and levels
    // above the sea. All the supports below are real solids in Buildings.
    public sealed class AlleyHouse
    {
        public const float Post = .18f, Back = .20f, Flight = 1.30f, Landing = 1.25f;
        public readonly Built Lot;
        public readonly int Front;
        public readonly float Width, Depth, Floor, High;
        public readonly int Hand;
        public AlleyUse Use { get; internal set; }
        public AlleyUse Neighbour { get; internal set; }
        public GalleryLight Light { get; internal set; }
        public Built Rear { get; internal set; }
        public Built Left { get; internal set; }
        public Built Right { get; internal set; }
        public int Window { get; internal set; } = -1;
        public Built Lintel { get; internal set; }
        public Built Rack { get; internal set; }
        public Built King { get; internal set; }
        public Built Cheek { get; internal set; }
        public float Damp { get; internal set; }
        public bool Gable => King.Kind == BuiltKind.Frame;
        public int Spans => (int)MathF.Ceiling(Width / .7f);
        public bool OpenRoof => Use == AlleyUse.Windlass;
        public Built Table { get; internal set; }
        public Built Cover { get; internal set; }
        public Built Stair { get; internal set; }
        public Built Gallery { get; internal set; }
        public Built Rail { get; internal set; }
        public Point Out => Maze.Ways[Front];
        public Point Along => Out.Right;
        public Point At(float x, float z) => Lot.At + Along * x + Out * (Depth * .5f - z);
        public bool Upstairs => Gallery.Kind == BuiltKind.Deck;
        public float DoorX => Upstairs ? -Hand * .57f : 0;
        public float StairX => Hand * ((Width - Flight) * .5f - Post);
        public Point Door => At(DoorX, 0);
        public Point Approach => At(DoorX, -1);
        public Point Interior => At(DoorX, Depth - 1.48f);
        public Point Foot => At(StairX, -.72f);
        public Point Head => At(StairX, Depth - Back - Landing * .5f);
        public Point Balcony => At(-StairX, Depth - Back - Landing * .5f);

        internal AlleyHouse(in Built lot, int front, int hand, float floor, float high)
        {
            Lot = lot; Front = front; Hand = hand; Floor = floor; High = high;
            Width = MathF.Abs(lot.Half.Dot(Along)) * 2;
            Depth = MathF.Abs(lot.Half.Dot(Out)) * 2;
        }

        internal Built Box(float x, float z, float width, float depth, float bottom, float top, BuiltKind kind = BuiltKind.Frame, Point rise = default)
        {
            Point half = (Front & 1) == 0 ? new Point(depth, width) * .5f : new Point(width, depth) * .5f;
            return new Built(kind, Lot.Area, Lot.Bay, At(x, z), half, bottom, top, Front, rise);
        }
    }

    public sealed partial class RunPlan
    {
        readonly List<AlleyHouse> alleys = new List<AlleyHouse>();
        public IReadOnlyList<AlleyHouse> Alleys => alleys;

        // The loaded lanes, traps, secret doors, dens, people and puzzle
        // equipment have already reserved their space. Only cut into a
        // surviving volume. Never shift the street or add a step in it.
        void FitAlleys(Pitches land)
        {
            var lots = new List<int>();
            int count = Built.All.Count;
            for (int i = 0; i < count; i++)
            {
                var lot = Built.All[i];
                if (lot.Kind != BuiltKind.House || lot.Area != AreaKind.Alleys) continue;
                lots.Add(i);
                alleys.Add(SurveyHouse(land, lot, i));
            }
            // The nearest accessible workshop kept the keys and bearings.
            void Workshop(Point at)
            {
                AlleyHouse next = null;
                float distance = Maze.Pitch;
                foreach (var h in alleys)
                {
                    if (h.Use == AlleyUse.Broken || h.Upstairs || h.Lot.Gap(at) >= distance || h.High - h.Lot.Bottom > 1.35f) continue;
                    distance = h.Lot.Gap(at);
                    next = h;
                }
                if (next != null) next.Use = AlleyUse.Windlass;
            }
            Workshop(island.Works.Pan);
            Workshop(island.Works.Ballast);
            ShareWork();
            for (int i = 0; i < lots.Count; i++)
            {
                AlleyHouse room = alleys[i];
                RaiseHouse(room, lots[i]);
                FitWindow(room);
                KeepGable(room);
            }
            // Decide against the same continuous rear walls, including a
            // neighbouring gallery that may itself be opened later.
            for (int i = 0; i < lots.Count; i++)
                if (alleys[i].Upstairs) InspectStreet(alleys[i], lots[i]);
            for (int i = 0; i < lots.Count; i++)
            {
                AlleyHouse h = alleys[i];
                if (h.Light == null) continue;
                h.Rear = h.Box(0, h.Depth - AlleyHouse.Back / 2, h.Width, AlleyHouse.Back,
                               h.Lot.Bottom, h.Light.Left.Bottom);
                Built.Hollow(lots[i], h.Rear);
                Built.Add(h.Light.Left); Built.Add(h.Light.Right); Built.Add(h.Light.Header);
            }
        }

        // High landings could watch the next lane over the lean-to
        // roofs. Retain a solid back against a tower or a taller neighbour.
        void InspectStreet(AlleyHouse h, int index)
        {
            // Work shared a court. The garments kept dry in the loft
            // belonged to the trade that had the shortest walk to it.
            float near = float.MaxValue;
            foreach (var room in alleys)
            {
                if (room.Lot.Bay != h.Lot.Bay || room.Use is AlleyUse.Shelter or AlleyUse.Broken) continue;
                float distance = room.Door.Distance(h.Door);
                if (distance >= near) continue;
                h.Neighbour = room.Use; near = distance;
            }
            Point here = h.Head;
            float deck = h.Gallery.Top, eye = deck + 1.55f;
            bool Sees(Point there, float end)
            {
                if (Built.AcrossStreet(here, eye, there, end, index)) return false;
                foreach (var wall in island.Walls)
                    if (new MillPart(wall, MathF.Min(eye, end) - .1f).Crosses(here, eye, there, end, .025f, 0)) return false;
                for (int i = 1; i <= 12; i++)
                {
                    float f = i / 12f;
                    if (island.Sample(here + (there - here) * f).Y + .08f >= eye + (end - eye) * f) return false;
                }
                return true;
            }
            Point ahead = here - h.Out * 6;
            bool left = Sees(ahead - h.Along * 2, eye);
            bool right = Sees(ahead + h.Along * 2, eye);
            int turn = 0;
            if (!Sees(ahead, eye))
            {
                if (!left && !right) return;
                turn = left ? -1 : 1;
            }
            Point view = ahead + h.Along * (2 * turn);
            bool below = Sees(view, eye - 2.1f);
            float width = left && right ? 1.21f : .90f;
            float jamb = (h.Width - width) / 2 - .35f;
            float x = Rules.Clamp(h.StairX + .12f * turn, -jamb, jamb);
            // A clear view down lets the sill share the guard's line.
            // Keep the same narrow clearance under the head timber so
            // that a thrown stone can pass but a loaded body cannot.
            float sill = below ? h.Rail.Top + .11f : deck + 1.20f;
            float top = MathF.Min(deck + 1.93f, sill + .95f);
            h.Light = new GalleryLight(h, x, width, sill, top, view, below ? eye - 2.1f : eye);
        }

        // A street of interdependent households. Keep the loom at the
        // widest dry opening with even, indirect light. Wind yarn at the
        // next driest bench; neighbouring benches fold and bind the cloth.
        // In a blind court keep the best shelter instead of putting bedding
        // in every shed. A stair is already a separate place of refuge.
        void ShareWork()
        {
            var looms = new Dictionary<int, AlleyHouse>();
            var winders = new Dictionary<int, AlleyHouse>();
            var beds = new Dictionary<int, AlleyHouse>();
            float Light(AlleyHouse h) => h.Out.Dot(island.Frame.North) * MathF.Sin(island.Climate.Latitude);
            float Room(AlleyHouse h) => h.Width + .32f * Light(h) - h.Damp;
            float Dry(AlleyHouse h) => h.Depth - h.Damp - (h.High - h.Floor);
            void Keep(Dictionary<int, AlleyHouse> trades, AlleyHouse h)
            {
                if (!trades.TryGetValue(h.Lot.Bay, out var was) ||
                    (trades == looms ? Room(h) > Room(was) : Dry(h) > Dry(was))) trades[h.Lot.Bay] = h;
            }
            foreach (var h in alleys)
            {
                var sill = island.Sample(h.At(0, h.Depth - .49f));
                h.Damp = Rules.Clamp(.6f * sill.Moisture + .4f * sill.Flood, 0, 1);
                if (h.Use == AlleyUse.Loom) Keep(looms, h);
                if (h.Use == AlleyUse.Shelter && !h.Upstairs) Keep(beds, h);
            }
            foreach (var h in alleys)
            {
                int court = h.Lot.Bay;
                if (h.Use == AlleyUse.Loom && looms[court] != h)
                {
                    h.Use = AlleyUse.Cloth;
                    Keep(winders, h);
                }
                if (h.Use == AlleyUse.Shelter && !h.Upstairs && beds[court] != h) h.Use = AlleyUse.Stores;
            }
            foreach (var h in winders.Values) h.Use = AlleyUse.Winder;
        }

        // Only the weaving rooms retain a tall truss. One half survives,
        // borne at the front on the king post and the higher side pier.
        // Keep the casement's swing and the light on the keys clear.
        void KeepGable(AlleyHouse h)
        {
            if (h.Use is not (AlleyUse.Loom or AlleyUse.Winder)) return;
            if (h.Window >= 0 && hazards[h.Window].Along.Dot(h.Out) > .5f) return;
            float baseY = h.Left.Top;
            float rise = MathF.Min(h.Lot.Top - baseY - .12f, h.Width * (h.Use == AlleyUse.Loom ? .46f : .34f));
            if (rise < .91f) return;
            h.King = h.Box(0, .14f, .17f, .20f, baseY - .05f, baseY + rise);
            h.Cheek = h.Box(h.Hand * h.Width * .154f, .14f, h.Width * .26f, .13f, baseY, baseY + rise * .42f);
            Built.Add(h.King);
            Built.Add(h.Cheek);
        }

        // The old pot targets were set out from the original fronts. A
        // house may now open on the other street. Keep the pressure point
        // where the crockery already lies, even on that return wall.
        void FitWindow(AlleyHouse h)
        {
            var lot = h.Lot;
            for (int i = 0; i < hazards.Count; i++)
            {
                var pot = hazards[i];
                if (pot.Kind != HazardKind.Window || pot.Bay != lot.Bay || lot.Gap(pot.WindowFoot) > .002f) continue;
                Point outwards = pot.Along, along = outwards.Right;
                float half = MathF.Abs(lot.Half.Dot(along));
                float extent = MathF.Abs(lot.Half.Dot(outwards));
                Point mid = lot.At + outwards * (extent - .09f);
                if (MathF.Abs((mid - pot.WindowFoot).Dot(outwards) + .09f) > .002f) continue;
                if (h.Window >= 0) throw new InvalidOperationException("two loads on one old sill");
                h.Window = i;
                // Measure both surviving shoulders and the lane under
                // the sill, including a bank cut across the former house.
                float foot = pot.Y;
                for (int t = -2; t <= 2; t++)
                {
                    Point at = mid + along * ((half - .10f) * t / 2);
                    foot = MathF.Max(foot, island.Sample(at).Y);
                    foot = MathF.Max(foot, island.Sample(at + outwards * .62f).Y);
                }
                float sill = MathF.Max(foot + 2.42f, MathF.Min(lot.Top - .92f, MathF.Min(h.High, foot + .42f) + 3.47f));
                if (h.Upstairs) sill = MathF.Max(sill, h.Gallery.Top + .94f);
                hazards[i] = new Hazard(pot.Kind, pot.Area, pot.Bay, pot.At, outwards, pot.Y, pot.Reach,
                    pot.Phase, sill - pot.Y, pot.Throw);
                Built Box(Point p, float w, float d, float low, float high)
                {
                    Point xy = MathF.Abs(along.X) > 0 ? new Point(w, d) : new Point(d, w);
                    var box = new Built(BuiltKind.Frame, lot.Area, lot.Bay, p, xy * .5f, low, high);
                    Built.Add(box);
                    return box;
                }
                // Two through tenons bear on the old corner posts. Even
                // when the rest fell in, the posts form the load path.
                h.Lintel = Box(mid, 2 * half, .18f, sill - .19f, sill);
                for (int k = -1; k <= 1; k += 2)
                    Box(mid + along * (k * (half - .09f)), .17f, .17f, lot.Bottom, sill);
                // This is an actual opening. A sight line through the
                // moving leaf still ends at the closed back of the case.
                Point origin = pot.WindowFoot;
                Box(origin + outwards * (Hazard.SillLip / 2), Hazard.Casing, Hazard.SillLip, sill - .12f, sill);
                Box(origin + outwards * .02f, Hazard.Shutter, .07f, sill, sill + .78f);
                for (int k = -1; k <= 1; k += 2)
                    Box(origin + outwards * .27f + along * (k * (Hazard.Shutter / 2 + .067f)), .129f, .60f, sill, sill + .78f);
                Box(origin + outwards * .265f, Hazard.Casing + .11f, .79f, sill + .78f, sill + .9f);
            }
        }

        // The old blocks met a street at its centreline. A buttress from
        // the next court can take the last sixty-five centimetres out of
        // the corner of a stair. Set out the joists to its actual face.
        Built Inset(in Built lot, int front)
        {
            Point outwards = Maze.Ways[front], along = outwards.Right;
            float w = MathF.Abs(lot.Half.Dot(along)), d = MathF.Abs(lot.Half.Dot(outwards));
            float left = -w, right = w, back = -d, mouth = d;
            foreach (var wall in island.Walls)
            {
                Point delta = wall.Center - lot.At;
                float x = delta.Dot(along), z = delta.Dot(outwards);
                float ex = MathF.Abs(wall.Half.Dot(along)), ez = MathF.Abs(wall.Half.Dot(outwards));
                float a = right - x + ex, b = x + ex - left, c = mouth - z + ez, e = z + ez - back;
                float cut = MathF.Min(MathF.Min(a, b), MathF.Min(c, e));
                if (cut <= .001f) continue;
                if (MathF.Min(a, b) <= cut + .001f)
                {
                    if (a < b) right = x - ex;
                    else left = x + ex;
                }
                else if (c < e) mouth = z - ez;
                else back = z + ez;
            }
            // At a return in a lane the original target could lie under
            // the neighbour's eaves. The swing of the shutter keeps that
            // edge open all the way down to the pavement.
            foreach (var window in hazards)
            {
                if (window.Kind != HazardKind.Window || window.Bay != lot.Bay) continue;
                Point aim = window.Along, delta = lot.At - window.WindowFoot;
                float shoulder = MathF.Abs(lot.Half.Dot(aim.Right));
                if (MathF.Abs(delta.Dot(aim.Right)) >= shoulder + Hazard.Casing / 2 || delta.Dot(aim) <= 0) continue;
                Point edge = window.WindowFoot + aim * (Hazard.Pin + Hazard.Shutter + .09f) - lot.At;
                if (aim.Dot(along) > .5f) left = MathF.Max(left, edge.Dot(along));
                else if (aim.Dot(along) < -.5f) right = MathF.Min(right, edge.Dot(along));
                else if (aim.Dot(outwards) > .5f) back = MathF.Max(back, edge.Dot(outwards));
                else mouth = MathF.Min(mouth, edge.Dot(outwards));
            }
            var at = lot.At + along * ((right + left) * .5f) + outwards * ((mouth + back) * .5f);
            var span = (front & 1) == 0 ? new Point(mouth - back, right - left) : new Point(right - left, mouth - back);
            if (span.X <= .5f || span.Z <= .5f) throw new InvalidOperationException("house inside a maze wall");
            return new Built(lot.Kind, lot.Area, lot.Bay, at, span * .5f, lot.Bottom, lot.Top, lot.Face);
        }

        AlleyHouse SurveyHouse(Pitches land, in Built plot, int index)
        {
            var bay = Maze.Bays[plot.Bay];
            Point to = bay.At - plot.At;
            AlleyHouse best = null;
            float score = float.MinValue;
            for (int face = 0; face < 4; face++)
            {
                Point outwards = Maze.Ways[face];
                // The two sides of a corner are different prospects on the same lot.
                if (to.Dot(outwards) < 1) continue;
                var lot = Inset(plot, face);
                float high = float.MinValue;
                for (int i = 0; i <= 6; i++)
                for (int j = 0; j <= 6; j++)
                    high = MathF.Max(high, island.Sample(lot.At + new Point(lot.Half.X * (i / 3f - 1), lot.Half.Z * (j / 3f - 1))).Y);
                Point centre = lot.At + outwards * MathF.Abs(lot.Half.Dot(outwards));
                float sill = island.Sample(centre).Y;
                int hand = island.Sample(centre - outwards.Right).Y > island.Sample(centre + outwards.Right).Y ? -1 : 1;
                var h = new AlleyHouse(lot, face, hand, sill, high);
                float head = lot.Top - high;
                float relief = high - (lot.Bottom + .4f);
                bool whole = h.Width >= 1.9f && h.Depth > 1.98f && head > 2.52f && relief < 1.72f &&
                    HouseWalk(land, index, h.Approach, h.Interior);
                if (whole && h.Width >= 3.1f && h.Depth > 3.48f && head > 4.45f && relief < .55f)
                {
                    float deck = high + 2.24f;
                    float run = h.Depth - AlleyHouse.Landing - AlleyHouse.Back;
                    float start = island.Sample(h.At(h.StairX, 0)).Y + .08f;
                    float climb = (deck - start) * .5f;
                    float entry = hand * -.57f;
                    if (climb * 2 < run * .96f && HouseWalk(land, index, h.Foot, h.Head) &&
                        HouseWalk(land, index, h.Head, h.Balcony) &&
                        HouseWalk(land, index, h.At(entry, -1), h.At(entry, h.Depth - 1.48f)))
                    {
                        float span = h.Depth - AlleyHouse.Back;
                        h.Stair = h.Box(h.StairX, span * .5f, AlleyHouse.Flight, span, lot.Bottom,
                            start + climb, BuiltKind.Flight, outwards * -climb);
                        h.Gallery = h.Box(-hand * AlleyHouse.Flight * .5f, span - AlleyHouse.Landing * .5f,
                            h.Width - AlleyHouse.Post * 2 - AlleyHouse.Flight, AlleyHouse.Landing, deck - .18f, deck, BuiltKind.Deck);
                    }
                }
                // Prefer the flatter, open side. A central street offers a
                // longer approach than another blind corner.
                float fit = (whole ? 20 : 0) + (h.Upstairs ? 8 : 0) -
                    MathF.Abs(sill - island.Sample(h.Interior).Y) + (bay.Exits >= 3 ? h.Width : h.Depth);
                if (fit <= score) continue;
                if (whole) h.Use = FormerUse(h, bay, relief);
                best = h; score = fit;
            }
            return best;
        }

        bool HouseWalk(Pitches land, int index, Point a, Point b)
        {
            if (!land.Walk(a, b, .55f)) return false;
            for (int i = 0; i <= 8; i++)
            {
                Point p = a + (b - a) * (i / 8f);
                float y = island.Sample(p).Y;
                foreach (int n in Built.Near(p))
                {
                    if (n == index) continue;
                    var box = Built.All[n];
                    if (box.Gap(p) < .57f && box.Bottom < y + 1.9f && box.TopAt(p - box.At) > y + .3f) return false;
                }
            }
            foreach (var s in spots)
                if (s.Solid > 0 && (s.At.Distance(a) < s.Solid + .65f || s.At.Distance(b) < s.Solid + .65f)) return false;
            return true;
        }

        AlleyUse FormerUse(AlleyHouse h, MazeBay bay, float relief)
        {
            foreach (var spot in spots)
                if (spot.Kind is SpotKind.Person or SpotKind.Hearth && spot.At.Distance(h.Door) < 5.5f) return AlleyUse.Shelter;
            if (h.Upstairs || bay.Exits == 1) return AlleyUse.Shelter;
            if (bay.Exits > 1 && relief < .88f && h.Width > 3.35f) return AlleyUse.Loom;
            return AlleyUse.Stores;
        }

        void RaiseHouse(AlleyHouse h, int index)
        {
            var lot = h.Lot;
            const float post = AlleyHouse.Post, back = AlleyHouse.Back;
            float w = h.Width, d = h.Depth, x = (w - post) / 2;
            bool fallen = h.Use == AlleyUse.Broken;
            float eave = fallen ? MathF.Min(lot.Top, h.High + 1.22f) :
                h.Upstairs ? h.Gallery.Top + 2.05f : MathF.Min(lot.Top - .25f, h.High + 2.7f);
            float crown = MathF.Min(lot.Top, eave + (fallen ? .76f : .57f));
            h.Rear = h.Box(0, d - back / 2, w, back, lot.Bottom, crown);
            Built.Hollow(index, h.Rear);
            Built Side(int sign)
            {
                float start = fallen ? (sign == h.Hand ? d * .56f : .23f) : .02f;
                float end = d - back;
                var wall = h.Box(sign * x, (end + start) / 2, post, end - start, lot.Bottom, eave);
                Built.Add(wall);
                return wall;
            }
            h.Left = Side(-1); h.Right = Side(1);
            if (fallen) return;
            // Strip the front courses where the timbers failed. The
            // remaining covering bears on both gables and the rear.
            float reach = (d - back) * (h.Upstairs ? .48f : h.Use == AlleyUse.Stores ? .56f : .84f);
            float y = h.Upstairs ? h.Gallery.Top + 2.03f : eave - .13f;
            // The keeper worked under a stripped roof. Only the slates
            // over the side walls survived. Light and thrown objects pass
            // between the two runs of boarding.
            float sheet = h.OpenRoof ? w / h.Spans - post : w - 2 * post;
            float edge = h.OpenRoof ? (w - sheet) / 2 - post : 0;
            float roof = d - back - reach / 2;
            h.Cover = h.Box(-edge, roof, sheet, reach, y, y + .12f);
            Built.Add(h.Cover);
            if (h.OpenRoof) Built.Add(h.Box(edge, roof, sheet, reach, y, y + .12f));
            if (h.Upstairs)
            {
                Built.Add(h.Stair);
                Built.Add(h.Gallery);
                float deck = h.Gallery.Top;
                h.Rail = h.Box(-h.Hand * AlleyHouse.Flight * .5f, d - back - AlleyHouse.Landing - .05f,
                    w - post * 2 - AlleyHouse.Flight, .10f, deck - .13f, deck + .75f);
                Built.Add(h.Rail);
            }
            float bench = h.Upstairs ? -h.Hand * AlleyHouse.Flight * .5f : 0;
            float width = h.Upstairs ? w - post * 2 - AlleyHouse.Flight - .18f : w * .5f;
            float top = island.Sample(h.At(bench, d - .48f)).Y + (h.Use == AlleyUse.Shelter ? .48f : .84f);
            h.Table = h.Box(bench, d - .49f, MathF.Min(1.54f, width), .56f, lot.Bottom, top);
            Built.Add(h.Table);
            if (h.Use is AlleyUse.Loom or AlleyUse.Windlass or AlleyUse.Winder or AlleyUse.Cloth)
            {
                float span = MathF.Min(1.54f, width);
                h.Rack = h.Use switch
                {
                    AlleyUse.Windlass => h.Box(bench, d - .43f, span, .30f, top, top + 1.02f),
                    AlleyUse.Loom => h.Box(bench, d - .49f, span - .20f, .14f, top, top + 1.08f),
                    AlleyUse.Winder => h.Box(bench, d - .49f, 1.15f, .30f, top, top + 1.03f),
                    _ => h.Box(bench, d - .49f, span - .16f, .44f, top, top + .28f)
                };
                Built.Add(h.Rack);
            }
        }
    }
}

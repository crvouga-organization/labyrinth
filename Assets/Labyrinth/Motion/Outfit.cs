using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // A person ready to be drawn. Dressed once on loading and then shared,
    // read only, by every view of them.
    public sealed class Outfit
    {
        public readonly BodyShape Shape;
        internal readonly Figure Figure;
        internal readonly Dressed Body;
        internal readonly SleepFit Bedding;
        internal readonly bool IsCrew;
        internal readonly float Hide;       // skin, red + 256 green + 65536 blue
        // Only a change in what is worn in bed needs a second cut.
        public Outfit Night { get; private set; }
        internal bool IsResident { get; private set; }

        // Corners a level of detail uses, renumbered so that a distant
        // person costs only what they show.
        internal sealed class Cut
        {
            public readonly FigureCorner[] Corners;
            public readonly ushort[] Faces;

            internal Cut(FigureCorner[] from, ushort[] faces, ushort[] place)
            {
                int count = 0;
                Faces = new ushort[faces.Length];
                for (int i = 0; i < faces.Length; i++)
                {
                    ref ushort slot = ref place[faces[i]];
                    if (slot == 0) slot = (ushort)++count;
                    Faces[i] = (ushort)(slot - 1);
                }
                // Preserve first-use order, copy each shared corner once and
                // leave the table empty for the next cut of this same body.
                Corners = new FigureCorner[count];
                for (int i = 0; i < place.Length; i++)
                {
                    if (place[i] == 0) continue;
                    Corners[place[i] - 1] = from[i];
                    place[i] = 0;
                }
            }
        }

        internal readonly Cut[] Levels = new Cut[Figure.Levels];
        // Which level throws the shadow of one that is seen.
        internal static int Caster(int level) => Math.Min(level + 1, Figure.Levels - 1);
        internal readonly Cut Sleeves;
        internal readonly float Cap;

        public Outfit(Figure figure, BodyShape shape, in Wardrobe wardrobe) : this(figure, shape, Look.Of(figure, shape, wardrobe), false) { }

        internal static Outfit Watch(Figure figure, BodyShape shape) =>
            new Outfit(figure,shape,Look.Watch(figure,shape),false);

        internal static Outfit BoatKeeper(Figure figure, BodyShape shape) =>
            new Outfit(figure,shape,Look.BoatKeeper(figure,shape),false);

        public static Outfit Resident(Figure figure, BodyShape shape, in Wardrobe wardrobe)
        {
            Look day = Look.Of(figure, shape, wardrobe), night = Look.Of(figure, shape, wardrobe, forBed: true);
            var outfit = new Outfit(figure, shape, day, false);
            if (!day.Wears.TrueForAll(night.Wears.Contains)) outfit.Night = new Outfit(figure, shape, night, false);
            outfit.IsResident = outfit.Night.IsResident = true;
            return outfit;
        }

        public static Outfit Crew(Figure figure, int seat, Ware armour = Ware.None)
        {
            if ((uint)seat >= Rules.Crew) throw new ArgumentOutOfRangeException(nameof(seat));
            var shape = BodyShape.For((ulong)seat);
            var day = Look.Crew(figure, shape, seat, armour);
            var outfit = new Outfit(figure, shape, day, true);
            if (day.Wears.Contains("satchel"))
                outfit.Night = new Outfit(figure, shape, Look.Crew(figure, shape, seat, armour, forBed: true), true);
            return outfit;
        }

        Outfit(Figure figure, BodyShape shape, Look look, bool crew)
        {
            Figure = figure;
            Shape = shape;
            IsCrew = crew;
            Hide = look.Hide;
            Night = this;
            Body = new Dressed(figure, shape, look, crew);
            var place = new ushort[Body.Corners.Length];
            for (int l = 0; l < Levels.Length; l++) Levels[l] = new Cut(Body.Corners, Body.Faces[l], place);
            // Nobody sees fingers or eyes move from there. Their bones rest.
            var far = Levels[Levels.Length - 1].Corners;
            for (int i = 0; i < far.Length; i++) Join(ref far[i], Distant);
            // Fit the back, hands and heels to a real mattress before
            // the packed outfit can discard its high-resolution corners.
            Bedding = new SleepFit(this);
            if (!crew) return;
            Sleeves = new Cut(Body.Corners, Body.Arms, place);
            var arms = Sleeves.Corners;
            var open = Rim(Sleeves.Faces, arms.Length);
            var leftAxis = Vector3.Normalize(Body.Marks[(int)Joint.ArmL] - Body.Marks[(int)Joint.ForeL]);
            var rightAxis = Vector3.Normalize(Body.Marks[(int)Joint.ArmR] - Body.Marks[(int)Joint.ForeR]);
            for (int i = 0; i < arms.Length; i++)
            {
                bool right = arms[i].At.X > 0;
                var shoulder = Body.Marks[(int)(right ? Joint.ArmR : Joint.ArmL)];
                var axis = right ? rightAxis : leftAxis;
                var from = arms[i].At - shoulder;
                // The underarm seam sits below the joint. Finish the cut
                // level with it, or the hollow end shows in the picture.
                float along = Vector3.Dot(from, axis);
                if (open[i] && along < 0 && along > -.11f * shape.Height)
                {
                    from -= axis * along;
                    arms[i].At = shoulder + from;
                    arms[i].MapSkin();
                    along = 0;
                }
                if (along >= 0) Cap = MathF.Max(Cap, from.Length());
                Join(ref arms[i], right ? RightSleeve : LeftSleeve);
            }
        }

        // For whoever only shows this person. Every level has corners of its
        // own by now, so the figure they were cut from would lie here twice.
        public Outfit Packed()
        {
            Body.LetGo();
            Night.Body.LetGo();
            return this;
        }

        // Corners on an edge with a triangle on one side only.
        internal static bool[] Rim(ushort[] faces, int corners)
        {
            // Most edges occur in two triangles.
            var sides = new Dictionary<int, int>(faces.Length / 2 + corners / 8);
            for (int i = 0; i < faces.Length; i++)
            {
                int a = faces[i], b = faces[i % 3 == 2 ? i - 2 : i + 1], key = Math.Min(a, b) << 16 | Math.Max(a, b);
                sides.TryGetValue(key, out int n);
                sides[key] = n + 1;
            }
            var rim = new bool[corners];
            foreach (var pair in sides) if (pair.Value == 1) rim[pair.Key >> 16] = rim[pair.Key & 0xffff] = true;
            return rim;
        }

        // The owner sees their own arms while they stand. Fallen or asleep,
        // the picture belongs to somebody else.
        internal static bool OwnArms(bool firstPerson, Condition life) => firstPerson && life == Condition.Awake;

        static uint Mitten(uint bone) =>
            bone >= (uint)Joint.FingersR ? (uint)Joint.HandR : bone >= (uint)Joint.FingersL ? (uint)Joint.HandL :
            bone >= (uint)Joint.Jaw && bone <= (uint)Joint.LipR ? (uint)Joint.Head : bone;

        // Joint names and the cuts they belong to are common to every rig.
        static readonly uint[] Distant = Map(Mitten);
        static readonly uint[] LeftSleeve = Map(b => Dressed.Limb(b) ? b : (uint)Joint.ArmL);
        static readonly uint[] RightSleeve = Map(b => Dressed.Limb(b) ? b : (uint)Joint.ArmR);

        static uint[] Map(Func<uint, uint> to)
        {
            var joints = new uint[Figure.Bones];
            for (uint i = 0; i < joints.Length; i++) joints[i] = to(i);
            return joints;
        }

        // A remapped finger and its palm can now use the same joint.
        // Add their exact byte shares once so the shader only needs one
        // matrix. Keep first-use order, including the leading joint.
        static void Join(ref FigureCorner v, uint[] to)
        {
            uint bones = 0, weights = 0;
            int end = 0;
            for (int i = 0; i < 32; i += 8)
            {
                uint w = v.Weights >> i & 255;
                if (w == 0) continue;
                uint joint = to[v.Bones >> i & 255];
                int at = 0;
                while (at < end && (bones >> at & 255) != joint) at += 8;
                if (at == end)
                {
                    bones |= joint << at;
                    end += 8;
                }
                weights += w << at; // all four shares sum to 255
            }
            // Even the empty slots on a sleeve must name a limb.
            for (int i = end; i < 32; i += 8) bones |= (bones & 255) << i;
            v.Bones = bones;
            v.Weights = weights;
        }
    }
}

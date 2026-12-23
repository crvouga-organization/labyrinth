using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // One animal as it is this moment.
    public struct AnimalSight
    {
        public AnimalKind Kind;
        public Vector3 At;      // where its feet are, or would be
        public float Yaw, Size;
        public uint Tint;       // 0x808080 leaves the coat as it is
        public float Own;       // a number of its own, for the pattern of its coat
        public Mood Mood;
    }

    // Chooses who is drawn and how finely, and writes their joints where the
    // graphics card finds them. Everything is set aside once.
    public sealed class AnimalSheet
    {
        public const int Rows = 96, Wide = AnimalBody.MostJoints * 3, Levels = AnimalBody.Levels, Budget = 8000;
        public const int Kinds = (int)AnimalKind.Count;

        public readonly float[] Texels = new float[Rows * Wide * 4];
        // For each kind and level: the row, the coat's colour, and where its pattern starts.
        public readonly Vector3[][] Copies = new Vector3[Kinds * Levels][];
        public readonly int[] Count = new int[Kinds * Levels];
        // The space they take up between them. A draw gets the lamps that reach into it.
        public readonly Vector3[] Low = new Vector3[Kinds * Levels], High = new Vector3[Kinds * Levels];
        public int Used { get; private set; }
        public int Triangles { get; private set; }

        readonly Flesh.Bone[] bones = new Flesh.Bone[AnimalBody.MostJoints];
        readonly AnimalSight[] sights = new AnimalSight[512];
        readonly float[] near = new float[512];
        readonly int[] order = new int[512];
        readonly byte[] fine = new byte[512];
        readonly float[] nearest = new float[Kinds * Levels];
        readonly Vector4[] sides = new Vector4[5];
        int seen;
        Vector3 eye;

        public AnimalSheet() { for (int i = 0; i < Copies.Length; i++) Copies[i] = new Vector3[Rows]; }

        // The eye, and everything it can see: clip space from world space.
        public void Open(Vector3 eye, in Matrix4x4 view)
        {
            this.eye = eye; seen = 0;
            Vector4 x = new Vector4(view.M11, view.M21, view.M31, view.M41), y = new Vector4(view.M12, view.M22, view.M32, view.M42), w = new Vector4(view.M14, view.M24, view.M34, view.M44);
            Side(0, w + x); Side(1, w - x); Side(2, w + y); Side(3, w - y); Side(4, w);
        }

        void Side(int i, Vector4 p) => sides[i] = p / Max(1e-6f, new Vector3(p.X, p.Y, p.Z).Length());

        // How small an animal gets before it is left out, in its own lengths.
        static float Far(AnimalKind kind) => kind is AnimalKind.Gull or AnimalKind.Crow or AnimalKind.Heron ? 300 : kind is AnimalKind.Martin or AnimalKind.Bat ? 260 : kind is AnimalKind.Butterfly or AnimalKind.Moth ? 210 : 125;

        public static float Metres(AnimalKind kind) => AnimalBody.For(kind).Reach * Far(kind);

        public void Put(in AnimalSight a)
        {
            if (seen == sights.Length || !Sees(a.Kind, a.At, a.Size, out float away)) return;
            sights[seen] = a; near[seen] = away; order[seen] = seen; seen++;
        }

        // Whether anybody would see it there, and how many of its lengths off. Ask before
        // working out what it is doing.
        public bool Sees(AnimalKind kind, Vector3 place, float size, out float away)
        {
            float reach = AnimalBody.For(kind).Reach * size;
            away = Vector3.Distance(place, eye) / reach;
            if (away > Far(kind)) return false;
            // Its shadow may show where it does not.
            var at = new Vector4(place, 1);
            foreach (var side in sides) if (Vector4.Dot(side, at) < -reach - 1.5f) return false;
            return true;
        }

        public static int Level(float away) => away < 13 ? 0 : away < 34 ? 1 : 2;

        // Takes one level from the smallest of those that have it, and so on
        // up, until the rest fits. A second look at a large animal is worth
        // less than the feet of a small one.
        int Thin(int triangles, int level, int spare)
        {
            for (int i = Math.Min(seen, Rows) - 1; i >= spare && triangles > Budget; i--)
            {
                if (fine[i] != level) continue;
                var cuts = AnimalBody.For(sights[order[i]].Kind).Cuts;
                triangles += cuts[level + 1].Triangles - cuts[level].Triangles;
                fine[i]++;
            }
            return triangles;
        }

        // The largest first. Whatever does not fit even so is left out.
        public void Close()
        {
            Used = Triangles = 0;
            Array.Clear(Count, 0, Count.Length);
            Array.Sort(near, order, 0, seen);
            int wanted = 0;
            for (int i = 0; i < seen; i++) { fine[i] = (byte)Level(near[i]); if (i < Rows) wanted += AnimalBody.For(sights[order[i]].Kind).Cuts[fine[i]].Triangles; }
            wanted = Thin(wanted, 0, 1); wanted = Thin(wanted, 1, 1); wanted = Thin(wanted, 0, 0); Thin(wanted, 1, 0);
            for (int i = 0; i < seen && Used < Rows; i++)
            {
                ref readonly var a = ref sights[order[i]];
                var body = AnimalBody.For(a.Kind);
                int level = fine[i];
                if (Triangles + body.Cuts[level].Triangles > Budget) continue;
                AnimalMotion.Pose(a.Kind, body.Joints, a.Mood, bones);
                body.Write(bones, a.At, AnimalMotion.Stand(a.Yaw, a.Mood), a.Size, Texels, Used * Wide * 4);
                int list = (int)a.Kind * Levels + level;
                // The nearest come first.
                if (Count[list] == 0) nearest[list] = near[i];
                var room = new Vector3(body.Reach * a.Size + .1f);
                Low[list] = Count[list] == 0 ? a.At - room : Vector3.Min(Low[list], a.At - room);
                High[list] = Count[list] == 0 ? a.At + room : Vector3.Max(High[list], a.At + room);
                Copies[list][Count[list]++] = new Vector3(Used, a.Tint & 0xffffff, a.Own * 3);
                Triangles += body.Cuts[level].Triangles;
                Used++;
            }
        }

        // Whoever is heavy enough darkens the ground and lays the grass.
        public void Press(ContactShade shade)
        {
            for (int i = 0; i < seen; i++)
            {
                ref readonly var a = ref sights[order[i]];
                if (near[i] * AnimalBody.For(a.Kind).Reach > 30) return;
                var (wide, length) = a.Kind switch { AnimalKind.Sheep => (.20f, .39f), AnimalKind.Goat => (.16f, .36f), AnimalKind.Dog => (.11f, .29f), _ => (0f, 0f) };
                // The belly of one that lies spreads, and nearly touches.
                float down = MathF.Max(a.Mood.Rest, .5f * a.Mood.Sit);
                if (wide > 0) shade.Animal(a.At, a.Yaw, a.Mood.Slope, (wide + .05f * down) * a.Size, length * a.Size, down);
            }
        }

        // Grows every body, one at a time, so that a loading page can breathe.
        public static IEnumerable<object> Prepare()
        {
            for (int kind = 0; kind < Kinds; kind++) foreach (var step in AnimalBody.Steps((AnimalKind)kind)) yield return step;
        }

        // For whoever measures how long they take.
        internal static void Forget() => AnimalBody.Forget();

        // Too small, or too far under water, to leave a shadow anybody would see.
        public static bool Shaded(AnimalKind kind) => kind is not (AnimalKind.Fish or AnimalKind.Butterfly or AnimalKind.Moth or AnimalKind.Bat);

        // Nor does a draw need one of which even the nearest is a few dots high.
        public bool Casts(int list) => Shaded((AnimalKind)(list / Levels)) && nearest[list] < 60;

        internal static AnimalBody.Cut Cut(int list) => AnimalBody.For((AnimalKind)(list / Levels)).Cuts[list % Levels];
    }
}

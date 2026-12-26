using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The small animals: their bodies, where they live, and what they mind.
        static void AnimalChecks(string[] args)
        {
            ulong first = 7;
            int count = 1, minutes = 6;
            string charts = null;
            bool bodies = true, places = true, quay = false;
            for (int i = 1; i < args.Length; i++)
                switch (args[i])
                {
                    case "--seed": first = Rules.ParseSeed(args[++i]); break;
                    case "--count": count = int.Parse(args[++i]); break;
                    case "--minutes": minutes = int.Parse(args[++i]); break;
                    case "--charts": charts = args[++i]; break;
                    case "--bodies": places = false; break;
                    case "--places": bodies = false; break;
                    case "--quay": bodies = false; quay = true; break;
                    default: throw new ArgumentException("Use animals [--seed ID] [--count N] [--minutes N] [--charts DIRECTORY] [--bodies] [--places] [--quay]");
                }
            if (bodies) CheckAnimalBodies();
            if (!places) return;
            for (int n = 0; n < count; n++)
            {
                ulong seed = unchecked(first + (ulong)n);
                string saved = charts == null ? null : Path.Combine(charts, seed + ".chart");
                Chart Load() => saved != null && File.Exists(saved) ? Surveyor.Read(File.ReadAllBytes(saved), seed) : Surveyor.Create(seed, null, CancellationToken.None);
                Chart one = Load();
                if (quay)
                {
                    WatchPier(one.First, minutes);
                    if (count == 1) WatchPier(one.Second, minutes);
                    continue;
                }
                var two = Load();
                CheckAnimalLives(one.First, two.First, minutes);
                if (count == 1) CheckAnimalLives(one.Second, two.Second, minutes);
            }
        }

        // The moment of a step on such a slope at which the fewest feet are within 8 mm of the ground, if that is too few.
        static string Aloft(AnimalKind kind, AnimalBody body, float rise, Flesh.Bone[] bones, float[] sheet)
        {
            bool four = kind is AnimalKind.Sheep or AnimalKind.Goat or AnimalKind.Dog;
            if (!four && rise != 0) return "";
            int[] ends = four ? new[] { Beast.FrontL + 2, Beast.FrontL + 5, Beast.FrontL + 8, Beast.FrontL + 11 } : new[] { Fowl.ToeL, Fowl.ToeR };
            int need = ends.Length / 2, fewest = 9, times = 0;
            string when = "";
            for (int k = 0; k < 60; k++)
            {
                AnimalMotion.Pose(kind, body.Joints, new Mood { Seconds = 5, Own = .3f, Go = 1, Slope = rise, Stride = k / 60f }, bones);
                body.Write(bones, default, Quaternion.Identity, 1, sheet, 0);
                var above = ends.Select(e => body.Cuts[1].Corners.Where(c => (c.Joints & 255) == e).Select(c => Placed(c, sheet, 0)).Min(p => p.Y - rise * p.Z)).ToArray();
                int down = above.Count(y => y < .008f);
                if (down < need) times++;
                if (down < fewest) { fewest = down; when = $"{k / 60f:F2} of a step with {string.Join(", ", above.Select(y => $"{1000 * y:F0}"))} mm"; }
            }
            return fewest >= need ? "" : $"\n  {kind} on a slope of {rise}: {fewest} at {when}, too few in {times} of 60";
        }

        // How much of its right eye somebody at its side sees past the skin, 1 for a kind without eyes.
        static float Seen(AnimalBody.Cut cut)
        {
            bool Eye(int i) => (cut.Corners[i].Joints >> 16 & 255) == (uint)Coat.Eye;
            var eye = Enumerable.Range(0, cut.Corners.Length).Where(i => Eye(i) && cut.Corners[i].At.X > 0).Select(i => cut.Corners[i].At).ToArray();
            if (eye.Length == 0) return 1;
            float middle = eye.Average(p => p.X);
            var front = eye.Where(p => p.X >= middle).ToArray();
            int open = front.Length;
            foreach (var p in front)
                for (int f = 0; f < cut.Faces.Length; f += 3)
                {
                    if (Eye(cut.Faces[f])) continue;
                    Vector3 a = cut.Corners[cut.Faces[f]].At, b = cut.Corners[cut.Faces[f + 1]].At, c = cut.Corners[cut.Faces[f + 2]].At;
                    float Side(Vector3 from, Vector3 to) => (to.Y - from.Y) * (p.Z - from.Z) - (to.Z - from.Z) * (p.Y - from.Y);
                    float u = Side(b, c), v = Side(c, a), w = Side(a, b), all = u + v + w;
                    if (all == 0 || u / all < 0 || v / all < 0 || w / all < 0 || (u * a.X + v * b.X + w * c.X) / all <= p.X) continue;
                    open--;
                    break;
                }
            return open / (float)front.Length;
        }

        static Vector3 Placed(AnimalCorner c, float[] sheet, int row)
        {
            Vector3 By(int joint)
            {
                int k = row * AnimalSheet.Wide * 4 + joint * 12;
                float At(int r) => sheet[k + r] * c.At.X + sheet[k + r + 1] * c.At.Y + sheet[k + r + 2] * c.At.Z + sheet[k + r + 3];
                return new Vector3(At(0), At(4), At(8));
            }
            float share = (sbyte)(c.Normal >> 24) / 127f;
            return Vector3.Lerp(By((int)(c.Joints & 255)), By((int)(c.Joints >> 8 & 255)), share);
        }

        static void CheckAnimalBodies()
        {
            Require(Marshal.SizeOf<AnimalCorner>() == AnimalCorner.Size && Marshal.OffsetOf<AnimalCorner>("Normal").ToInt32() == 12 && Marshal.OffsetOf<AnimalCorner>("Dye").ToInt32() == 16 &&
                    Marshal.OffsetOf<AnimalCorner>("Joints").ToInt32() == 20 && Marshal.OffsetOf<AnimalCorner>("Cloth").ToInt32() == 24, "the corner of an animal disagrees with its mesh");
            var sheet = new float[AnimalSheet.Rows * AnimalSheet.Wide * 4];
            var bones = new Flesh.Bone[AnimalBody.MostJoints];
            int bytes = 0;
            float slip = 0, whole = 0;
            string slides = "", blind = "", aloft = "";
            float deep = 0;
            for (var kind = AnimalKind.Sheep; kind < AnimalKind.Count; kind++)
            {
                var body = AnimalBody.For(kind);
                int[] triangles = body.Cuts.Select(c => c.Triangles).ToArray();
                Require(body.Joints.Length <= AnimalBody.MostJoints && triangles[0] <= 2600 && triangles[1] <= 1000 && triangles[2] <= 420 && triangles[0] > triangles[1] && triangles[1] > triangles[2], $"{kind} has {string.Join(", ", triangles)} triangles");
                foreach (var cut in body.Cuts)
                {
                    bytes += cut.Corners.Length * AnimalCorner.Size + cut.Faces.Length * 2;
                    foreach (int f in cut.Faces) Require(f < cut.Corners.Length, kind + " has a face without a corner");
                    foreach (var c in cut.Corners)
                    {
                        var n = new Vector3((sbyte)c.Normal, (sbyte)(c.Normal >> 8), (sbyte)(c.Normal >> 16)) / 127;
                        Require((c.Joints & 255) < body.Joints.Length && (c.Joints >> 8 & 255) < body.Joints.Length && MathF.Abs(n.Length() - 1) < .02f && c.At.Length() < 3, kind + " has a damaged corner");
                    }
                }
                foreach (var cut in body.Cuts.Take(2)) if (Seen(cut) < .5f) blind += $"\n  {kind} of {cut.Triangles} triangles: {Seen(cut):P0}";
                // Whatever it is told to do, it stays in one piece and out of the ground.
                for (int k = 0; k < 160; k++)
                {
                    float Any(int tag) => Rules.Unit((ulong)k, (ulong)tag);
                    bool Some(int tag) => Any(tag) > .7f;
                    var mood = new Mood
                    {
                        Seconds = Any(1) * 3600, Own = Any(2), Stride = Any(3) * 900, Go = Some(4) ? 1 : 0, Haste = Some(5) ? Any(6) : 0, Slope = Any(7) - .5f, Feed = Some(8) ? 1 : 0,
                        Rest = Some(9) ? 1 : 0, Sit = Some(10) ? 1 : 0, Heed = Any(11), Call = Any(12), Look = 2 * Any(13) - 1, Fly = Some(14) ? 1 : 0, Beat = Any(15) * 99, Power = Any(16), Bank = Any(17) - .5f, Climb = Any(18) - .5f
                    };
                    AnimalMotion.Pose(kind, body.Joints, mood, bones);
                    body.Write(bones, new Vector3(40, 3, -20), Quaternion.CreateFromAxisAngle(Vector3.UnitY, Any(19) * 6), 1, sheet, 0);
                    foreach (var c in body.Cuts[2].Corners)
                    {
                        var p = Placed(c, sheet, 0) - new Vector3(40, 3, -20);
                        Require(p.Length() < body.Reach * 1.75f + .05f, $"{kind} came apart: {p} of {body.Reach} in pose {k}");
                    }
                }
                // A foot that bears weight stays where it was put.
                if (kind is AnimalKind.Fish or AnimalKind.Butterfly or AnimalKind.Moth or AnimalKind.Bat or AnimalKind.Crab or AnimalKind.Frog) continue;
                foreach (float haste in kind is AnimalKind.Dog or AnimalKind.Goat or AnimalKind.Hen ? new[] { 0f, 1f } : new[] { 0f })
                {
                    float step = AnimalMotion.Stride(kind, haste);
                    var last = new Vector3[body.Cuts[1].Corners.Length];
                    int planted = 0;
                    float near = MathF.Min(.004f, .012f * body.Reach);  // of the ground, to pass for touching it
                    var worst = (Slid: 0f, Phase: 0f, Now: 0f, Before: 0f);
                    var sunk = (Deep: 0f, Phase: 0f, Joint: 0u);
                    for (int k = 0; k <= 120; k++)
                    {
                        float way = k * step / 60;
                        AnimalMotion.Pose(kind, body.Joints, new Mood { Seconds = 5, Own = .3f, Go = 1, Haste = haste, Stride = way / step }, bones);
                        body.Write(bones, new Vector3(0, 0, way), Quaternion.Identity, 1, sheet, 0);
                        for (int i = 0; i < last.Length; i++)
                        {
                            var p = Placed(body.Cuts[1].Corners[i], sheet, 0);
                            if (-p.Y > sunk.Deep) sunk = (-p.Y, k % 60 / 60f, body.Cuts[1].Corners[i].Joints & 255);
                            // The soles: whatever is within a hair of the ground now and was a moment ago.
                            deep = MathF.Max(deep, -p.Y / body.Reach);
                            if (k > 0 && p.Y < near && last[i].Y < near) { planted++; float slid = MathF.Abs(p.Z - last[i].Z) / step; if (slid > worst.Slid) worst = (slid, k % 60 / 60f, p.Y, last[i].Y); }
                            last[i] = p;
                        }
                    }
                    Require(planted > 100, kind + " never sets a foot down");
                    // Walking, some of them always carry it: two of four, one of two. So no foot may hover.
                    if (haste == 0) foreach (float rise in new[] { -.4f, 0f, .4f }) aloft += Aloft(kind, body, rise, bones, sheet);
                    if (worst.Slid >= .012f) slides += $"\n  {kind} at haste {haste}: {worst.Slid:P1} of a step at {worst.Phase:F2} of it, {worst.Before * 1000:F1} and {worst.Now * 1000:F1} mm up";
                    if (sunk.Deep >= .012f * body.Reach + .002f) slides += $"\n  {kind} at haste {haste}: joint {sunk.Joint} is {sunk.Deep * 1000:F1} mm under the ground at {sunk.Phase:F2} of a step";
                    slip = MathF.Max(slip, worst.Slid);
                }
            }
            Require(slides == "", "feet slide or sink:" + slides);
            Require(aloft == "", "a walking animal is on too few feet:" + aloft);
            Require(blind == "", "of an eye seen from the side too little shows:" + blind);
            // A sheep that stops on a hillside stands on it, and on a floor above it stands on the floor.
            Matrix4x4 ahead = Matrix4x4.CreateLookAtLeftHanded(default, new Vector3(0, 0, 1), Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfViewLeftHanded(1.05f, 1.6f, .08f, 6000);
            foreach (float floor in new[] { 0f, .5f })
                foreach (float yaw in new[] { 0f, 1.2f, 3.1f })
                {
                    float Hill(Point p) => .3f * (p.Z - 4) - 1;
                    var still = new[] { new ActorPose(64, ActorKind.Sheep, new PropPose(new Point(0, 4), floor - 1, yaw), default, default, slope: 0) };
                    var one = new AnimalSheet();
                    one.Open(default, ahead);
                    new AnimalHerd(7, Hill).Show(still, still, 1, 5, one);
                    one.Close();
                    var sheep = AnimalBody.For(AnimalKind.Sheep);
                    foreach (int end in new[] { Beast.FrontL + 2, Beast.FrontL + 5, Beast.FrontL + 8, Beast.FrontL + 11 })
                    {
                        float off = sheep.Cuts[0].Corners.Where(c => (c.Joints & 255) == end).Select(c => Placed(c, one.Texels, 0)).Min(p => p.Y - (floor > 0 ? floor - 1 : Hill(new Point(p.X, p.Z))));
                        Require(one.Used == 1 && MathF.Abs(off) < .05f, $"a sheep that stands {(floor > 0 ? "on a floor" : "on a hillside")} and looks {yaw} has a foot {off:F2} m off it");
                    }
                }
            // One that lies on a hillside lies on it with both flanks, whichever way it looks.
            foreach (float yaw in new[] { 0f, 1.57f, 2.6f, -1.2f })
            {
                float Hill(Point p) => .35f * (p.Z - 4) - 1;
                var still = new[] { new ActorPose(64, ActorKind.Sheep, new PropPose(new Point(0, 4), -1, yaw), default, default, pose: 4, slope: 0) };
                var one = new AnimalSheet();
                one.Open(default, ahead);
                new AnimalHerd(7, Hill).Show(still, still, 1, 5, one);
                one.Close();
                Point right = Point.Forward(yaw + MathF.PI / 2);
                foreach (int side in new[] { -1, 1 })
                {
                    float off = AnimalBody.For(AnimalKind.Sheep).Cuts[0].Corners.Select(c => Placed(c, one.Texels, 0)).Where(p => side * (p.X * right.X + (p.Z - 4) * right.Z) > .06f).Min(p => p.Y - Hill(new Point(p.X, p.Z)));
                    Require(off is > -.08f and < .03f, $"a sheep that lies on a hillside and looks {yaw} has its {(side < 0 ? "left" : "right")} flank {off:F2} m over it");
                }
            }
            // Far off it leaves no shadow anybody would see, and behind the eye it costs nothing.
            foreach (var (metres, used, casts) in new[] { (12f, 1, true), (70f, 1, false), (-9f, 0, false) })
            {
                var one = new AnimalSheet();
                one.Open(default, ahead);
                one.Put(new AnimalSight { Kind = AnimalKind.Gull, At = new Vector3(0, 0, metres), Size = 1, Tint = 0x808080 });
                one.Close();
                Require(one.Used == used && Enumerable.Range(0, one.Count.Length).Any(l => one.Count[l] > 0 && one.Casts(l)) == casts, $"a gull {metres} m ahead is {(one.Used == 0 ? "left out" : "drawn")} with {(casts ? "no" : "a")} shadow");
            }
            // One that lies down kneels: the knee in front on the ground, the hoof behind it under the breast.
            foreach (var kind in new[] { AnimalKind.Sheep, AnimalKind.Goat })
            {
                var body = AnimalBody.For(kind);
                AnimalMotion.Pose(kind, body.Joints, new Mood { Rest = 1 }, bones);
                foreach (int leg in new[] { Beast.FrontL, Beast.FrontR })
                {
                    Vector3 knee = bones[leg + 1].Out(default), hoof = bones[leg + 2].Out(default);
                    Require(knee.Y is > .02f and < .12f && hoof.Z < knee.Z - .1f && knee.Z < body.Joints[Beast.Chest].Z + .32f, $"a resting {kind} has a knee {knee.Y:F2} m up and {knee.Z - body.Joints[Beast.Chest].Z:F2} m before its shoulder, the hoof at {hoof.Z - body.Joints[Beast.Chest].Z:F2}");
                }
                // Behind, the hock is down beside the rump and the hoof ahead of it.
                foreach (int leg in new[] { Beast.HindL, Beast.HindR })
                {
                    Vector3 hip = bones[leg].Out(default), hock = bones[leg + 1].Out(default), hoof = bones[leg + 2].Out(default);
                    Require(hock.Y is > .025f and < .1f && hoof.Y is > .025f and < .08f && hoof.Z > hock.Z + .18f && hip.Z - hock.Z < .24f, $"a resting {kind} has a hock {hock.Y:F3} m up and {hip.Z - hock.Z:F2} m behind its hip, the hoof {hoof.Y:F3} m up and {hoof.Z - hock.Z:F2} m ahead of it");
                }
            }
            // A dog lies and sits on the ground there is: hocks and paws on it, tail along it, and its skin whole.
            foreach (float rise in new[] { -.3f, 0, .3f })
                foreach (var mood in new[] { new Mood { Rest = 1, Slope = rise }, new Mood { Rest = 1, Slope = rise, Side = .3f }, new Mood { Sit = 1, Slope = rise } })
                {
                    var body = AnimalBody.For(AnimalKind.Dog);
                    string who = $"a dog that {(mood.Sit > 0 ? "sits" : "lies")} on a slope of {rise} and {mood.Side} across";
                    var stand = AnimalMotion.Stand(0, mood);
                    AnimalMotion.Pose(AnimalKind.Dog, body.Joints, mood, bones);
                    float Over(Vector3 p) => p.Y - rise * p.Z - mood.Side * p.X;
                    foreach (int leg in mood.Sit > 0 ? new[] { Beast.HindL, Beast.HindR } : new[] { Beast.HindL, Beast.HindR, Beast.FrontL, Beast.FrontR })
                    {
                        Vector3 hock = Vector3.Transform(bones[leg + 1].Out(default), stand), paw = Vector3.Transform(bones[leg + 2].Out(default), stand);
                        Require(Over(hock) is > .02f and < .06f && Over(paw) is > .01f and < .04f && MathF.Abs(bones[leg + 1].At.X) < .14f && paw.Z > hock.Z + .1f, $"{who} has a hock at {hock} and a paw at {paw}");
                    }
                    body.Write(bones, default, stand, 1, sheet, 0);
                    var skin = body.Cuts[0].Corners.Select(c => Placed(c, sheet, 0)).ToArray();
                    float under = skin.Min(Over), torn = 0, all = 0;
                    Require(under > -.05f, $"{who} is {-under:F2} m deep in the ground");
                    // Skin that is pulled over itself shows its inside.
                    var faces = body.Cuts[0].Faces;
                    for (int f = 0; f < faces.Length; f += 3)
                    {
                        Vector3 At(int k) => skin[faces[f + k]];
                        Vector3 Rest(int k) => body.Cuts[0].Corners[faces[f + k]].At;
                        Vector3 Way(int k)
                        {
                            var c = body.Cuts[0].Corners[faces[f + k]];
                            var tip = c; tip.At += new Vector3((sbyte)c.Normal, (sbyte)(c.Normal >> 8), (sbyte)(c.Normal >> 16)) * (.002f / 127);
                            return Placed(tip, sheet, 0) - Placed(c, sheet, 0);
                        }
                        Vector3 now = Vector3.Cross(At(1) - At(0), At(2) - At(0)), then = Vector3.Cross(Rest(1) - Rest(0), Rest(2) - Rest(0)), hair = default, flat = Way(0) + Way(1) + Way(2);
                        for (int k = 0; k < 3; k++) { uint n = body.Cuts[0].Corners[faces[f + k]].Normal; hair += new Vector3((sbyte)n, (sbyte)(n >> 8), (sbyte)(n >> 16)); }
                        all += now.Length();
                        if (Vector3.Dot(now, flat) * Vector3.Dot(then, hair) < 0) torn += now.Length();
                    }
                    whole = MathF.Max(whole, torn / all);
                    Require(torn < .012f * all, $"{who} shows the inside of {torn / all:P1} of its skin");
                }
            // A bank that falls away under it, to the front, to a side or all about, leaves no end of it in the air.
            foreach (var kind in new[] { AnimalKind.Dog, AnimalKind.Sheep, AnimalKind.Goat })
                foreach (var (rise, across) in new[] { (.35f, 0f), (-.35f, 0f), (.1f, .5f), (0f, -.3f) })
                    foreach (bool sits in kind == AnimalKind.Dog ? new[] { false, true } : new[] { false })
                    {
                        float Land(Point p) => rise * p.Z + across * p.X - .5f * p.Squared;
                        var body = AnimalBody.For(kind);
                        var mood = new Mood { Rest = sits ? 0 : 1, Sit = sits ? 1 : 0 };
                        float y = AnimalHerd.Settle(Land, default, 0, 1, 1, 0, ref mood);
                        AnimalMotion.Pose(kind, body.Joints, mood, bones);
                        body.Write(bones, new Vector3(0, y, 0), AnimalMotion.Stand(0, mood), 1, sheet, 0);
                        var over = body.Cuts[0].Corners.Select(c => Placed(c, sheet, 0)).Select(p => (p.Z, Up: p.Y - Land(new Point(p.X, p.Z)))).ToArray();
                        float fore = over.Where(p => p.Z > .05f).Min(p => p.Up), hind = over.Where(p => p.Z < -.05f).Min(p => p.Up);
                        Require(fore is > -.11f and < .025f && hind is > -.11f and < .025f, $"a {kind} that {(sits ? "sits" : "lies")} on a mound, {rise} to the front and {across} across, is {fore:F3} m over it in front and {hind:F3} m behind");
                    }
            // Whoever lies down does so in one go: no joint jumps on the way.
            foreach (var kind in new[] { AnimalKind.Sheep, AnimalKind.Goat, AnimalKind.Dog })
            {
                var body = AnimalBody.For(kind);
                var was = new Vector3[body.Joints.Length];
                for (int k = 0; k <= 200; k++)
                {
                    AnimalMotion.Pose(kind, body.Joints, new Mood { Rest = k / 200f }, bones);
                    for (int i = 0; i < was.Length; i++)
                    {
                        var at = bones[i].Out(default);
                        Require(k == 0 || Vector3.Distance(at, was[i]) < .03f, $"joint {i} of a {kind} jumps {Vector3.Distance(at, was[i]):F2} m as it lies down");
                        was[i] = at;
                    }
                }
            }
            // Told to turn about at once, as the village does, it leads with the head and comes round no quicker than
            // so heavy an animal can. It gets there in good time and never swings past.
            foreach (float pace in new[] { 0f, .7f, 2.4f })
                foreach (float about in new[] { 1f, -2.6f })
                {
                    var herd = new AnimalHerd(7, _ => -1);
                    float was = 0, side = MathF.Sign(about);
                    for (int frame = 0; frame <= 150; frame++)
                    {
                        var pose = new[] { new ActorPose(64, ActorKind.Sheep, new PropPose(new Point(0, 4), -1, frame < 10 ? 0 : about), Point.Forward(about) * pace, default, slope: 0) };
                        var one = new AnimalSheet();
                        one.Open(default, ahead);
                        herd.Show(pose, pose, 1, 5 + frame / 60f, one);
                        one.Close();
                        float now = herd.Facing, step = MathF.IEEERemainder(now - was, 2 * MathF.PI) * side;
                        was = now;
                        Require(step > -.0001f && step * 60 < AnimalHerd.Turning(pace) + .01f, $"a sheep at {pace} m/s told to turn by {about} swings round at {step * 60:F2} radians a second");
                        Require(frame < 135 || MathF.Abs(MathF.IEEERemainder(now - about, 2 * MathF.PI)) < .04f, $"a sheep at {pace} m/s told to turn by {about} still looks {now:F2} after two seconds");
                    }
                }
            // Large animals close by never cost a small one its toes.
            var crowd = new AnimalSheet();
            crowd.Open(default, ahead);
            for (int i = 0; i < 5; i++) crowd.Put(new AnimalSight { Kind = AnimalKind.Sheep, At = new Vector3(i - 2, -1, 2.5f + .3f * i), Size = 1 });
            crowd.Put(new AnimalSight { Kind = AnimalKind.Hen, At = new Vector3(0, -1, 3.6f), Size = 1 });
            crowd.Close();
            Require(crowd.Used == 6 && crowd.Triangles <= AnimalSheet.Budget && crowd.Count[(int)AnimalKind.Sheep * AnimalSheet.Levels] > 0 && crowd.Count[(int)AnimalKind.Hen * AnimalSheet.Levels + 2] == 0,
                    $"a flock of {crowd.Triangles} triangles leaves the hen beside it with the least");
            Console.WriteLine($"{(int)AnimalKind.Count} bodies, {bytes / 1024} KB of meshes, feet hold to {slip:P2} of a step and sink {deep:P2} of a body, a dog lies down with {whole:P2} of its skin inside out");
        }

        // Tells the animals the hour and who is about. Nobody, unless asked.
        static void Tell(AnimalNews news, ulong tick, float clock, Vector3 eye, params (Presence Who, Point At, float Y, float Pace, bool Abroad)[] about)
        {
            news.Tick = tick; news.Seconds = tick / (double)Rules.Hz; news.Alpha = 1; news.Clock = clock; news.Eye = eye; news.Wind = new Point(5, -3); news.Rain = 0;
            news.Night = clock > .8f * Rules.Day ? 1 : 0;
            news.Clear();
            foreach (var (who, at, y, pace, abroad) in about) news.Add(who, at, y, pace, abroad);
        }

        // Fair or foul, a fish stays in the water: under every crest and trough, and off the bed.
        static void CheckShoals(AnimalField field, IIsland island)
        {
            var waters = Waters.For(island);
            var sheet = new AnimalSheet();
            float over = -9, bed = 9;
            foreach (var (at, _) in field.Places.Shoals)
            {
                var eye = new Vector3(at.X + 4, Harbor.Sea + 1.6f, at.Z);
                var view = Matrix4x4.CreateLookAt(eye, new Vector3(at.X, Harbor.Sea, at.Z), Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(2, 1.6f, .1f, 400);
                for (int k = 0; k < 90; k++)
                {
                    float rain = k % 2;
                    Tell(field.News, 40000 + (ulong)(k * 11), .4f * Rules.Day, eye);
                    field.News.Rain = rain; field.News.Wind = new Point(5, -3) * (1 + rain);
                    sheet.Open(eye, view); field.Show(null, null, default, sheet); sheet.Close();
                    for (int level = 0; level < AnimalSheet.Levels; level++)
                    {
                        int list = (int)AnimalKind.Fish * AnimalSheet.Levels + level;
                        var corners = AnimalBody.For(AnimalKind.Fish).Cuts[level].Corners;
                        for (int i = 0; i < sheet.Count[list]; i++)
                        {
                            // Its highest, lowest, foremost and hindmost corners speak for the rest.
                            // One in the mouth of a brook has water of its own.
                            var middle = Placed(corners[0], sheet.Texels, (int)sheet.Copies[list][i].X);
                            if (island.Sample(new Point(middle.X, middle.Z)).Water > Harbor.Sea + .06f) continue;
                            var body = corners.Select(c => Placed(c, sheet.Texels, (int)sheet.Copies[list][i].X)).ToArray();
                            foreach (var p in new[] { body.MaxBy(q => q.Y), body.MinBy(q => q.Y), body.MaxBy(q => q.X), body.MinBy(q => q.X), body.MaxBy(q => q.Z), body.MinBy(q => q.Z) })
                            {
                                var point = new Point(p.X, p.Z);
                                float moment = (float)field.News.Seconds;
                                over = MathF.Max(over, p.Y - waters.Sea(point, moment, rain) - WaterTiles.Chop(point, waters.Swell.At(point), field.News.Wind, moment));
                                bed = MathF.Min(bed, p.Y - island.Sample(point).Y);
                            }
                        }
                    }
                }
            }
            if (field.Places.Shoals.Count == 0) return;
            Require(over > -9, $"seed {island.Seed}: no shoal shows from beside it");
            Require(over < 0, $"seed {island.Seed}: a fish stands {over:F2} m out of the water");
            Require(bed > -.05f, $"seed {island.Seed}: a fish swims {-bed:F2} m deep in the sand");
            Console.WriteLine($"seed {island.Seed}: fish keep {-over * 100:F0} cm under the waves and {bed * 100:F0} cm off the bed");
        }

        static void CheckAnimalLives(IIsland island, IIsland again, int minutes)
        {
            var plan = RunPlan.For(island);
            var routes = WildlifeRoutes.For(island, default);
            var field = new AnimalField(island, plan, routes, null, null);
            var other = new AnimalField(again, RunPlan.For(again), WildlifeRoutes.For(again, default), null, null);
            var places = field.Places;
            var stones = Stones.For(island, plan);

            // The same island gives the same places.
            Require(places.Gulls.Select(p => p.At).SequenceEqual(other.Places.Gulls.Select(p => p.At)) && places.Crows.Select(p => p.At).SequenceEqual(other.Places.Crows.Select(p => p.At)) &&
                    places.Shore.SequenceEqual(other.Places.Shore) && places.Burrows.SequenceEqual(other.Places.Burrows) && places.Beat.SequenceEqual(other.Places.Beat) &&
                    places.Shoals.SequenceEqual(other.Places.Shoals) && places.Yards.SelectMany(y => y).SequenceEqual(other.Places.Yards.SelectMany(y => y)), "the same island settles its animals in two ways");
            Require(places.Gulls.Count >= 8 && field.Gulls.Count >= 2, $"seed {island.Seed} has no room for gulls");

            // Each has its living where such an animal has it.
            bool Walled(Point p, float pad) => island.Plots.Any(b => b.Walls.Contains(p, pad)) || island.FittedWalls().Any(b => b.Contains(p, pad));
            bool Dry(Point p) { var s = island.Sample(p); return s.Water <= s.Y + .001f && s.Y >= Harbor.Sea; }
            foreach (var p in places.Gulls)
            {
                Require(p.At.Y > Harbor.Sea + .1f, $"a gull sits under water at {p.At}");
                if (p.Ground) Require(Dry(p.Level) && !Walled(p.Level, .1f) && island.Sample(p.Level).Y < Harbor.Sea + 1.4f, $"a gull stands off the beach at {p.At}");
            }
            foreach (var p in places.Crows)
                Require(island.FittedWalls().Any(b => MathF.Abs(b.Top - p.At.Y) < .001f && b.Contains(p.Level)) && !island.FittedWalls().Any(b => b.Top > p.At.Y + .05f && b.Contains(p.Level, .2f)), $"a crow sits on nothing or in a wall at {p.At}");
            foreach (var p in places.Yards.SelectMany(y => y).Concat(places.Beat)) Require(Dry(p) && !Walled(p, .1f), $"a hen or the dog stands in a wall or in water at {p}");
            foreach (var (sand, water) in places.Burrows)
                Require(Dry(sand) && !Walled(sand, .1f) && island.Sample(water).Y < Harbor.Sea - .3f && sand.Distance(water) < 12, $"a crab lives at {sand} with no way down to the sea");
            foreach (var (at, radius) in places.Shoals)
                for (int k = 0; k < 24; k++) Require(island.Sample(at + Point.Forward(k * MathF.PI / 12) * radius).Y < Harbor.Sea - .38f, $"a shoal at {at} runs aground");
            CheckPierSeats(places);
            CheckShoals(field, island);
            foreach (var range in routes.Ranges)
                if (range.HomeStatus == TrailEnd.Resource && AnimalWild.Knows(range.Species, out var kind) && kind == AnimalKind.Goat)
                    Require(range.Food[0].Support == WildSupport.Ground, "a goat grazes on something other than the ground");

            // Wherever flowers can stand there is a butterfly or two along the road.
            if (places.Fate.Snow < .5f)
            {
                int butterflies = 0;
                for (int k = 1; k < 10; k++)
                {
                    var on = island.Road[island.Road.Count * k / 10];
                    field.News.Eye = new Vector3(on.X, island.Sample(on).Y + 1.6f, on.Z); field.Settle();
                    int here = field.Swarms.Butterflies;
                    Require(here <= 40, $"{here} butterflies at {on}");
                    butterflies += here;
                }
                Require(butterflies >= 9 * places.Plenty, $"{butterflies} butterflies along the whole road");
            }

            // Undisturbed. A late guest finds them where the first one left them.
            var news = field.News;
            var eye = new Vector3(island.Port.Center.X, island.Sample(island.Port.Center).Y + 1.6f, island.Port.Center.Z);
            var sheet = new AnimalSheet();
            var view = Matrix4x4.CreateLookAtLeftHanded(eye, eye + new Vector3(0, 0, 1), Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfViewLeftHanded(1.05f, 1.6f, .08f, 6000);
            ulong from = 40 * Rules.Hz, until = from + (ulong)(minutes * 60 * Rules.Hz);
            int raised = 0, barks = 0, flying = 0, most = 0, looks = 0;
            foreach (var f in new[] { field, other })
                for (ulong tick = f == field ? from : until - 60 * Rules.Hz; tick < until; tick++)
                {
                    float clock = .3f * Rules.Day + tick;
                    Tell(f.News, tick, clock, eye);
                    f.Step();
                    raised += f.Gulls.Raised + f.Crows.Raised;
                    if (f.Yard.Barks) barks++;
                    if (tick % 15 != 0) continue;
                    looks++;
                    for (int i = 0; i < f.Yard.Hens; i++) Require(Dry(f.Yard.HenAt(i)) && !Walled(f.Yard.HenAt(i), .05f), $"a hen walked into a wall or a puddle at {f.Yard.HenAt(i)}");
                    for (int i = 0; i < f.Yard.Crabs; i++) { var (at, _) = f.Yard.CrabAt(i); Require(!Walled(at, .02f) && island.Sample(at).Y < Harbor.Sea + 1.4f, $"a crab strayed to {at}"); }
                    if (f.Yard.Dog) Require(!Walled(f.Yard.DogAt, .1f) && Dry(f.Yard.DogAt), $"the dog walked into a wall or water at {f.Yard.DogAt}");
                    foreach (var flock in new[] { f.Gulls, f.Crows })
                        for (int i = 0; i < flock.Count; i++)
                        {
                            var at = flock.At(i, f.News, out float air);
                            if (air > .5f) flying++;
                            Above(island, flock.Kind, at);
                        }
                    sheet.Open(eye, view); f.Show(null, null, default, sheet); sheet.Close();
                    most = Math.Max(most, sheet.Triangles);
                    Require(sheet.Triangles <= AnimalSheet.Budget && sheet.Used <= AnimalSheet.Rows, "over the budget for a view");
                }
            Require(raised == 0 && barks == 0, "somebody took fright at nobody");
            Require(flying > 0, "no bird flew");
            for (int i = 0; i < field.Gulls.Count; i++) Require(field.Gulls.At(i, news, out _) == other.Gulls.At(i, other.News, out _), "a late guest sees another flock");
            for (int i = 0; i < field.Crows.Count; i++) Require(field.Crows.At(i, news, out _) == other.Crows.At(i, other.News, out _), "a late guest sees other crows");

            CheckAnimalAlarm(field, island, until, eye);
            float quickest = CheckAnimalNight(island, field, new AnimalField(island, plan, routes, null, null), other, until + 30000, eye);

            // Nothing is set aside while the game runs.
            for (int k = 0; k < 400; k++) Watch(k);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 400; k < 1000; k++) Watch(k);
            long spent = GC.GetAllocatedBytesForCurrentThread() - before;
            void Watch(int k)
            {
                news.Tick = until + 9000 + (ulong)k; news.Seconds = news.Tick / (double)Rules.Hz; news.Clear(); news.Add(Presence.Crew, new Point(eye.X, eye.Z), eye.Y - 1.6f, 1);
                field.Step(); sheet.Open(eye, view); field.Show(null, null, default, sheet); sheet.Close();
            }
            Require(spent == 0, $"{spent / 600f:F0} bytes a frame go to waste");
            Console.WriteLine($"seed {island.Seed} {plan.Theme}: {field.Gulls.Count} gulls, {field.Crows.Count} crows, {field.Yard.Hens} hens, {(field.Yard.Dog ? "a dog" : "no dog")}, {field.Yard.Crabs} crabs, {places.Shoals.Count} shoals, {field.Wild} ranges; {CheckAnimalFlood(island, eye)}; " +
                              $"{minutes} minutes in peace over {looks} looks, at most {most} triangles from the town, nothing allocated; to bed and out again at no more than {quickest:F1} m/s");
        }

        // A flood on the road draws herons and frogs, on whichever run has one.
        static string CheckAnimalFlood(IIsland island, Vector3 eye)
        {
            for (uint run = 0; run < 40; run++)
            {
                var plan = RunPlan.For(island, run);
                if (plan.Pools.Count == 0 || plan.Card.Cold) continue;
                var field = new AnimalField(island, plan, null, null, null);
                // A pool ends at its radius, however low the ground beside it lies.
                float Deep(Point p) => plan.Pools.Max(pool => pool.At.Distance(p) <= pool.Radius ? pool.Y - island.Sample(p).Y : -1);
                Require(field.Places.Waders.Count > 0 && field.Places.Banks.Count > 0, $"run {run} is flooded in {plan.Pools.Count} places, with {field.Places.Waders.Count} for herons and {field.Places.Banks.Count} for frogs");
                foreach (var p in field.Places.Waders) Require(Deep(p.Level) is > .035f and < .41f, $"a heron stands {Deep(p.Level):F2} m deep at {p.At}");
                foreach (var (bank, water) in field.Places.Banks) Require(Deep(bank) < 0 && Deep(water) > .07f, $"a frog at {bank} has no water to jump into");
                ulong now = 40 * Rules.Hz;
                for (int i = 0; i < field.Yard.Frogs; i++)
                {
                    var at = field.Places.Banks[i].Bank;
                    for (int k = 0; k < 6 * Rules.Hz; k++) { Tell(field.News, now++, .3f * Rules.Day, eye, (Presence.Crew, at, island.Sample(at).Y, 1, false)); field.Step(); }
                    Require(field.Yard.FrogAt(i).Down, "a frog stayed to be stepped on");
                }
                return $"{plan.Pools.Count} pools on run {run} with {field.Herons.Count} herons and {field.Yard.Frogs} frogs";
            }
            return "no flood in forty runs";
        }

        static void Above(IIsland island, AnimalKind kind, Vector3 at)
        {
            float ground = MathF.Max(Harbor.Sea, island.Sample(new Point(at.X, at.Z)).Y);
            Require(at.Y > ground - .06f, $"{kind} flew {ground - at.Y:F1} m into the ground at {at}");
        }

        // At dusk each goes to its own place and stays there, so a crow in the air by night means something.
        // Whoever joins then finds them asleep, and by day all are back where the clock has them.
        static float CheckAnimalNight(IIsland island, AnimalField field, AnimalField guest, AnimalField early, ulong tick, Vector3 eye)
        {
            ulong now = tick;
            float quickest = 0;
            string who = "";
            var last = new Dictionary<(AnimalKind, int), Vector3>();
            void Pass(int seconds, float day, AnimalField also, Action look)
            {
                for (int k = 0; k < seconds * Rules.Hz; k++, now++)
                {
                    Tell(field.News, now, day * Rules.Day, eye); field.Step();
                    if (also != null) { Tell(also.News, now, day * Rules.Day, eye + new Vector3(80, 0, 0)); also.Step(); }
                    foreach (var flock in new[] { field.Gulls, field.Crows })
                    {
                        Require(flock.Raised == 0 && flock.Called == 0, $"a {flock.Kind} took fright at the dark");
                        for (int i = 0; i < flock.Count; i++)
                        {
                            var at = flock.At(i, field.News, out _);
                            Above(island, flock.Kind, at);
                            if (last.TryGetValue((flock.Kind, i), out var was) && Vector3.Distance(at, was) * Rules.Hz is float pace && pace > quickest) { quickest = pace; who = $"{flock.Kind} {i} at {at}, day {day}, after {(now - tick) / (float)Rules.Hz:F1} s"; }
                            last[(flock.Kind, i)] = at;
                        }
                    }
                    look?.Invoke();
                }
            }
            Pass(70, .3f, null, null);
            Pass(130, .9f, null, null);
            for (int i = 0; i < field.Yard.Hens; i++)
            {
                var door = field.Places.Nests[i];
                Require(field.Yard.HenAt(i).Distance(door) < .06f && field.Yard.HenRest(i) > .99f,
                        $"hen {i} did not settle at her nest");
            }
            Pass(200, .9f, guest, () =>
            {
                foreach (var (here, there) in new[] { (field.Gulls, guest.Gulls), (field.Crows, guest.Crows) })
                    for (int i = 0; i < here.Count; i++) Require(here.At(i, field.News, out float air) == there.At(i, guest.News, out _) && air == 0, $"a {here.Kind} is up at night with nobody about, or a late guest sees it elsewhere");
            });
            for (int i = 0; i < field.Yard.Hens; i++)
                Require(field.Yard.HenAt(i).Distance(guest.Yard.HenAt(i)) < .06f && guest.Yard.HenRest(i) > .99f,
                        $"late guest found hen {i} away from her nest");
            Require(field.Places.Nests.Distinct().Count() == field.Places.Nests.Count, "two hens share a nest");
            Pass(420, .3f, early, null);
            foreach (var (here, there) in new[] { (field.Gulls, early.Gulls), (field.Crows, early.Crows) })
                for (int i = 0; i < here.Count; i++) Require(here.At(i, field.News, out _) == there.At(i, early.News, out _), $"a {here.Kind} is not back at its day's work after seven minutes");
            for (int i = 0; i < field.Yard.Hens; i++) Require(field.Yard.HenRest(i) < .01f, $"hen {i} stays in all day");
            Require(quickest < 24, $"a bird is moved at {quickest:F0} m/s: {who}");
            return quickest;
        }

        // They mind what is there, and only that.
        static void CheckAnimalAlarm(AnimalField field, IIsland island, ulong tick, Vector3 eye)
        {
            var news = field.News;
            ulong now = tick;
            int Raised(Flock flock, int seconds, params (Presence, Point, float, float, bool)[] about)
            {
                int most = 0;
                for (int k = 0; k < seconds * Rules.Hz; k++)
                {
                    Tell(news, now++, .3f * Rules.Day, eye, about); field.Step(); most = Math.Max(most, flock.Raised);
                    for (int i = 0; i < flock.Count; i++) Above(island, flock.Kind, flock.At(i, news, out _));
                }
                return most;
            }
            if (field.Crows.Count > 0)
            {
                // Where one of them is sitting for a while yet.
                Vector3 seat = default;
                for (int tries = 0; tries < 200 && seat == default; tries++)
                {
                    Raised(field.Crows, 1);
                    for (int i = 0; i < field.Crows.Count && seat == default; i++)
                    {
                        var at = field.Crows.At(i, news, out float air);
                        if (air == 0 && field.Crows.Sits(i, news, 8)) seat = at;
                    }
                }
                Require(seat != default, "no crow ever sits");
                var under = new Point(seat.X, seat.Z);
                float foot = seat.Y - 4;
                Require(Raised(field.Crows, 2, (Presence.Foe, under + new Point(60, 0), foot, 1, false)) == 0, "crows rose for a foe sixty metres off");
                Require(Raised(field.Crows, 2, (Presence.Crew, under + new Point(4, 0), foot, 1.2f, false)) == 0, "crows rose for somebody walking quietly by");
                Require(Raised(field.Crows, 2, (Presence.Foe, under + new Point(1.5f, 0), foot, 1, false)) > 0, "a foe walked beneath a crow and it sat still");
                Require(field.Crows.Called >= 0 && news.Hush(seat) == 1, "it was not quiet beside a foe");
                Raised(field.Crows, 90);
                Require(field.Crows.Raised == 0, "the crows never came down again");
            }
            Require(news.Hush(eye) == 0, "quiet with no foe about");
            // A foe that is dead, sunk or stone is not there.
            var run = new RunState(field.Places.Plan) { FoeCount = 3 };
            run.Foes[0] = new Foe { Kind = FoeKind.Hound, State = FoeState.Dead, At = new Point(eye.X, eye.Z), Y = eye.Y };
            run.Foes[1] = new Foe { Kind = FoeKind.Hound, State = FoeState.Sunk, At = new Point(eye.X, eye.Z), Y = eye.Y };
            run.Foes[2] = new Foe { Kind = FoeKind.Hound, State = FoeState.Rest, At = new Point(eye.X + 3, eye.Z), Y = eye.Y };
            news.Clear(); news.Add(run, field.Places.Maze);
            Require(news.Count == 1 && news.Abroad[0] && news.Hush(eye) == 1, "the animals heed the dead or miss the living");
            if (field.Yard.Dog)
            {
                int Barks(Presence who, Point at, bool abroad)
                {
                    int heard = 0;
                    for (int k = 0; k < 10 * Rules.Hz; k++) { Tell(news, now++, .9f * Rules.Day, eye, (who, at, 2, 1, abroad)); field.Step(); if (field.Yard.Barks) heard++; }
                    return heard;
                }
                var dog = field.Yard.DogAt;
                int near = Barks(Presence.Foe, dog + new Point(20, 0), true), within = Barks(Presence.Foe, dog + new Point(20, 0), false), far = Barks(Presence.Foe, dog + new Point(Yard.Watch + 40, 0), true), crew = Barks(Presence.Crew, dog + new Point(6, 0), false);
                Require(near >= 6 && within == 0 && far == 0 && crew == 0, $"the dog barked {near} times at a foe in the open, {within} at one in the maze, {far} at one far away and {crew} at the crew");
            }
            if (field.Yard.Crabs > 0)
            {
                var (at, _) = field.Yard.CrabAt(0);
                for (int k = 0; k < 9 * Rules.Hz; k++) { Tell(news, now++, .3f * Rules.Day, eye, (Presence.Crew, at + new Point(.5f, .5f), Harbor.Sea, 1, false)); field.Step(); }
                Require(field.Yard.CrabAt(0).Down, "a crab stayed to be stepped on");
            }
        }
    }
}

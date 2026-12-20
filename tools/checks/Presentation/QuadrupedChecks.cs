using System;
using Labyrinth.Art;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // Observe the exposed surface without querying the rig's bones.
        // A cornea wholly hidden by the muzzle fails even with valid tags.
        static void CheckWildEye(WildBody body, AnimalSkin.Frame[] frame, int side)
        {
            V view = V.Normalize(new V(side * .812f, .049f, .621f));
            int peak = -1;
            float nearest = float.NegativeInfinity;
            for (int i = 0; i < frame.Length; ++i)
            {
                if (body.Coat[i].Surface.Z != -2 || frame[i].At.X * side <= 0) continue;
                float depth = V.Dot(frame[i].At, view);
                if (depth <= nearest) continue;
                nearest = depth;
                peak = i;
            }
            Require(peak >= 0, "missing a mammal eye");
            V eye = frame[peak].At;
            for (int i = 0; i < body.Indices.Length; i += 3)
            {
                int start = body.Indices[i];
                if (body.Coat[start].Surface.Z == -2) continue;
                V a = frame[start].At;
                V e = frame[body.Indices[i + 1]].At - a;
                V f = frame[body.Indices[i + 2]].At - a;
                V h = V.Cross(view, f);
                float det = V.Dot(e, h);
                if (Abs(det) < 1e-13f) continue;
                float u = V.Dot(eye - a, h) / det;
                if (u < 0 || u > 1) continue;
                V q = V.Cross(eye - a, e);
                float v = V.Dot(view, q) / det;
                if (v < 0 || v + u > 1) continue;
                Require(V.Dot(f, q) / det <= 0, $"hidden eye on {body.Species.Name}");
            }
        }

        // Compare the same upper and lower corneal points. A small nod
        // or turn should preserve the opening between blinks.
        static void CheckBlink(WildBody body, in WildPose rest, AnimalSkin.Frame[] frame)
        {
            int lo = -1, hi = -1;
            body.Pose(rest, 0, 0, frame);
            for (int i = 0; i < frame.Length; ++i)
            {
                if (body.Coat[i].Surface.Z != -2 || frame[i].At.X < 0) continue;
                if (lo < 0 || frame[i].At.Y < frame[lo].At.Y) lo = i;
                if (hi < 0 || frame[i].At.Y > frame[hi].At.Y) hi = i;
            }
            Require(lo >= 0 && hi >= 0, "missing eyelid");
            float open = frame[hi].At.Y - frame[lo].At.Y;
            float min = open, last = open;
            for (int i = 1; i <= 90; ++i)
            {
                body.Pose(rest, i / 30f, 0, frame);
                last = frame[hi].At.Y - frame[lo].At.Y;
                Require(last > 0, "inverted eyelids");
                min = Min(min, last);
            }
            Require(open > .012f * body.Species.Length && min < .15f * open && last > .9f * open,
                $"incomplete blink for {body.Species.Name} ({open}/{min}/{last})");
        }

        static void CheckQuadruped(WildBody body, bool near)
        {
            var species = body.Species;
            if (!(species.Form is Creature.Deer or Creature.Goat or Creature.Boar or Creature.Hare or
                  Creature.Rodent or Creature.Cat or Creature.Fox or Creature.Wolf or Creature.Otter or
                  Creature.Weasel)) return;
            var before = new AnimalSkin.Frame[body.Coat.Length];
            var frame = new AnimalSkin.Frame[body.Coat.Length];
            var forward = new Point(0, 1);
            float scale = species.Length;
            var rest = new WildPose(default, 0, forward, 0, 0, 0, WildAction.Rest, WildSupport.Ground, 0);
            body.Pose(rest, 0, 0, before);
            CheckWildEye(body, before, -1);
            CheckWildEye(body, before, 1);
            if (near) CheckBlink(body, rest, frame);
            CheckBankPose(body, before, frame);
            // One contact per quadrant, so a single planted leg cannot
            // hide errors in the other three or a gap below a distant hoof.
            int[] toes = { -1, -1, -1, -1 };
            for (int i = 0; i < before.Length; ++i)
            {
                V p = before[i].At;
                if (Abs(p.Y) > .0001f * scale) continue;
                toes[(p.X > 0 ? 1 : 0) + (p.Z > 0 ? 2 : 0)] = i;
            }
            foreach (int i in toes) Require(i >= 0, "missing a foot contact");
            // Travel is distance in space, even on a bank. Keep the
            // loaded paw fixed in the world on both ascent and descent.
            foreach (float slope in new[] { 0, .327f, -.261f })
            {
                int[] planted = new int[4];
                int[] contacts = new int[4];
                var last = new V[4];
                float pace = species.Form == Creature.Rodent ? .86f : 1.44f;
                for (int t = 0; t <= 108; ++t)
                {
                    float travel = scale * t * .01f;
                    float at = travel / Sqrt(1 + slope * slope);
                    body.Pose(new WildPose(new Point(0, at), slope * at, forward, slope, pace, travel,
                        WildAction.Outward, WildSupport.Ground, 0), travel / pace, 0, frame);
                    for (int j = 0; j < toes.Length; ++j)
                    {
                        V p = frame[toes[j]].At;
                        float height = (p.Y - slope * p.Z) / scale;
                        Require(height > -.00001f, "foot below the trail");
                        if (height > .000001f) last[j] = new V(float.NaN);
                        else
                        {
                            if (t == 0 || float.IsNaN(last[j].Z)) ++contacts[j];
                            else
                            {
                                Require(V.Distance(p, last[j]) < .0001f * scale, "sliding loaded foot");
                                ++planted[j];
                            }
                            last[j] = p;
                        }
                    }
                }
                foreach (int n in planted) Require(n > 6, $"foot never took weight for {species.Name} ({n})");
                if (species.Form == Creature.Rodent)
                    foreach (int n in contacts) Require(n == 1 || n == 2, "mouse did not gallop");
            }
            foreach (var support in new[] { WildSupport.Ground, WildSupport.Water })
            {
                bool afloat = support == WildSupport.Water;
                if (afloat && species.Form != Creature.Otter) continue;
                float slope = afloat ? 0 : -.186f;
                float contact = 1, rise = 0;
                for (int t = 0; t < 68; ++t)
                {
                    body.Pose(new WildPose(default, 0, forward, slope, 0, 0, WildAction.Drink, support,
                        Min(1, t / 16f)), t / 30f, 0, frame);
                    float nose = 1;
                    for (int i = 0; i < frame.Length; ++i)
                    {
                        V p = frame[i].At;
                        float height = (p.Y - slope * p.Z) / scale;
                        if (!afloat) Require(height > -.0005f, "a drink crossed the support");
                        if (before[i].At.Z > .417f * scale) nose = Min(nose, height);
                    }
                    if (t >= 16)
                    {
                        contact = Min(contact, nose);
                        rise = Max(rise, nose);
                    }
                }
                Require(Abs(contact) < .004f && rise > .009f,
                    $"drink missed {support} for {species.Name} by {contact} lengths, raised to {rise}");
                body.Pose(new WildPose(default, 0, forward, slope, 0, 0,
                    WildAction.Search, support, 1), 1, 0, frame);
                for (int i = 0; i < frame.Length; ++i)
                    if (before[i].At.Z > .417f * scale)
                        Require(frame[i].At.Y - slope * frame[i].At.Z > .013f * scale, "drank at a blocked stop");
            }
        }
    }
}

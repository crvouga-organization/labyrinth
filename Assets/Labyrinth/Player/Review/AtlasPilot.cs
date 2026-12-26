#if !UNITY_5_3_OR_NEWER || (LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR)
using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Player
{
    // An observation of an already fitted district. Never called by the survey,
    // room, ordinary build, seated camera or input mapper.
    internal sealed class AtlasPilot
    {
        internal const int Duration = 32;
        const int Rate = 24, Last = Duration * Rate;
        const float Climb = 1.25f;
        readonly float[] lift = new float[Last + 1];
        readonly Subject first, second;
        readonly Point landing;
        readonly float bearing, sweep;
        internal readonly int Chapter;

        internal readonly struct Sight
        {
            internal readonly Point Eye, Target;
            internal readonly float Height, Level, Yaw, Pitch;
            internal Sight(Point eye, float y, Point target, float level)
            {
                Eye = eye; Height = y; Target = target; Level = level;
                Point view = target - eye;
                Yaw = view.Yaw;
                Pitch = Atan2(level - y, view.Length);
            }
        }

        readonly struct Subject
        {
            internal readonly Point At;
            internal readonly float Level, Range, Rise;
            internal Subject(Point at, float level, float range, float rise)
            {
                At = at; Level = level; Range = range; Rise = rise;
            }
        }

        // Conservative upper surface of the actual triangles before upload.
        // The 160 m window is discarded as soon as the curve is fitted.
        internal sealed class Clearance
        {
            const int Side = 320;
            readonly Point origin;
            readonly float[] top = new float[Side * Side];
            bool launchRead;
            internal Clearance(Point middle)
            {
                origin = middle - new Point(Side * .25f, Side * .25f);
                for (int i = 0; i < top.Length; i++) top[i] = Harbor.Sea;
            }

            internal void Cover(Point low, Point high, float y)
            {
                int west = Math.Max(0, (int)Floor(2 * (low.X - origin.X)));
                int east = Math.Min(Side - 1, (int)Floor(2 * (high.X - origin.X)));
                int south = Math.Max(0, (int)Floor(2 * (low.Z - origin.Z)));
                int north = Math.Min(Side - 1, (int)Floor(2 * (high.Z - origin.Z)));
                for (int j = south; j <= north; j++)
                for (int i = j * Side + west; i <= j * Side + east; i++) top[i] = Max(top[i], y);
            }

            internal void Read(Chunk mesh, Harbor harbor, WheelMount wheel)
            {
                var v = mesh.Vertices;
                // The davits lower the boat off the side. Their meshes
                // are local to separate pivots, including the moving oars.
                // Cover the ship hardware and the surveyed swept channel
                // once even when the art is split into several batches.
                if (mesh.Davit != TenderPart.None)
                {
                    if (launchRead) return;
                    launchRead = true;
                    const float roll = .46f; // raised oar edges and gunwale trim
                    var rig = harbor.Ship + Tender.FallLine;
                    var gear = new Point(Abs(Tender.Offset - Tender.Foot) + .72f, Tender.HalfLength + roll);
                    Cover(rig - gear, rig + gear, Harbor.Deck + Tender.Strand + .36f);
                    foreach (var strip in Fairway.Strips)
                    {
                        Point bow = harbor.Toe + new Point(strip.Across, strip.Along);
                        var pad = new Point(strip.Half + roll, roll);
                        Cover(bow - pad - new Point(0, strip.Length), bow + pad, Harbor.Deck + Tender.Strand);
                    }
                    return;
                }
                // Older launches translated on a straight cable.
                if (mesh.Group == 1)
                {
                    float x = 0, z = 0, height = Harbor.Sea;
                    foreach (var p in v)
                    {
                        x = Max(x, Abs(p.X)); z = Max(z, Abs(p.Z));
                        height = Max(height, p.Y);
                    }
                    var size = new Point(x, z);
                    Cover(harbor.Boat(0) - size, harbor.Berth + size, height);
                    return;
                }
                // Measure the entire shaft and the radial sweep of the
                // paddles in the same world frame as the rendering pivot.
                if (mesh.Group == 3)
                {
                    float span = 0, radius = 0;
                    foreach (var p in v)
                    {
                        var delta = new Point(p.X, p.Z) - wheel.Center;
                        span = Max(span, Abs(delta.Dot(wheel.Axis)));
                        float y = p.Y - wheel.Axle, z = delta.Dot(wheel.Axis.Right);
                        radius = Max(radius, Sqrt(y * y + z * z));
                    }
                    var axis = new Point(Abs(wheel.Axis.X), Abs(wheel.Axis.Z));
                    var size = axis * span + new Point(axis.Z, axis.X) * radius;
                    Cover(wheel.Center - size, wheel.Center + size, wheel.Axle + radius);
                    return;
                }
                var indices = mesh.Indices;
                float maxX = origin.X + Side * .5f, maxZ = origin.Z + Side * .5f;
                for (int k = 0; k < indices.Length; k += 3)
                {
                    ref readonly var a = ref v[indices[k]];
                    ref readonly var b = ref v[indices[k + 1]];
                    ref readonly var c = ref v[indices[k + 2]];
                    float x = Min(a.X, Min(b.X, c.X)), xx = Max(a.X, Max(b.X, c.X));
                    if (xx < origin.X || x > maxX) continue;
                    float z = Min(a.Z, Min(b.Z, c.Z)), zz = Max(a.Z, Max(b.Z, c.Z));
                    if (zz < origin.Z || z > maxZ) continue;
                    Cover(new Point(x,z), new Point(xx,zz), Max(a.Y, Max(b.Y, c.Y)));
                }
            }

            internal float At(Point p, bool pad = true)
            {
                int x = (int)Floor(2 * (p.X - origin.X)), z = (int)Floor(2 * (p.Z - origin.Z));
                if (x < 1 || z < 1 || x >= Side - 1 || z >= Side - 1) return float.PositiveInfinity;
                int index = z * Side + x;
                float level = top[index];
                if (pad)
                    for (int j = index - Side; j <= index + Side; j += Side)
                        level = Max(level, Max(top[j], Max(top[j - 1], top[j + 1])));
                return level;
            }
        }

        internal AtlasPilot(int chapter, IIsland island, WildlifeRoutes wildlife, IReadOnlyList<Chunk> chunks,
                            Action<Clearance> inspect = null)
        {
            if (!(island is ILayeredIsland { Atlas: { } atlas }))
                throw new InvalidOperationException("Flight needs a layered chart.");
            Chapter = chapter;
            landing = island.Port.Landing;
            Point outward;
            (first, second, outward) = Subjects(chapter, island, atlas, wildlife);
            var surface = new Clearance((first.At + second.At) * .5f);
            var harbor = island.Port.Harbor;
            var wheel = District.Wheel(island);
            for (int i = 0; i < chunks.Count; i++) surface.Read(chunks[i], harbor, wheel);
            void Leaf(Portal portal, GateSize size)
            {
                float x = Abs(portal.Outward.X), z = Abs(portal.Outward.Z);
                var gate = new Point(x * size.HalfDepth + z * portal.HalfWidth,
                                     z * size.HalfDepth + x * portal.HalfWidth);
                // Allow the whole leaf to rise clear of the opening.
                surface.Cover(portal.Center - gate, portal.Center + gate, portal.Base + 2 * size.Height);
            }
            Leaf(island.Works.Entrance, GateSize.Outer);
            Leaf(island.Works.Lock, GateSize.Grille);
            Leaf(island.Works.Shortcut, GateSize.Grille);
            Leaf(island.Works.Sluice, GateSize.Sluice);
            inspect?.Invoke(surface);

            float best = float.PositiveInfinity;
            // Walk the arc in both directions. A clear eye beside a crown
            // may be forced high if the departure passes through branches.
            bool underCover = chapter == 2 || chapter == 3 || chapter == 5;
            for (int pass = 0; pass < (underCover ? 2 : 1); pass++)
            for (int i = -8; i < 8; i++)
            {
                float yaw = outward.Yaw + i * (PI / 8);
                float arc = chapter == 4 ? 1.1f : pass == 0 ? 1.8f : -1.8f;
                float score = Score(yaw, arc, surface) + i * i * (chapter == 4 || chapter == 6 ? 3f : .15f);
                if (score < best) { best = score; bearing = yaw; sweep = arc; }
            }
            if (!Rules.Finite(best)) throw new InvalidOperationException("Flight outside the measured district.");
            Fit(surface);
        }

        static (Subject, Subject, Point) Subjects(int chapter, IIsland island, IslandAtlas atlas, WildlifeRoutes routes)
        {
            // Prefer the edge of a stand. A real refuge or stem under several
            // overlapping crowns can require an almost vertical close view.
            float Crowding(Point at)
            {
                float cover = 0;
                var stems = island.Trees;
                for (int i = 0; i < stems.Count; i++)
                {
                    var tree = stems[i];
                    float distance = (tree.At - at).Squared;
                    if (distance < 400 && distance > 0)
                        cover += Max(0, 7 + .32f * tree.Height - Sqrt(distance));
                }
                return cover;
            }

            float best = float.NegativeInfinity;
            switch (chapter)
            {
                case 1:
                    RockProfile rock = default;
                    foreach (var r in IslandRelief.For(island).Rocks)
                    {
                        var soil = island.Sample(r.Center);
                        float score = r.Top - Max(soil.Y, soil.Water) + r.Width - .055f * Abs(soil.Y - Harbor.Sea);
                        if (score > best) { best = score; rock = r; }
                    }
                    if (rock.Height <= 0) break;
                    Point down = rock.Axis;
                    float lowest = float.PositiveInfinity;
                    for (int i = 0; i < 16; i++)
                    {
                        Point ray = Point.Forward(i * PI / 8);
                        float height = island.Sample(rock.Center + ray * 24).Y;
                        if (height < lowest) { lowest = height; down = ray; }
                    }
                    return (new Subject(rock.Center, rock.Top, 8 + rock.Radius, 3),
                            new Subject(rock.Center, rock.Top - .32f * rock.Height, 2.6f + rock.Radius, .85f), down);
                case 2:
                    Stem trunk = default;
                    foreach (var t in island.Trees)
                    {
                        int cell = SurveyGrid.Index(island.Frame.ToGeographic(t.At));
                        if (cell < 0) continue;
                        var plants = atlas.Regrowth[cell];
                        float score = plants.Cover + plants.Nectar + plants.Litter * .4f - 8 * Abs(t.Height - 12);
                        if (score <= best) continue;
                        score -= 7 * Crowding(t.At);
                        if (score > best) { best = score; trunk = t; }
                    }
                    if (trunk.Height <= 0) break;
                    float ground = island.Sample(trunk.At).Y;
                    return (new Subject(trunk.At, ground + .68f * trunk.Height, 5 + .32f * trunk.Height, 1.3f),
                            new Subject(trunk.At, ground + 1.25f, Max(4.6f, .47f * trunk.Height), .65f), island.Frame.North);
                case 3:
                    WildRange range = null;
                    foreach (var r in routes.Ranges)
                    {
                        if (r.HomeStatus != TrailEnd.Resource || r.Flying || r.Species.Form == Creature.Fish) continue;
                        // Count time with an active body in the close view.
                        // Once a visitor fills the frame, longer attendance
                        // matters more than a still larger passing animal.
                        float score = 0, size = Min(.65f, r.Species.Length);
                        for (int tick = 16 * Rules.Hz; tick <= 42 * Rules.Hz; tick += 2 * Rules.Hz)
                        {
                            float visible = 0;
                            for (int j = 0; j < r.Slots; j++)
                            {
                                if (!r.ObserveSlot(tick, j, out _, out var p)) continue;
                                float activity = p.Action == WildAction.Rest ? .06f : p.Speed > .05f ? 1 : .5f;
                                if (p.Support == WildSupport.Water) activity *= .15f;
                                float away = (p.At - r.Food[0].At).Squared;
                                visible = Max(visible, activity * Max(0, 1 - away / 25));
                            }
                            score += visible * size * size;
                        }
                        if (score <= best) continue;
                        score /= 1 + .32f * Crowding(r.Food[0].At);
                        if (score > best) { best = score; range = r; }
                    }
                    if (range == null || best <= 0) break;
                    var den = range.Food[0];
                    var step = range.Food.Count > 1 ? range.Food[1] : den;
                    Point trail = step.Along > 0 ? (step.At - den.At).Unit : range.Facing;
                    float part = step.Along > 2.5f ? 2.5f / step.Along : 1;
                    Point approach = den.At + (step.At - den.At) * part;
                    float approachHeight = den.Y + (step.Y - den.Y) * part;
                    return (new Subject(den.At, den.Y + .55f, 7, 2.9f),
                            new Subject(approach, approachHeight + .43f, 3.8f, 1.1f), (trail.Right - trail * .7f).Unit);
                case 4:
                    var portal = island.Works.Entrance;
                    return (new Subject(portal.Center, portal.Base + GateSize.Outer.Height, 12, 3.3f),
                            new Subject(portal.Center, portal.Base + 2.2f, 6.8f, .35f), portal.Outward);
                case 5:
                    SiteRecord scar = default;
                    foreach (var s in atlas.Ruins.Sites)
                    {
                        if (s.Kind != Feature.Ruin) continue;
                        var wear = atlas.Ruins[s.Cell];
                        float score = wear.Fracture + wear.Roots + wear.Damp - Abs(s.Height - 6) * 7;
                        if (score > best) { best = score; scar = s; }
                    }
                    if (scar.Kind == Feature.None) break;
                    Point face = island.Frame.ToWorld(scar.At);
                    Point normal = (island.Frame.North.Right * scar.Direction.X + island.Frame.North * scar.Direction.Z).Right;
                    return (new Subject(face, scar.Y + scar.Height - .4f, 8, 3.4f),
                            new Subject(face, scar.Y + Min(1.6f, scar.Height * .5f), 4.4f, .9f), normal);
                case 6:
                    var wheel = District.Wheel(island);
                    Point seller = island.Port.Seller;
                    return (new Subject(wheel.Center, wheel.Axle, wheel.Radius + 3.4f, 1.2f),
                            new Subject(seller, island.Sample(seller).Y + 1.28f, 4.6f, 1.2f),
                            (island.Port.Counter - seller).Unit);
            }
            throw new InvalidOperationException("No supported flight subject in this chapter.");
        }

        static float Ease(float t)
        {
            t = Rules.Clamp(t, 0, 1);
            return t * t * t * (10 + t * (-15 + 6 * t));
        }

        // The approach, move between details and rising departure overlap a
        // continuous arc. Aim at the subject independently of the eye's rise.
        Sight Track(float seconds, float yaw, float arc, float extra)
        {
            float wide = 1 - Ease(seconds / 14), leave = Ease((seconds - 24) / 8);
            float pan = Ease((seconds - 12) / 12);
            var at = first.At + (second.At - first.At) * pan;
            float level = first.Level + (second.Level - first.Level) * pan;
            float distance = first.Range + (second.Range - first.Range) * pan;
            float rise = first.Rise + (second.Rise - first.Rise) * pan;
            float turn = Ease(seconds / Duration) - .5f;
            float angle = yaw + arc * turn;
            if (Chapter == 6)
            {
                at += (landing - at) * wide;
                level += (Harbor.Deck - level) * wide;
                angle += Atan2(Sin(PI - yaw + .9f), Cos(PI - yaw + .9f)) * wide;
            }
            distance += (Chapter == 6 ? 21 : 40) * wide + 15 * leave;
            rise += (Chapter == 4 || Chapter == 5 ? 20 : 13) * wide + 7 * leave;
            return new Sight(at + Point.Forward(angle) * distance, level + rise + extra, at, level);
        }

        float Score(float yaw, float arc, Clearance surface)
        {
            float score = 0, crest = 0;
            for (int i = 0; i <= Duration * 4; i++)
            {
                var pose = Track(i * .25f, yaw, arc, 0);
                float high = Max(0, surface.At(pose.Eye) + 1 - pose.Height);
                score += high * high;
                // The climb limit carries some obstacles into
                // the close view. Avoid a steep look down onto the subject.
                crest = Max(crest, high - Climb * Max(0, Abs(24 - i * .25f) - 1));
                // Prefer a clear face, ignoring the subject's own last metre.
                float range = pose.Eye.Distance(pose.Target);
                for (float d = 1.5f; d < range; d += .65f)
                {
                    float t = d / range;
                    if (surface.At(pose.Target + (pose.Eye - pose.Target) * t, false) >
                        pose.Level + t * (pose.Height - pose.Level)) { score += 8; break; }
                }
            }
            if (Chapter == 6) return score;
            float steep = Max(0, crest + second.Rise - .75f * second.Range);
            return score + 80 * steep * steep;
        }

        void Fit(Clearance surface)
        {
            // Anticipate a crest in both directions. The maximum over a wider
            // interval than the smoothing kernel keeps the result above it.
            var need = new float[Last + 1];
            var crest = new float[Last + 1];
            for (int i = 0; i <= Last; i++)
            {
                var p = Track(i / (float)Rate, bearing, sweep, 0);
                need[i] = Max(0, surface.At(p.Eye) + .9f - p.Height);
                if (!Rules.Finite(need[i])) throw new InvalidOperationException("Unmeasured flight segment.");
            }
            // Give the lens time to climb ahead of a protruding branch or
            // parapet, even when its footprint is just one sample wide.
            const float slope = Climb / Rate;
            for (int i = 1; i <= Last; i++) need[i] = Max(need[i], need[i - 1] - slope);
            for (int i = Last; i > 0; i--) need[i - 1] = Max(need[i - 1], need[i] - slope);
            const int span = Rate;
            for (int i = 0; i <= Last; i++)
                for (int j = Math.Max(0, i - span - 1); j <= Math.Min(Last, i + span + 1); j++)
                    crest[i] = Max(crest[i], need[j]);
            for (int i = 0; i <= Last; i++)
            {
                float sum = 0;
                for (int j = -span; j <= span; j++)
                    sum += crest[Math.Max(0, Math.Min(Last, i + j))] * (span + 1 - Abs(j));
                lift[i] = sum / ((span + 1) * (span + 1));
            }
        }

        internal Sight At(float seconds)
        {
            seconds = Rules.Clamp(seconds, 0, Duration);
            float sample = seconds * Rate;
            int i = Math.Min(Last - 1, (int)sample);
            return Track(seconds, bearing, sweep, lift[i] + (lift[i + 1] - lift[i]) * (sample - i));
        }
    }
}
#endif

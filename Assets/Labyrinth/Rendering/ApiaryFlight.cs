using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Rendering
{
    // Worker traffic at the old hives. A bee leaves according to the
    // weather at the mouth. If rain arrives, finish the flight and go in.
    public sealed class ApiaryFlight
    {
        const float Crawl = 1.12f, Feed = .96f;
        readonly Apiary yard;
        readonly Sortie[] trips;
        readonly List<(int Member, WildPose Pose)> visible;
        public IReadOnlyList<(int Member, WildPose Pose)> Visitors => visible;
        public V Loudest { get; private set; }
        public float Wings { get; private set; }

        struct Sortie
        {
            public readonly Apiary.Flight Path;
            public readonly float Wing, Period, Offset, Threshold, Phase;
            const float Lift = .72f, Settle = .48f;
            // Integral of smoothstep on the acceleration/deceleration ramps.
            static float Ramp(float t, float seconds)
            {
                float u = t / seconds;
                return t * u * u * (1 - .5f * u);
            }
            public double Left, Next;
            public bool Away;

            public Sortie(Apiary.Flight path, int order, ulong seed)
            {
                Path = path;
                Wing = 1.16f + path.Length / (2.48f + .4f * Rules.Unit(seed, 8));
                Period = 2 * (Crawl + Wing) + Feed + 1.8f;
                Offset = Period * ((order + Rules.Unit(seed, 9)) / Apiary.Workers);
                Threshold = (order + .35f) / Apiary.Workers;
                Phase = 2 * PI * Rules.Unit(seed, (ulong)order);
                Next = Left = double.NegativeInfinity;
                Away = false;
            }

            // The mouth, board and flower are shared contacts. Walk in
            // under the straw to unload, so no bee vanishes on the wing.
            public bool Observe(double now, float weather, bool near, AnimalNews news,
                                bool opened, out WildPose pose)
            {
                pose = default;
                if (now >= Next || now < Left)
                {
                    Left = Math.Floor((now + Offset) / Period) * Period - Offset;
                    Next = Left + Period;
                    Away = weather > Threshold;
                }
                if (!near || !Away) return false;
                float outTime = (float)(now - Left);
                float end = 2 * (Crawl + Wing) + Feed;
                if (outTime > end) return false;
                bool home = outTime > end * .5f;
                float t = (home ? end - outTime : outTime) - Crawl;
                V at, axis = Path.Landing - Path.Entrance;
                WildAction act = home ? WildAction.Return : WildAction.Outward;
                WildSupport on = WildSupport.Perch;
                float pace = 0, effort = 0;
                float heading = home ? PI : 0;
                Point forward = Path.Facing;
                float slope = 0;
                if (t < 0)
                {
                    at = V.Lerp(Path.Entrance, Path.Landing, 1 + t / Crawl);
                    pace = axis.Length() / Crawl;
                }
                else if (t >= Wing)
                {
                    at = Path.Flower;
                    forward = Path.Visit;
                    heading = PI * Rules.Ease((outTime - Crawl - Wing - .25f) / (Feed - .5f));
                    act = WildAction.Feed;
                    effort = Rules.Ease((t - Wing) / .22f);
                }
                else
                {
                    on = WildSupport.Air;
                    float depart = Rules.Ease(t / Lift), arrive = Rules.Ease((Wing - t) / Settle);
                    float span = depart * arrive;
                    float speed = Path.Length / (Wing - .5f * (Lift + Settle));
                    float length = t < Lift ? speed * Ramp(t, Lift) :
                        Wing - t < Settle ? Path.Length - speed * Ramp(Wing - t, Settle) :
                        speed * (t - .5f * Lift);
                    at = Path.At(length, out axis);
                    float swing = Phase + outTime * 6.6f;
                    float side = home ? -1 : 1;
                    var cross = new V(axis.Z, 0, -axis.X);
                    at += span * (cross * (.046f * side + .02f * Sin(swing)) +
                                  V.UnitY * (.025f * Cos(swing * .81f)) +
                                  new V(news.Wind.X, 0, news.Wind.Z) * .003f);
                    // An animal outside the passage cannot part it. Near
                    // an opened honey shelf give the visiting hand extra room.
                    float caution = .92f + (opened ? .56f * Rules.Ease(1 - length / 2.4f) : 0);
                    float alarm = news.Alarm(at, caution, caution * .7f, out int who);
                    if (who >= 0)
                    {
                        Point delta = new Point(at.X, at.Z) - news.At[who];
                        float avoid = Rules.Ease((alarm - 1) * .8f) * span;
                        // Rise clear before passing around, never through
                        // the next basket or the shelf beneath the hands.
                        float shift = .083f * avoid * Rules.Ease(length - .75f) / Sqrt(.04f + delta.Squared);
                        at += new V(delta.X * shift, .25f * avoid, delta.Z * shift);
                    }
                    pace = speed * span;
                    forward = new Point(axis.X, axis.Z);
                    forward = forward.Squared > .0001f ? forward.Unit : Path.Visit;
                    slope = axis.Y * (home ? -1 : 1) * span * .4f;
                }
                if (heading == PI) forward = forward * -1;
                else if (heading > 0) forward = Point.Forward(forward.Yaw + heading);
                pose = new WildPose(new Point(at.X, at.Z), at.Y, forward,
                                    slope, pace, outTime, act, on, effort);
                return true;
            }
        }

        public ApiaryFlight(Apiary site, ulong seed)
        {
            yard = site;
            trips = new Sortie[yard.Flights.Count * Apiary.Workers];
            visible = new List<(int, WildPose)>(trips.Length);
            int k = 0;
            foreach (var path in site.Flights)
            {
                ulong own = Rules.Stream(seed, (ulong)path.Head.Source);
                for (int i = 0; i < Apiary.Workers; ++i) trips[k++] = new Sortie(path, i, own);
            }
        }

        public void Observe(AnimalNews news)
        {
            visible.Clear();
            Wings = 0;
            float breeze = news.Wind.Length * (1 - .48f * yard.Shelter);
            float day = 1 - news.Night;
            float ready = Rules.Ease((yard.Temperature - 11) / 5) * day *
                          Rules.Ease((6.7f - breeze) / 3.7f) * Rules.Ease((.3f - news.Rain) / .3f);
            float reach = yard.Reach + 7;
            bool near = (new Point(news.Eye.X, news.Eye.Z) - yard.Stand.At).Squared < reach * reach;
            bool opened = yard.HoneyShelf && news.Hunt?.Has(yard.Index, 1) == true;
            float strongest = 0, power = 0;
            for (int i = 0; i < trips.Length; ++i)
            {
                if (!trips[i].Observe(news.Seconds, ready, near, news, opened, out var pose)) continue;
                visible.Add((i, pose));
                if (pose.Support != WildSupport.Air) continue;
                var at = new V(pose.At.X, pose.Y, pose.At.Z);
                float d2 = (at - news.Eye).LengthSquared();
                if (d2 >= 36) continue;
                float gain = (1 - d2 / 36) / (1 + 2.2f * d2);
                power += gain * gain;
                if (gain > strongest) { strongest = gain; Loudest = at; }
            }
            Wings = Min(1, Sqrt(power));
        }
    }
}

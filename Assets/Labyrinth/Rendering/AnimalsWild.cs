using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    // The animals the survey has settled, in the bodies grown here. Where each
    // goes and when is the range's own business; this only reads its pose.
    public sealed class AnimalWild
    {
        readonly struct Haunt
        {
            public readonly WildRange Range;
            public readonly AnimalKind Kind;
            public readonly float Size, Far;
            public readonly int Shown;
            public readonly uint Tint;
            public Haunt(WildRange range, AnimalKind kind, float size, int shown, uint tint) { Range = range; Kind = kind; Size = size; Shown = shown; Tint = tint; Far = Min(150, AnimalSheet.Metres(kind) * size); }
        }

        readonly List<Haunt> haunts = new List<Haunt>();
        readonly WildSupports supports;
        readonly IIsland island;
        readonly Waters waters;
        readonly ulong seed;
        readonly Func<Point, float> ground;
        public int Count => haunts.Count;

        // Which of my bodies a surveyed animal wears. None: somebody else draws it.
        public static bool Knows(AnimalSpecies species, out AnimalKind kind)
        {
            kind = species.Form switch
            {
                Creature.Goat => AnimalKind.Goat, Creature.Fish => AnimalKind.Fish, Creature.Frog => AnimalKind.Frog, Creature.Crab => AnimalKind.Crab, Creature.Gull => AnimalKind.Gull,
                Creature.Butterfly => AnimalKind.Butterfly, Creature.Moth => AnimalKind.Moth, Creature.Bat => AnimalKind.Bat, _ => AnimalKind.Count
            };
            if (species.Name == "Pale reed heron") kind = AnimalKind.Heron;
            return kind != AnimalKind.Count;
        }

        // Metres from nose to tail of the bodies that come in several sizes.
        static float Scale(AnimalKind kind, AnimalSpecies species) => kind == AnimalKind.Fish ? species.Length * 1.15f / .30f : 1;

        static uint Coat(AnimalSpecies species) => species.Name switch
        {
            "Jade parrotfish" => 0x5fae96, "Freckled trout" => 0x7a7050, "Brook minnow" => 0x7c7a5c, _ => 0x808080
        };

        // How many of them are about, for what has become of the island.
        static float Share(AnimalKind kind, in ThemeCard fate, float plenty) => kind switch
        {
            AnimalKind.Goat => .5f + .5f * plenty,
            AnimalKind.Frog or AnimalKind.Butterfly or AnimalKind.Moth => fate.Snow > .5f ? 0 : plenty,
            AnimalKind.Crab or AnimalKind.Heron => fate.Snow > .5f ? .3f : 1,
            _ => plenty
        };

        public AnimalWild(IIsland island, WildlifeRoutes routes, WildSupports supports, in ThemeCard fate, float plenty, ulong seed)
        {
            this.island = island; waters = Waters.For(island);
            ground = q => island.Sample(q).Y;
            this.supports = supports; this.seed = Rules.Stream(seed, 0x311d);
            foreach (var range in routes.Ranges)
            {
                if (range.HomeStatus != TrailEnd.Resource || !Knows(range.Species, out var kind)) continue;
                int shown = (int)Ceiling(range.Slots * Share(kind, fate, plenty) - .01f);
                if (shown > 0) haunts.Add(new Haunt(range, kind, Scale(kind, range.Species), shown, Coat(range.Species)));
            }
        }

        public void Show(AnimalNews news, in WildPassage passage, AnimalSheet sheet)
        {
            float s = (float)(news.Seconds % 3600);
            for (int i = 0; i < haunts.Count; i++)
            {
                var h = haunts[i];
                var r = h.Range;
                if (news.Eye.X + h.Far < r.Minimum.X || news.Eye.X - h.Far > r.Maximum.X || news.Eye.Z + h.Far < r.Minimum.Z || news.Eye.Z - h.Far > r.Maximum.Z) continue;
                for (int k = 0; k < h.Shown; k++)
                {
                    if (!passage.Observe(r, k, news.Clock, out int member, out var pose)) continue;
                    if (supports != null) pose = supports.Place(r, pose);
                    ulong own = Rules.Stream(seed, ((ulong)r.Index << 12) + (ulong)member);
                    var sight = See(h.Kind, pose, h.Size, h.Tint, Rules.Unit(own, 1), s);
                    // On the land, and not on a floor that carries it, it lies as the land does.
                    if (h.Kind == AnimalKind.Goat && sight.Mood.Rest > 0 && Abs(ground(pose.At) - pose.Y) < .1f)
                        sight.At.Y = AnimalHerd.Settle(ground, pose.At, sight.Yaw, sight.Size, sight.Mood.Rest, sight.At.Y, ref sight.Mood);
                    if (h.Kind == AnimalKind.Fish)
                    {
                        if (!sheet.Sees(h.Kind, sight.At, sight.Size, out _)) continue;
                        Dive(ref sight, news);
                    }
                    sheet.Put(sight);
                }
            }
        }

        // The survey knows the sea at rest. A fish goes up and down with the sea there is,
        // as deep under it as it was found, and deep enough that its back stays wet.
        void Dive(ref AnimalSight fish, AnimalNews news)
        {
            var p = new Point(fish.At.X, fish.At.Z);
            if (island.Sample(p).Water > Harbor.Sea + .06f) return;
            float deep = Max(Harbor.Sea - fish.At.Y, .10f + .09f * fish.Size), reach = AnimalBody.For(AnimalKind.Fish).Reach * fish.Size;
            fish.At.Y = Max(Swarms.Low(waters, p, fish.Yaw, reach, news) - deep, Swarms.Bed(island, p, fish.Yaw, reach) + .05f * fish.Size);
        }

        // A frog goes in hops, and sits between them. Returns how high it is.
        internal static float Hop(ref Mood mood, float steps, float go, float s)
        {
            float part = steps - Floor(steps), leap = go * Rules.Ease(Rules.Clamp((part - .35f) * 2.4f, 0, 1)) * Rules.Ease(Rules.Clamp((1 - part) * 5, 0, 1));
            mood.Fly = leap; mood.Climb = .5f * leap * (part < .7f ? 1 : -1);
            mood.Call = go > 0 ? 0 : Max(0, Sin(s * 1.9f + mood.Own * 40) * 3 - 2.2f);
            return .055f * leap;
        }

        static AnimalSight See(AnimalKind kind, in WildPose p, float size, uint tint, float own, float s)
        {
            size *= .9f + .2f * own;
            float go = Rules.Clamp(p.Speed * 14, 0, 1), still = p.Effort, step = AnimalMotion.Stride(kind) * size;
            bool air = p.Support == WildSupport.Air;
            var mood = new Mood
            {
                Seconds = s, Own = own, Go = go, Stride = p.Travel / step, Slope = p.Slope, Heed = p.Alert,
                Look = Abs(p.Glance) > .01f ? p.Glance : (1 - go) * .7f * AnimalMotion.Glance(s, own, 2.2f),
                Feed = p.Action is WildAction.Feed or WildAction.Drink ? still : 0, Rest = p.Action == WildAction.Rest ? still : 0
            };
            var at = new Vector3(p.At.X, p.Y, p.At.Z);
            float yaw = p.Forward.Yaw;
            switch (kind)
            {
                case AnimalKind.Goat: mood.Haste = Rules.Clamp((p.Speed - 1.4f) * .6f, 0, 1); break;
                case AnimalKind.Fish:
                    // The tail keeps time with the way made, and idles when there is none.
                    mood.Beat = p.Travel / (.62f * .3f * size) + s * 1.1f + own; mood.Power = Rules.Clamp(.15f + go * .5f, 0, 1); mood.Climb = Atan(p.Slope);
                    if (go < .5f) { yaw += .5f * Sin(s * .31f + own * 20); at.Y += .02f * Sin(s * .7f + own * 9); }
                    break;
                case AnimalKind.Frog:
                    at.Y += Hop(ref mood, p.Travel / step, go, s) * size;
                    break;
                case AnimalKind.Crab:
                    // Sideways, whichever side is nearer to where it is going.
                    yaw += own > .5f ? PI / 2 : -PI / 2;
                    break;
                case AnimalKind.Butterfly: case AnimalKind.Moth:
                    mood.Fly = air && p.Action is not WildAction.Feed and not WildAction.Rest ? 1 : 1 - Rules.Clamp(still, 0, 1);
                    mood.Beat = s * (kind == AnimalKind.Moth ? 15 : 7.5f) + own * 9;
                    if (mood.Fly > .5f) at += new Vector3(.10f * Sin(s * 3.1f + own * 30), .09f * Sin(s * 5.3f + own * 50), .10f * Cos(s * 2.7f + own * 70));
                    break;
                case AnimalKind.Bat:
                    mood.Fly = 1 - p.Roost; mood.Beat = s * 8.5f + own * 9; mood.Bank = .4f * Sin(s * 1.9f + own * 20) * mood.Fly; mood.Climb = Atan(p.Slope);
                    break;
                default:
                    float open = air ? (p.Action is WildAction.Outward or WildAction.Return ? Rules.Ease(Rules.Clamp(p.Speed / 2.2f, 0, 1)) : still) * p.WingRoom : 0;
                    mood.Fly = open; mood.Climb = open * Rules.Clamp(Atan(p.Slope), -.6f, .7f); mood.Go = air ? 0 : go;
                    mood.Beat = s * (kind == AnimalKind.Heron ? 2.1f : 2.7f) + own;
                    mood.Power = Rules.Clamp(.35f + .5f * Sin(s * .8f + own * 30) + 1.4f * p.Slope + (p.Speed < 3 ? .5f : 0), 0, 1);
                    if (air) { mood.Rest = 0; mood.Feed = 0; }
                    break;
            }
            return new AnimalSight { Kind = kind, At = at, Yaw = yaw, Size = size, Tint = tint, Own = own, Mood = mood };
        }
    }
}

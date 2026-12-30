using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckRoost(WildBody model)
        {
            var colony = new TrailIsland(model.Species, population: 1);
            var route = new WildlifeRoutes(colony).Ranges[0];
            PlantSupport.Perch(colony.Atlas.Regrowth.Sites[0], out var root, out float top, out float radius);
            var p = route.Food[0];
            Require(p.Support == WildSupport.Perch && p.At.Equals(colony.Frame.ToWorld(root)) &&
                    MathF.Abs(p.Y - (top - 2 * radius)) < .0001f, "bat entered a supporting limb");
            float first = (Rules.Dusk + Rules.Night) * .5f;
            var frame = new AnimalSkin.Frame[model.Coat.Length];
            float previous = 1, length = model.Species.Length;
            bool turning = false;
            for (int tick = -1; tick <= 18; ++tick)
            {
                float clock = first + tick;
                Require(route.Observe(clock, 0, out var pose), "disappeared at a roost");
                Require(pose.Roost <= previous && previous - pose.Roost < .17f,
                        "inverted landing snapped on release");
                turning |= pose.Roost > .12f && pose.Roost < .88f;
                previous = pose.Roost;
                model.Pose(pose, clock / Rules.Hz, 0, frame);
                float low = float.PositiveInfinity, high = float.NegativeInfinity;
                foreach (var v in frame)
                {
                    low = MathF.Min(low, v.At.Y);
                    high = MathF.Max(high, v.At.Y);
                    Require(MathF.Abs(v.Normal.LengthSquared() - 1) < .002f, "folded membrane lost its normal");
                }
                if (tick <= 0)
                    Require(low < p.Y - .81f * length && MathF.Abs(high - p.Y) < .009f * length,
                            "claws missed the underside of a roost");
            }
            Require(turning && previous == 0, "bat never rotated into flight");
        }

        static void CheckFeedingReach(WildBody bird)
        {
            var species = bird.Species;
            var frame = new AnimalSkin.Frame[bird.Coat.Length];
            float scale = species.Length;
            // Identify the bill once. The webbed toes can reach forward
            // past the shoulder on the recovery stroke.
            var anchor = new AnimalSkin.Frame[frame.Length];
            var rest = new WildPose(default, 0, new Point(0, 1), 0, 0, 0, WildAction.Rest, WildSupport.Ground, 0);
            bird.Pose(rest, 0, 0, anchor);
            foreach (var support in new[] { WildSupport.Ground, WildSupport.Perch, WildSupport.Air, WildSupport.Water })
            {
                bool wet = WildTrail.Immersion(species.Form) > 0;
                if (support == (wet ? WildSupport.Air : WildSupport.Water) ||
                    species.Form == Creature.Bat && support != WildSupport.Air) continue;
                float height = support == WildSupport.Air ? WildTrail.Hover * scale : 0;
                bool feet = support == WildSupport.Ground || support == WildSupport.Perch;
                float contact = float.PositiveInfinity, lift = 0;
                for (int phase = 0; phase <= 72; ++phase)
                {
                    var pose = new WildPose(default, height, new Point(0, 1), -.83f, 0, 0,
                        feet ? WildAction.Feed : WildAction.Drink, support, MathF.Min(1, phase / 16f));
                    bird.Pose(pose, phase / 30f, 0, frame);
                    float toe = float.PositiveInfinity, bill = float.PositiveInfinity;
                    for (int i = 0; i < frame.Length; ++i)
                    {
                        float y = frame[i].At.Y / scale;
                        if (support == WildSupport.Air)
                            Require(y > -.002f, "hover stroke crossed open water");
                        if (bird.Coat[i].Family != 1) continue;
                        if (anchor[i].At.Z > .2f * scale) bill = MathF.Min(bill, y);
                        else toe = MathF.Min(toe, y);
                    }
                    if (feet) Require(MathF.Abs(toe) < .009f, "peck moved a foot off its support");
                    contact = MathF.Min(contact, bill);
                    if (phase > 16) lift = MathF.Max(lift, bill);
                }
                Require(MathF.Abs(contact) < .009f, $"bill missed {support} for {species.Name} by {contact} lengths");
                if (!feet) continue;
                Require(lift > .091f, "no lift between pecks");
                // Same stop and effort, but a blocked route ends in a search.
                bird.Pose(new WildPose(default, height, new Point(0, 1), -.83f, 0, 0,
                    WildAction.Search, support, 1), 1, 0, frame);
                for (int i = 0; i < frame.Length; ++i)
                    if (bird.Coat[i].Family == 1 && anchor[i].At.Z > .2f * scale)
                        Require(frame[i].At.Y > .091f * scale, "pecked without food");
            }
        }

        static void CheckWildHinges()
        {
            var pivot = new Vector3(.11f, -.27f, .46f);
            var offset = new Vector3(-.08f, .13f, .23f);
            for (int mask = 0; mask < 8; mask++)
            {
                float pitch = (mask & 1) == 0 ? 0 : -.78f;
                float yaw = (mask & 2) == 0 ? 0 : 1.15f;
                float roll = (mask & 4) == 0 ? 0 : -.31f;
                var joint = WildBody.Hinge(pivot, pitch, yaw, roll);
                var turned = Vector3.Transform(offset, Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll));
                Require(Vector3.Distance(Vector3.Transform(pivot, joint), pivot) < 1e-6f &&
                        Vector3.Distance(Vector3.Transform(pivot + offset, joint), pivot + turned) < 1e-6f &&
                        Vector3.Distance(Vector3.TransformNormal(offset, joint), turned) < 1e-6f,
                        $"wild joint moved its pivot or changed turn order for axes {mask}");
            }
        }

        static void CheckWildBodies()
        {
            CheckWildHinges();
            CheckAllocationCounter();
            CheckRooting();
            var trials = new List<(WildBody model, WildPose rest, AnimalSkin.Frame[] target)>();
            int close = 0, distant = 0, triangles = 0;
            var forms = new bool[1+(int)Creature.Dragonfly];
            float low = 0, high = 0;
            string worst = "";
            for (int i = 1; i <= FieldGuide.AnimalCount; ++i)
            {
                var species = FieldGuide.Animal(i);
                forms[(int)species.Form] = true;
                var fine = new WildBody(species,true);
                var far = new WildBody(species,false);
                close = Math.Max(close, fine.Coat.Length);
                distant = Math.Max(distant, far.Coat.Length);
                triangles = Math.Max(triangles, fine.Indices.Length/3);
                Require(far.Coat.Length < fine.Coat.Length, "no distant silhouette");
                var tiny = far.Silhouette();
                if (far.Mammal)
                {
                    CheckOutline(far, tiny);
                    Require(tiny.Coat.Length <= 164 && 4 * tiny.Coat.Length < 3 * far.Coat.Length,
                            "distant coat displaced a closer herd member");
                }
                else if (tiny != far) Require(tiny.Coat.Length <= 28, "unresolved limbs consume swarm detail");
                foreach (var model in tiny == far ? new[] { fine, far } : new[] { fine, far, tiny })
                {
                    if (species.Form == Creature.Bat) CheckRoost(model);
                    CheckQuadruped(model, model == fine);
                    if (species.Form == Creature.Boar) CheckBristle(model);
                    if (species.Form == Creature.Songbird || species.Form == Creature.Raptor ||
                        species.Form == Creature.Owl || species.Form == Creature.Gull ||
                        species.Form == Creature.Waterbird || species.Form == Creature.Bat)
                        CheckFeedingReach(model);
                    int n = model.Coat.Length;
                    var target = new AnimalSkin.Frame[n+2];
                    var first = new AnimalSkin.Frame[n+2];
                    Require(model.Indices.Length > 0 && model.Indices.Length%3 == 0 &&
                            model.Indices.Length <= n*6, "invalid animal index count");
                    foreach (int j in model.Indices) Require((uint)j < n, "wild skin index out of range");
                    foreach (var v in model.Coat)
                        Require(v.Family < 4 && Rules.Finite(v.Surface.X) && Rules.Finite(v.Surface.Y) &&
                                (v.Surface.Z == -2 || v.Surface.Z == -3 || v.Surface.Z == -4),
                                "invalid wild animal coating");
                    float length = species.Length;
                    var rest = new WildPose(default,0,new Point(0,1),0,0,0,WildAction.Rest,
                        species.Form == Creature.Fish ? WildSupport.Water : WildSupport.Ground,0);
                    model.Pose(rest,0,0,first,1);
                    float extent = 0;
                    bool changed = false;
                    for (int f=0; f<90; f++)
                    {
                        float t = f/30f;
                        bool move = f < 60;
                        var support = species.Form == Creature.Fish ? WildSupport.Water :
                            move && WildRange.Flies(species.Form) ? WildSupport.Air : WildSupport.Ground;
                        var pose = new WildPose(default,0,new Point(0,1),0,move?1:0,t*length,
                            move?WildAction.Outward:WildAction.Feed,support,move?0:1);
                        model.Pose(pose,t,0,target,1);
                        float floor = float.MaxValue;
                        for (int j=1; j<=n; ++j)
                        {
                            var v = target[j];
                            Require(v.At.LengthSquared() < 9*length*length &&
                                    MathF.Abs(v.Normal.LengthSquared()-1) < .002f, "non-finite or unbound animal");
                            changed |= Vector3.Distance(v.At,first[j].At) > .003f*length;
                            extent = MathF.Max(extent,v.At.Length()/length);
                            floor = MathF.Min(floor,v.At.Y/length);
                        }
                        if (support == WildSupport.Ground)
                        {
                            bool spring = species.Form == Creature.Frog || species.Form == Creature.Hare ||
                                          species.Form == Creature.Weasel;
                            Require(floor*length > -.012f && floor > -.028f && (spring && move || floor < .028f),
                                    "feet or jaw left their measured ground");
                            if (floor < low) { low = floor; worst = species.Name + " " + f; }
                            high = MathF.Max(floor,high);
                        }
                    }
                    Require(changed && extent > .372f, "rigid or collapsed animal");
                    Require(target[0].At == default && target[n+1].At == default, "crossed a neighbour's mesh");
                    model.Pose(rest,0,0,target,1);
                    for (int j=1; j<=n; ++j)
                        Require(target[j].At == first[j].At && target[j].Normal == first[j].Normal,
                                "the previous animal changed the next pose");
                    trials.Add((model, rest, target));
                }
            }

            void PoseAll()
            {
                foreach (var (model, rest, target) in trials)
                {
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int j = 0; j < 30; ++j) model.Pose(rest, j, 0, target, 1);
                    long delta = GC.GetAllocatedBytesForCurrentThread() - before;
                    if (delta != 0)
                        Require(false, $"live pose of {model.Species.Name} ({model.Coat.Length} vertices) allocated {delta} bytes");
                }
            }
            long bytes = MeasuredBytes(PoseAll);
            Require(bytes == 0, $"live animal posing allocated {bytes} bytes");
            Require(close <= 1800 && distant <= 300 && triangles <= 3300, "wildlife tessellation budget");
            for (int i=1; i<forms.Length; ++i) Require(forms[i],"missing an animal form");
            Console.WriteLine($"{FieldGuide.AnimalCount} wildlife species, {forms.Length-1} body plans, " +
                              $"peak {close}/{distant} near/far vertices, {triangles} triangles, 0 B posing. "+
                              $"Ground vertical {low:F4}..{high:F4} lengths, worst {worst}");
        }
    }
}

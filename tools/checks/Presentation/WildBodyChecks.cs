using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckWildBodies()
        {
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
                if (tiny != far) Require(tiny.Coat.Length <= 28, "unresolved limbs consume swarm detail");
                foreach (var model in tiny == far ? new[] { fine, far } : new[] { fine, far, tiny })
                {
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
                    long before = GC.GetAllocatedBytesForCurrentThread();
                    for (int j=0; j<30; j++) model.Pose(rest,j,0,target,1);
                    Require(GC.GetAllocatedBytesForCurrentThread()==before,"live animal posing allocated");
                }
            }
            Require(close <= 1800 && distant <= 300 && triangles <= 3300, "wildlife tessellation budget");
            for (int i=1; i<forms.Length; ++i) Require(forms[i],"missing an animal form");
            Console.WriteLine($"{FieldGuide.AnimalCount} wildlife species, {forms.Length-1} body plans, " +
                              $"peak {close}/{distant} near/far vertices, {triangles} triangles, 0 B posing. "+
                              $"Ground vertical {low:F4}..{high:F4} lengths, worst {worst}");
        }
    }
}

using System;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using static System.MathF;
using V = System.Numerics.Vector3;
using W = System.Numerics.Vector4;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckWildWeight()
        {
            var north = new Point(0,1);
            var boar = GuideForm(Creature.Boar);
            var skin = new WildBody(boar,true);
            var frames = new AnimalSkin.Frame[skin.Coat.Length];
            var standing = new WildPose(default,0,north,.23f,0,0,WildAction.Rest,WildSupport.Ground,0,
                                        crossSlope: -.17f);
            var feet = ContactShade.NearFeet();
            var shade = new ContactShade();
            void Stand(in WildPose pose)
            {
                skin.Pose(pose,0,0,frames);
                feet.Record(skin,pose,default,1.6f);
            }
            Stand(standing);
            Require(feet.Count == 1,"A settled boar cast no weight");
            var stance = feet[0];
            foreach (W pad in new[] { stance.LeftFore,stance.RightFore,stance.LeftHind,stance.RightHind })
            {
                float h = stance.Slope.Dot(new Point(pad.X,pad.Z));
                float d = 1;
                foreach (var f in frames) d = Min(d,V.Distance(f.At,new V(pad.X,pad.Y,pad.Z)));
                Require(pad.W > .99f && Abs(pad.Y-h) < .002f && d < stance.Width,
                        "A hoof shadow missed its contact on a cross slope");
            }
            shade.Begin(V.UnitY*1.6f);
            shade.Walkers(feet);
            Require(shade.Occupied && shade.Weights == 1 && shade.Loads[0] == stance.Load,
                    "The pads and their press point came from different steps");

            var coarse = new WildBody(boar,false);
            foreach (var body in new[] { coarse,coarse.Silhouette() })
            {
                body.Pose(standing,0,0,frames);
                Require(body.Standing(standing,out var other) && other.Load == stance.Load &&
                        other.LeftFore == stance.LeftFore && other.RightHind == stance.RightHind,
                        "A change of detail moved the load");
            }

            // Airborne and buoyant bodies have no ground contact. The
            // bounding hare has a ground route even while its feet are up.
            var hare = new WildBody(GuideForm(Creature.Hare),true);
            var fur = new AnimalSkin.Frame[hare.Coat.Length];
            int raised = 0, grounded = 0;
            for (int i = 0; i < 80; ++i)
            {
                var stride = new WildPose(default,0,north,0,2,i*.0125f,WildAction.Outward,WildSupport.Ground,1);
                hare.Pose(stride,0,0,fur);
                if (hare.Standing(stride,out _)) grounded++;
                else raised++;
            }
            Require(raised > 0 && grounded > raised,"A hare stamped throughout its bound");
            feet.Count = 0;
            Stand(new WildPose(default,0,north,0,0,0,WildAction.Rest,WildSupport.Water,0));
            Stand(new WildPose(new Point(32,0),0,north,0,0,0,WildAction.Rest,WildSupport.Ground,0));
            Require(feet.Count == 0,"A distant or floating body pressed the grass");

            // Loads outside the near map cannot pull a distant district
            // into the light calculation. At its edge a pad still overlaps.
            shade.Begin(V.UnitY*1.6f);
            shade.Foot(new V(0,0,110),V.UnitZ,V.UnitY,1);
            shade.Animal(new V(12,0,0),0,0,.2f,.37f);
            shade.Body(new V(0,14,0),V.UnitZ,.43f,1.8f);
            Require(shade.Weights == 0 && !shade.Occupied,"A remote load reached the contact field");
            shade.Foot(new V(ContactShade.Span*.5f,0,0),V.UnitZ,V.UnitY,1);
            float rim = shade.Loads[0].W;
            shade.Begin(V.UnitY*1.6f);
            shade.Foot(new V((ContactShade.Span+rim)*.5f,0,0),V.UnitZ,V.UnitY,1);
            Require(shade.Weights == 1 && rim > 0 &&
                    Abs(shade.Loads[0].W - .5f*rim) < .00001f,"A step snapped at the contact rim");

            // A full field of existing boots and working stock keeps all
            // eight allocations. Nearby wildlife gets only the spare ones.
            for (int i = ContactShade.Most+2; i >= 0; --i)
                Stand(new WildPose(north*(i*.4f),0,north,0,0,0,WildAction.Rest,WildSupport.Ground,0));
            Require(feet.Count == ContactShade.Most && feet[0].Distance < feet[feet.Count-1].Distance,
                    "Distant feet displaced a nearer stance");
            shade.Begin(V.UnitY*1.6f);
            shade.Foot(new V(-2,0,-2),V.UnitZ,V.UnitY,1);
            for (int i = 1; i < ContactShade.Most; ++i)
                shade.Animal(new V(i%4-2,0,i/4-2),0,0,.2f,.37f);
            var original = (W[])shade.Loads.Clone();
            var ink = (byte[])shade.Rgba.Clone();
            shade.Walkers(feet);
            Require(shade.Weights == ContactShade.Most && original.AsSpan().SequenceEqual(shade.Loads) &&
                    ink.AsSpan().SequenceEqual(shade.Rgba),"Wildlife evicted a person or working animal");

            shade.Begin(V.UnitY*1.6f);
            for (int i = 0; i < ContactShade.Most-1; ++i)
                shade.Animal(new V(i%4-2,0,i/4-2),0,0,.2f,.37f);
            shade.Loads.CopyTo(original,0);
            shade.Walkers(feet);
            int last = ContactShade.Most-1;
            Require(shade.Weights == ContactShade.Most && original.AsSpan(0,last).SequenceEqual(
                    shade.Loads.AsSpan(0,last)) && shade.Loads[last] == feet[0].Load,
                    "The nearest hoof missed the only free press");

            var feeding = new WildPose(default,0,north,.23f,0,0,WildAction.Feed,WildSupport.Ground,1,
                                       crossSlope: -.17f);
            foreach (var body in new[] {skin,coarse,coarse.Silhouette()})
            {
                float reach = 0, least = 1, lo = 1, hi = -1;
                for (int i = 0; i < 120; ++i)
                {
                    feet.Count = 0;
                    body.Pose(feeding,i*Rules.Seconds,0,frames);
                    feet.Record(body,feeding,default,1.6f);
                    shade.Begin(V.UnitY*1.6f);
                    shade.Walkers(feet);
                    var mark = feet[0];
                    var lip = mark.Snout;
                    Require(shade.Loads[0] == mark.Load && mark.LeftFore == stance.LeftFore,
                            "Rooting moved the standing load");
                    reach = Max(reach,lip.W);
                    least = Min(least,lip.W);
                    if (lip.W == 0) continue;
                    float nearest = 1;
                    for (int j = 0; j < body.Coat.Length; ++j)
                        nearest = Min(nearest,V.Distance(frames[j].At,new V(lip.X,lip.Y,lip.Z)));
                    Require(shade.Weights == 2 && shade.Loads[1] == lip && nearest < .0001f,
                            "The moving snout missed its grass contact");
                    lo = Min(lo,lip.X); hi = Max(hi,lip.X);
                }
                Require(reach > .04f && reach < stance.Width*2 && least < .85f*reach && hi-lo > .08f,
                        "The snout swept the wrong width or stayed down");
            }
            // With two places left, the nearest two animals should
            // still both press their feet ahead of either moving jaw.
            feet.Count = 0;
            for (int i = 0; i < 2; ++i)
                Stand(new WildPose(north*i,0,north,0,0,0,WildAction.Feed,WildSupport.Ground,1));
            shade.Begin(V.UnitY*1.6f);
            for (int i = 0; i < ContactShade.Most-2; ++i)
                shade.Animal(new V(i%4-2,0,i/4-2),0,0,.2f,.37f);
            shade.Walkers(feet);
            Require(feet[0].Snout.W > 0 && shade.Weights == ContactShade.Most &&
                    shade.Loads[last-1] == feet[0].Load && shade.Loads[last] == feet[1].Load,
                    "A feeding snout displaced another animal's feet");

            shade.Begin(V.UnitY*1.6f);
            shade.Crockery(System.Numerics.Matrix4x4.CreateTranslation(-2.5f,.15f,2),0);
            shade.Rgba.CopyTo(ink,0);
            shade.Walkers(feet);
            Require(shade.Weights == 4 && shade.Loads[0] == feet[0].Load && shade.Loads[1] == feet[1].Load &&
                    shade.Loads[2] == feet[0].Snout && shade.Loads[3] == feet[1].Snout,
                    "A light brush through grass took the place of a hoof print");
            for (int i = 0; i < ink.Length; ++i)
                if (ink[i] != 0) Require(shade.Rgba[i] == ink[i], "Wildlife removed a falling pot's shadow");

            var island = new TrailIsland(GuideForm(Creature.Deer),population: 1);
            var ranges = new WildlifeRoutes(island);
            var batch = new WildBatch(island.Frame,ranges);
            var route = ranges.Ranges[0];
            for (int tick = 0; tick < Rules.Day; tick += Rules.Hz)
            {
                if (!route.ObserveSlot(tick,0,out _,out var pose) || pose.Action != WildAction.Outward) continue;
                Point eye = pose.At-north*3.6f;
                batch.Show(eye,pose.Y+1,0,-.4f,tick,0,.5f);
                var bare = (AnimalSkin.Frame[])batch.Frames.Clone();
                int count = batch.IndexCount;
                batch.Show(eye,pose.Y+1,0,-.4f,tick,0,.5f,feet: feet);
                Require(feet.Count == 1 && count == batch.IndexCount && !batch.Changed &&
                        System.Runtime.InteropServices.MemoryMarshal.AsBytes(bare.AsSpan()).SequenceEqual(
                            System.Runtime.InteropServices.MemoryMarshal.AsBytes(batch.Frames.AsSpan())),
                        "Recording pads disturbed the wildlife skin or its batch");
                batch.Show(eye,pose.Y+1,PI,0,tick,0,.5f,feet: feet);
                Require(batch.Count == 0 && feet.Count == 0,"An unseen deer left detached foot shadows");
                return;
            }
            throw new InvalidOperationException("The deer did not leave its bed");
        }
    }
}

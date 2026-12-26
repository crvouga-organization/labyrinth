using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // The ship's boat keeper stays with the boat, even on a recall.
    // He is part of the fitted crew, with no extra player, inventory,
    // actions or berth in the expedition's account.
    public static class Boatman
    {
        const ulong Face = 0x61736863726577;
        public static Outfit Dress(Figure figure) => Outfit.BoatKeeper(figure,BodyShape.Resident(Face,1.832f));

        static Vector3 Hook(Harbor harbor, in BoatPose boat) =>
            TenderRig.Frame(TenderPart.Starboard,harbor,boat,default)
                .Position(new Vector3(0,0,Tender.SternEye));

        // The keeper faces aft. A boot over the side can be felt at
        // the thwart before he can see its owner. The head turns towards
        // that quarter, never right round to track an unseen passenger.
        public struct Watch
        {
            int known, aboard;
            float look, pitch, hold, side; // radians, radians, seconds, sign
            bool ready;
            Vector3 eye;

            public void Eyes(in BoatPose boat, Vector3 eyes)
            {
                Point here = boat.Local(new Point(eyes.X,eyes.Z));
                eye = new Vector3(here.X,eyes.Y-boat.Sole,here.Z);
            }

            void Board(in BoatPose boat, IReadOnlyList<Sailor> crew, int carrier, in PropPose load)
            {
                int present = 0, feet = 0;
                for (int i = 0; i < crew.Count; ++i)
                {
                    var sailor = crew[i];
                    if (!sailor.Active) continue;
                    int bit = 1 << i;
                    present |= bit;
                    var at = sailor.Position;
                    if (!boat.Contains(at) || MathF.Abs(sailor.Y-boat.Floor(at)) > .19f) continue;
                    feet |= bit;
                    if (!sailor.Moving || (known & bit) == 0 || (aboard & bit) != 0) continue;
                    Point local = boat.Local(at);
                    bool gate = boat.Tick == 0 && MathF.Abs(local.Z) <= Tender.Gap && local.X > Tender.Landing;
                    bool bow = boat.Tick == Tender.Passage && local.Z >= Tender.Toe;
                    if (!gate && !bow) continue;
                    bool laden = i == carrier && load.Visible && at.Distance(load.At) <= Harbor.Reach &&
                        MathF.Abs(sailor.Y-load.Bottom) <= Harbor.Reach;
                    float duration = laden ? 1.15f : .68f;
                    if (hold >= duration) continue;
                    side = local.X >= 0 ? -1 : 1;
                    hold = duration;
                }
                known = present;
                aboard = feet;
            }

            public BodyInput Attend(Harbor harbor, in BoatPose boat, in Ride ride,
                IReadOnlyList<Sailor> crew, int carrier, in PropPose load, bool atBrake, float delta)
            {
                var input = Pose(boat,ride);
                if (delta < 0 || delta > .25f) this = default;
                float dt = Rules.Clamp(delta,0,.1f);
                float t = MathF.Min(boat.Tick,2*Tender.Passage-boat.Tick);
                bool free = t <= Tender.Released || t == Tender.Passage;
                if (!ready && !free) return input;
                // Relative bearing in radians, positive to his right.
                float target = MathF.Atan2(-input.Gaze.Dot(boat.Forward.Right),-input.Gaze.Dot(boat.Forward));
                float tilt = input.Pitch;
                if (!ready)
                {
                    look = target;
                    pitch = tilt;
                    ready = true;
                }
                const float azimuth = 2.85f, elevation = 1.83f; // rad/s
                if (!free)
                {
                    hold = 0;
                    known = 0;
                    if (MathF.Abs(target-look) <= azimuth*dt && MathF.Abs(tilt-pitch) <= elevation*dt)
                    {
                        ready = false;
                        return input;
                    }
                }
                else
                {
                    hold = MathF.Max(0,hold-dt);
                    Board(boat,crew,carrier,load);

                    // Track the low rail in a swell. Alongside there is no
                    // wave motion. The bar is in sight from the raised
                    // thwart. Lower the eyes to the hook as the boat drops.
                    if (t == Tender.Passage)
                    {
                        float freeboard = boat.Sole + ride.Heave + Tender.Capping - Harbor.Sea;
                        target = MathF.Atan2(-ride.Roll*Tender.LockX,freeboard);
                        tilt += ride.Pitch;
                    }
                    else if (eye.Y > 0)
                    {
                        var point = Hook(harbor,boat);
                        if (t == 0 && atBrake)
                        {
                            var lever = boat.Fit(harbor,Tender.Gear.BrakeBar);
                            point = BodyMotion.XYZ(lever.At,lever.Y);
                        }
                        Point local = boat.Local(new Point(point.X,point.Z));
                        Point aim = local-new Point(eye.X,eye.Z);
                        target = Rules.Clamp(MathF.Atan2(-aim.X,-aim.Z),-1.22f,1.22f);
                        tilt = MathF.Atan2(point.Y-boat.Sole-eye.Y,aim.Length);
                    }
                    if (hold > 0)
                    {
                        target += Rules.Clamp(side*1.235f-target,-.61f,.61f);
                        tilt += Rules.Clamp(.178f-tilt,-.27f,.27f);
                    }
                }
                look += Rules.Clamp(target-look,-azimuth*dt,azimuth*dt);
                pitch += Rules.Clamp(tilt-pitch,-elevation*dt,elevation*dt);
                input.Gaze = Point.Forward(input.Yaw+look);
                input.Pitch = pitch;
                return input;
            }
        }

        // A free hand starts on the seated thigh, clears the gunwale
        // and closes on the loom before it can take any weight.
        internal readonly struct Hold
        {
            public readonly Vector3 At;
            public readonly float Amount;
            public Hold(Vector3 at, float amount) { At = at; Amount = amount; }
            public Vector3 From(Vector3 rest) => Vector3.Lerp(rest, At, Amount) +
                Vector3.UnitY * (.464f*Amount*(1-Amount));
        }

        // Tender.Oar leaves the last eight ticks beside the pier free
        // after the blade has trailed. Accelerate and brake for one
        // tick each to keep the short reach out from the knee even.
        static float Alongside(float t)
        {
            t = Rules.Clamp(t,0,8);
            if (t < 1) return t*t/14;
            if (t > 7) return 1-(8-t)*(8-t)/14;
            return (t-.5f)/7;
        }

        public static BodyInput Pose(in BoatPose craft, in Ride ride)
        {
            var port = Tender.Oar(craft,-1);
            var starboard = Tender.Oar(craft,1);
            // Starboard is needed first to push away from the ship.
            // Both hands are free when the blades trail in their locks.
            float time = MathF.Min(craft.Tick, 2*Tender.Passage-craft.Tick);
            float berth = Alongside(Tender.Passage-time);
            float left = Rules.Ease((time-Tender.Released)/(.7f*Rules.Hz))*berth;
            float right = Rules.Ease((time-Tender.Clear)/(1.3f*Rules.Hz))*berth;
            float reach = MathF.Max(left,right);
            float look = (craft.HeadY > 0 ? 0 : -.98f)*(1-left) + .86f*(left-right) - .18f*(starboard.Working-port.Working);
            float lean = Rules.Clamp((Tender.Oarsman-.262f-(port.Grip.Z+starboard.Grip.Z)*.5f)*.336f,-.121f,.155f);
            Point feet = craft.World(new Point(0,Tender.Oarsman-.444f));
            var floor = FootSupport.Boat(craft,ride,feet);
            // Include the horizontal displacement of each raised grip
            // under roll and pitch, as for the mesh at the oarlock.
            var mount = TenderRig.Frame(TenderPart.Cutter,default,craft,ride);
            return new BodyInput(feet,floor.Y,craft.Yaw+MathF.PI,default,floor,floor)
            {
                Stint = Stint.Sit,
                Thwart = craft.World(new Point(0,Tender.Oarsman)),
                // He faces the transom. Port is in his right hand.
                PullLeft = new Hold(Grip(mount,starboard),left),
                PullRight = new Hold(Grip(mount,port),right),
                Lean = .041f+(lean-.041f)*reach,
                Gaze = Point.Forward(craft.Yaw+MathF.PI+look),
                Pitch = -.23f*(1-MathF.Min(left,right))-.073f*port.Drive
            };
        }

        static Vector3 Grip(in TenderRig mount, in Scull oar) =>
            mount.Position(BodyMotion.XYZ(oar.Grip,oar.GripY));
    }
}

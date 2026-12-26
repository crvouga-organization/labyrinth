using System;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // Available to motion and sound for the duration of one presentation frame.
    public readonly struct ViewFrame
    {
        public readonly PlaySnapshot Previous, Current;
        public readonly float Alpha, Clock;
        public readonly WildPassage Passage;
        public readonly double Seconds;
        public readonly int EyeSeat;
        public readonly Point Eye, Boat, Wind;
        public readonly float Height, Yaw, Pitch, Roll, Rain;
        public readonly PropPose Cargo, Ballast, Barrel;
        // How the launch lies on the swell. Everything aboard is lifted by it.
        // Contacts and reach stay with the level deck.
        public readonly Ride Ride;
        public readonly BoatPose Launch;

        public ViewFrame(PlaySnapshot previous, PlaySnapshot current, float alpha, Controls look, Preferences settings)
        {
            Previous = previous;
            Current = current;
            Alpha = alpha;
            Wind = previous.Wind + (current.Wind - previous.Wind) * alpha;
            Rain = previous.Rain + (current.Rain - previous.Rain) * alpha;
            Seconds = (previous.Tick + (current.Tick - previous.Tick) * (double)alpha) / Rules.Hz;
            int dayStep = (current.Clock - previous.Clock + Rules.Day) % Rules.Day;
            Clock = dayStep > 8 ? current.Clock : (previous.Clock + alpha * dayStep) % Rules.Day;
            Passage = new WildPassage(previous.Encounters, current.Encounters, dayStep > 8 ? 1 : alpha);
            var harbor = current.Island.Port.Harbor;
            if (harbor.Davits)
            {
                int period = 2*harbor.Crossing;
                int steps = (current.Phase-previous.Phase+period)%period;
                float tick = steps > 8 ? current.Phase : previous.Phase+steps*alpha;
                Launch = harbor.Passage(tick%period);
                Boat = Launch.Center;
            }
            else
            {
                Point start = harbor.Boat(previous.Phase);
                Boat = start + (harbor.Boat(current.Phase) - start) * alpha;
                Launch = new BoatPose(Boat, Harbor.Deck);
            }
            Ride = settings.DeckMotion <= 0 ? default : Ride.Between(default,
                harbor.Davits ? Waters.For(current.Island).Aboard(harbor, Launch, (float)Seconds, Rain) :
                Waters.For(current.Island).Aboard(Boat, LaunchLayout.HalfHull, Harbor.BoatHalfWidth,
                    (float)Seconds, Rain, Berth(harbor, Boat)), settings.DeckMotion * .01f);

            EyeSeat = Watching(current);
            var to = current.Crew[EyeSeat];
            var from = previous.Crew[EyeSeat];
            bool cut = EyeSeat != Watching(previous) || from.Life != to.Life ||
                       from.Position.Distance(to.Position) > 1 || MathF.Abs(from.Y - to.Y) > 1;
            float t = cut ? 1 : alpha;
            Eye = from.Position + (to.Position - from.Position) * t;
            // Ease the vertical rise of a step without filtering the player's look.
            float rise = to.Y - from.Y;
            Height = from.Y + rise * (MathF.Abs(rise) > 0.08f ? Rules.Ease(t) : t)
                + (to.Life == Condition.Down ? 0.56f : 1.60f);
            Yaw = look.Yaw;
            Pitch = look.Pitch;
            Roll = 0;

            float aboard = Support(harbor, from, previous.Phase) * (1 - t) + Support(harbor, to, current.Phase) * t;
            if (aboard > 0 && settings.DeckMotion > 0)
            {
                // A small cosmetic balance response, not a displacement of the
                // hull, cargo, contact or input ray. A launch yields more than a ship.
                float onLaunch = OnLaunch(harbor, from, previous.Phase) || OnLaunch(harbor, to, current.Phase) ? 1 : 0;
                float strength = aboard * settings.DeckMotion * 0.01f *
                    (0.42f + 0.58f * Rules.Clamp(Wind.Length / 12, 0, 1));
                float wave = (float)(Seconds % (Math.PI * 4));
                Height += 0.029f * strength * MathF.Sin(1.5f * wave);
                Roll = 0.013f * strength * MathF.Sin(wave + 0.5f);
                Pitch += 0.005f * strength * MathF.Cos(1.5f * wave);
                // Eyes go with the deck but keep the horizon steadier than it.
                Point off = Launch.Local(Eye), facing = Point.Forward(Yaw);
                Point ahead = new Point(facing.Dot(Launch.Forward.Right),facing.Dot(Launch.Forward));
                Height += onLaunch * Ride.Lift(off);
                Pitch += onLaunch * .3f * (Ride.Pitch * ahead.Z - Ride.Roll * ahead.X);
                Roll += onLaunch * .3f * (Ride.Roll * ahead.Z + Ride.Pitch * ahead.X);
            }

            var launch = Launch;
            Ride ride = Ride;
            PropPose Lifted(PropPose pose)
            {
                Point off = launch.Local(pose.At);
                bool rides = pose.Visible && launch.Contains(pose.At) &&
                             MathF.Abs(pose.Bottom - launch.Floor(pose.At)) < 1.6f;
                return rides ? new PropPose(pose.At, pose.Bottom + ride.Lift(off), pose.Yaw) : pose;
            }
            Cargo = previous.Grip == current.Grip && previous.Holder == current.Holder
                ? Interpolate(previous.Cargo, current.Cargo, alpha) : current.Cargo;
            Cargo = Lifted(Cargo);
            Ballast = Interpolate(previous.Ballast, current.Ballast, alpha);
            Barrel = Lifted(Interpolate(previous.Barrel, current.Barrel, alpha));
        }

        // The deck, seat and bunk have already moved the body. Keep the
        // player's aim and level horizon through the turn onto a pillow.
        // Follow the eyes fully by mid-settle, before a lower bunk slides
        // under the board above it. Walking keeps the steady standing eye.
        internal ViewFrame(in ViewFrame upright, float weight, System.Numerics.Vector3 eyes)
        {
            this = upright;
            Eye += (new Point(eyes.X, eyes.Z) - Eye) * weight;
            Height += (eyes.Y - Height) * weight;
        }

#if !UNITY_5_3_OR_NEWER || (LABYRINTH_VALIDATION && UNITY_WEBGL && !UNITY_EDITOR)
        // Preserve both borrowed snapshots, interpolation, clock and contacts.
        // Only presentation observes this eye. No crew member wears the lens.
        internal ViewFrame(in ViewFrame seat, in AtlasPilot.Sight lens)
        {
            this = seat;
            EyeSeat = -1;
            Eye = lens.Eye;
            Height = lens.Height;
            Yaw = lens.Yaw;
            Pitch = lens.Pitch;
            Roll = 0;
        }

        // The same view of two snapshots with more actors in them.
        internal ViewFrame(in ViewFrame seat, PlaySnapshot previous, PlaySnapshot current)
        {
            this = seat;
            Previous = previous;
            Current = current;
        }
#endif

        // Metres the launch lifts whatever stands on it here.
        public float Lift(Point at, float bottom)
        {
            return MathF.Abs(bottom - Launch.Floor(at)) <= .32f && Launch.Contains(at) ?
                Ride.Lift(Launch.Local(at)) : 0;
        }

        public float Blend(float from, float to) => from + (to - from) * Alpha;

        public float? CrewCycle(int seat)
        {
            byte a = Previous.Crew[seat].FootPhase, b = Current.Crew[seat].FootPhase;
            if (b == 0) return null;
            if (Current.Tick != Previous.Tick + 1) return Walking.Unpack(b);
            return Walking.Blend(a == 0 ? 0.25f : Walking.Unpack(a), Walking.Unpack(b), Alpha);
        }

        public Sailor SailorAt(int seat, out Point relativeVelocity)
        {
            Sailor from = Previous.Crew[seat], to = Current.Crew[seat];
            relativeVelocity = default;
            Point delta = to.Position - from.Position;
            if (!from.Online || from.Life != to.Life || delta.Length > 1 || MathF.Abs(to.Y - from.Y) > 1) return to;
            if (to.Moving && Current.Tick > Previous.Tick)
            {
                var harbor = Current.Island.Port.Harbor;
                if (OnLaunch(harbor, from, Previous.Phase) && OnLaunch(harbor, to, Current.Phase))
                    delta -= harbor.Passage(Previous.Phase).DriftTo(harbor.Passage(Current.Phase), from.Position);
                relativeVelocity = delta * (Rules.Hz / (float)(Current.Tick - Previous.Tick));
            }
            var pose = Interpolate(new PropPose(from.Position, from.Y, from.Yaw),
                                   new PropPose(to.Position, to.Y, to.Yaw), Alpha);
            to.Position = pose.At;
            to.Y = pose.Bottom + Lift(pose.At, pose.Bottom);
            to.Yaw = pose.Yaw;
            to.Pitch = Blend(from.Pitch, to.Pitch);
            return to;
        }

        static float Berth(Harbor harbor, Point boat) =>
            1 - Rules.Ease(MathF.Min(boat.Distance(harbor.Boat(0)), boat.Distance(harbor.Boat(harbor.Crossing))) / 7);

        static bool OnLaunch(Harbor harbor, Sailor sailor, int phase) =>
            harbor.OnBoat(sailor.Position,phase) && MathF.Abs(sailor.Y - harbor.BoatStanding(sailor.Position,phase)) <= .32f;

        public static PropPose Interpolate(PropPose from, PropPose to, float t)
        {
            if (!from.Visible || !to.Visible || from.At.Distance(to.At) > 1 || MathF.Abs(from.Bottom - to.Bottom) > 1)
                return to;
            float delta = to.Yaw - from.Yaw;
            float angle = MathF.Atan2(MathF.Sin(delta), MathF.Cos(delta));
            return new PropPose(from.At + (to.At - from.At) * t,
                from.Bottom + (to.Bottom - from.Bottom) * t, from.Yaw + angle * t);
        }

        static float Support(Harbor harbor, Sailor sailor, int phase)
        {
            if (harbor.OnShip(sailor.Position))
            {
                float bearing = ShipLayout.Bearing(sailor.Position - harbor.Ship, sailor.Y);
                return MathF.Abs(sailor.Y - bearing) <= .32f ? .58f : 0;
            }
            return OnLaunch(harbor,sailor,phase) ? 1 : 0;
        }

        public static int Watching(PlaySnapshot view)
        {
            if (view.Crew[view.Seat].Life == Condition.Dead)
                for (int i = 0; i < view.Crew.Count; i++)
                    if (view.Crew[i].Active) return i;
            return view.Seat;
        }

        // An accepted reach belongs to the receiver and is visible to every
        // viewer, including a survivor's spectator. Offers stay private.
        public static float ReachProgress(PlaySnapshot previous, PlaySnapshot current, float alpha, int seat)
        {
            if (seat != current.ReachingSeat || (uint)seat >= current.Crew.Count || !current.Crew[seat].Active ||
                current.Won || current.Wipe || !current.Cargo.Visible ||
                current.ReachTicks <= 0 || current.ReachTicks >= Harbor.ReachDuration ||
                current.Grip != Grip.Free && current.Grip != Grip.Resident &&
                (current.Grip != Grip.Player || current.Holder == seat)) return 0;
            int ticks = current.ReachTicks;
            int from = previous.ReachingSeat == seat ? previous.ReachTicks : 0;
            // After a restore or skipped observations, pick up at the admitted
            // phase instead of playing back a new reach from the beginning.
            if (from != ticks - 1 || current.Tick != previous.Tick + 1) from = ticks;
            return (from + (ticks - from) * alpha) / Harbor.ReachDuration;
        }
    }
}

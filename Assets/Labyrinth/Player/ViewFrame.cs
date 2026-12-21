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
            var harbor = new Harbor(current.Island.Port.Landing);
            Point start = harbor.Boat(previous.Phase);
            Boat = start + (harbor.Boat(current.Phase) - start) * alpha;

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
                float strength = aboard * settings.DeckMotion * 0.01f *
                    (0.42f + 0.58f * Rules.Clamp(Wind.Length / 12, 0, 1));
                float wave = (float)(Seconds % (Math.PI * 4));
                Height += 0.029f * strength * MathF.Sin(1.5f * wave);
                Roll = 0.013f * strength * MathF.Sin(wave + 0.5f);
                Pitch += 0.005f * strength * MathF.Cos(1.5f * wave);
            }

            Cargo = previous.Grip == current.Grip && previous.Holder == current.Holder
                ? Interpolate(previous.Cargo, current.Cargo, alpha) : current.Cargo;
            Ballast = Interpolate(previous.Ballast, current.Ballast, alpha);
            Barrel = Interpolate(previous.Barrel, current.Barrel, alpha);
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
                var harbor = new Harbor(Current.Island.Port.Landing);
                if (OnLaunch(harbor, from, Previous.Phase) && OnLaunch(harbor, to, Current.Phase))
                    delta -= harbor.Boat(Current.Phase) - harbor.Boat(Previous.Phase);
                relativeVelocity = delta * (Rules.Hz / (float)(Current.Tick - Previous.Tick));
            }
            var pose = Interpolate(new PropPose(from.Position, from.Y, from.Yaw),
                                   new PropPose(to.Position, to.Y, to.Yaw), Alpha);
            to.Position = pose.At;
            to.Y = pose.Bottom;
            to.Yaw = pose.Yaw;
            to.Pitch = Blend(from.Pitch, to.Pitch);
            return to;
        }

        static bool OnLaunch(Harbor harbor, Sailor sailor, int phase) =>
            MathF.Abs(sailor.Y - Harbor.Deck) <= 0.32f && harbor.OnBoat(sailor.Position, phase);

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
            if (MathF.Abs(sailor.Y - Harbor.Deck) > 0.32f) return 0;
            if (harbor.OnBoat(sailor.Position, phase)) return 1;
            return harbor.OnShip(sailor.Position) ? 0.58f : 0;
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

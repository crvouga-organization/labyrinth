using Labyrinth.Audio;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Player
{
    internal static class ContactSource
    {
        // As with a falling pot, identify the confirmed crossing by
        // its position. The listener can receive it several ticks late.
        internal static bool Blade(PlaySnapshot view, in AcousticScene scene, in PlayContact hit, out SoundContact sound)
        {
            sound = default;
            var plan = view.HuntPlan;
            if (hit.Kind != ContactKind.Click || hit.Source != -1 || plan == null || plan.Edition < 3) return false;
            for (int i = 0; i < plan.Hazards.Count; ++i)
            {
                var h = plan.Hazards[i];
                if (h.Kind != HazardKind.Axe || !h.At.Equals(hit.At) || h.Y + Hazard.EdgeOver != hit.Y) continue;
                bool screened = view.Hunt != null &&
                    plan.Built.Crosses(scene.Listener, scene.Y, hit.At, hit.Y, view.Hunt, view.Hunt.Ticks);
                sound = new SoundContact(Cue.Blade, hit.At, hit.Y, hit.Loudness, hit.Sequence,
                    obstruction: screened ? .38f : 0, tone: (byte)Round(10 * h.BladeSpeed));
                return true;
            }
            return false;
        }

        // The bridge preserves the exact XYZ and whether anyone caused
        // the blow. Do not consult the current beat: a contact can arrive
        // later than the frames that saw the crock leave the window.
        internal static bool Crockery(PlaySnapshot view, in AcousticScene scene, in PlayContact hit, out SoundContact sound)
        {
            sound = default;
            RunPlan plan = view.HuntPlan;
            if (hit.Kind != ContactKind.Impact || hit.Source != -1 || plan == null || plan.Edition < 3) return false;
            for (int i = 0; i < plan.Hazards.Count; i++)
            {
                var h = plan.Hazards[i];
                if (h.Kind != HazardKind.Window || !h.At.Equals(hit.At) || h.BrokenAt != hit.Y) continue;
                // Timber muffles the sound around a corner. The district
                // mix still checks stonework, distance and the listener.
                bool screened = view.Hunt != null &&
                    plan.Built.Crosses(scene.Listener, scene.Y, hit.At, hit.Y, view.Hunt, view.Hunt.Ticks);
                sound = new SoundContact(Cue.Break, hit.At, hit.Y, 1.2f, hit.Sequence, obstruction: screened ? .38f : 0);
                return true;
            }
            return false;
        }

        // Resident IDs overlap seat numbers in the shared event stream.
        // Compare the two actual emitters in metres at the height of the
        // named contact, regardless of the listener's seat or camera.
        internal static bool Actor(PlaySnapshot view, in ActorPose actor, in PlayContact hit)
        {
            if (hit.Source != actor.Id) return false;
            if ((uint)hit.Source >= (uint)view.Crew.Count) return true;
            var sailor = view.Crew[hit.Source];
            if (!sailor.Online) return true;

            float dy = hit.Y - actor.Body.Bottom;
            float crew = hit.Y - sailor.Y;
            float actorDistance = (hit.At - actor.Body.At).Squared + dy * dy;
            if (hit.Kind == ContactKind.Voice)
            {
                // A call can come from a resident's position or their
                // mouth, which moves back over the bench when sitting.
                Point mouth = actor.Body.At;
                float height = 1.4f;
                if (actor.Pose is DayLife.Drinking or DayLife.Sitting &&
                    actor.Appearance is ResidentAppearance who && view.Island != null &&
                    DiningPlace.AtTable(view.Island, mouth, actor.Body.Bottom, out var place))
                {
                    mouth = place.Seat;
                    height = TableSetting.Voice(place, who.Height);
                }
                dy -= height;
                actorDistance = Min(actorDistance, (hit.At - mouth).Squared + dy * dy);
                crew -= 1.5f;
            }
            return (hit.At - sailor.Position).Squared + crew * crew > actorDistance;
        }

        internal static int Seat(PlaySnapshot view, in PlayContact hit)
        {
            if ((uint)hit.Source >= (uint)view.Crew.Count || !view.Crew[hit.Source].Online) return -1;
            var actors = view.Actors;
            for (int i = 0; i < actors.Count && actors[i].Id <= hit.Source; ++i)
                if (Actor(view, actors[i], hit)) return -1;
            return hit.Source;
        }
    }
}

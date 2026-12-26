using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Player
{
    // Resident IDs overlap seat numbers in the shared event stream.
    // Compare the two actual emitters in metres at the height of the
    // named contact, regardless of the listener's seat or camera.
    internal static class ContactSource
    {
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

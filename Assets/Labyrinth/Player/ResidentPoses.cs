using System;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    // Only the player's view. The room still moves the resident, senses
    // contacts and advances the work at its normal rate.
    internal struct ResidentPoses
    {
        const float Tools = 45; // metres at which a mug or a broom can still be made out
        float owed;
        Vector3 position, offset;

        public static bool ShowsTools(Point at, Point eye) => (at - eye).Squared <= Tools * Tools;

        // A pose sets the sideways sway and lift of the hips relative to
        // the support. Keep that offset between solves while the support
        // follows the same interpolated track as on a fully posed frame.
        static Vector3 At(in PropPose pose) => new Vector3(pose.At.X, pose.Bottom, pose.At.Z);

        public void Anchor(in PropPose pose, Vector3 pelvis)
        {
            position = At(pose);
            offset = pelvis - position;
        }

        public bool Follow(in PropPose pose, out Vector3 pelvis)
        {
            var next = At(pose);
            pelvis = next + offset;
            if (next == position) return false;
            position = next;
            return true;
        }

        public bool Due(in ActorPose actor, float dt, int frame, bool carrying, bool near,
                        bool unseen, bool betweenPoses, out float seconds)
        {
            // Behind a hill, catch up every fourth frame. In view, only
            // save a solve the rig already holds, beyond all foot shadows
            // and hand props. Never defer a handoff or a lifted cup.
            bool hold = unseen ? (frame + actor.Id) % 4 != 0
                : betweenPoses && !near && owed == 0 && dt <= .04f;
            if (hold && !carrying && (actor.Pose != DayLife.Drinking || actor.Phase == 0))
            {
                owed += dt;
                seconds = 0;
                return false;
            }
            seconds = MathF.Min(.1f, owed + dt);
            owed = 0;
            return true;
        }
    }
}

using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Motion;

namespace Labyrinth.Player
{
    // What a hunt has done to one body: how much it hurts, where the last
    // blow came from, a dodge, and a friend on the ground. All of it is read
    // from what the room already sends to everybody.
    internal struct HuntBody
    {
        // A dodge covers its ground in nine ticks. Coming up takes six more.
        internal const int Over = RunRules.DodgeTicks + 6;
        const float Tend = 1.55f;

        byte health;
        bool known;
        float since;
        Point way;

        public void Observe(IReadOnlyList<Sailor> crew, int seat, Vital v, float alpha, float dt, ref BodyInput input)
        {
            since += dt;
            if (known && v.Health < health)
            {
                // Thrown back the way it pushes, or doubled up by what has no side.
                way = v.Push.Squared > .01f ? v.Push.Unit : -Point.Forward(input.Yaw) * .6f;
                way *= Rules.Clamp(.45f + .2f * (health - v.Health), 0, 1);
                since = 0;
            }
            health = v.Health;
            known = true;
            if (input.Life != Condition.Awake) return;
            input.Hurt = Pain(v.Health, v.Most);
            if (since < .5f) input.Blow = way * (Rules.Ease(since / .05f) * MathF.Exp(-7 * since));
            int age = RunRules.DodgeRest - v.DodgeWait;
            if (v.DodgeWait > 0 && age < Over && v.Dash.Squared > 0)
            {
                input.Dodge = Rules.Clamp((age + alpha) / Over, .001f, 1);
                input.Dash = v.Dash;
            }
            else input.Kneel = v.Swing > 0 ? 0 : Helping(crew, seat, input);
        }

        // Nothing shows until half the hearts are gone.
        internal static float Pain(int health, int most) =>
            most <= 0 ? 0 : Rules.Clamp((.56f - health / (float)most) / .42f, 0, 1);

        // Somebody who stands still and looks at a fallen friend within reach
        // goes down on one knee beside them.
        static float Helping(IReadOnlyList<Sailor> crew, int seat, in BodyInput input)
        {
            if (input.Velocity.Squared > .0025f || input.Handles.Active || input.LoadKg > 0) return 0;
            var forward = Point.Forward(input.Yaw);
            for (int i = 0; i < crew.Count; i++)
            {
                var friend = crew[i];
                if (i == seat || !friend.Online || friend.Life != Condition.Down) continue;
                Point there = friend.Position - input.Position;
                if (there.Squared < Tend * Tend && MathF.Abs(friend.Y - input.Bottom) < .5f && there.Unit.Dot(forward) > .6f) return .22f;
            }
            return 0;
        }
    }
}

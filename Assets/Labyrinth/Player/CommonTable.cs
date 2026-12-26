using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Rendering;

namespace Labyrinth.Player
{
    // A cup belongs to its setting. An absent guest leaves the same
    // empty cup on the board. A visible hand moves that one cup.
    internal sealed class CommonTable
    {
        readonly TableSetting[] places;
        readonly DayLife.Held[] empty, cups;
        public ReadOnlySpan<DayLife.Held> Cups => cups;

        public CommonTable(IIsland island)
        {
            var set = new List<TableSetting>();
            if (island is ISettlement town)
                for (int i = 0; i < town.Homes.Count; ++i)
                {
                    if (town.Homes[i].Work != Trade.Inn || !Interior.TryGet(island, i, out var room) ||
                        !room.Loft.Built) continue;
                    for (int k = 0; k < DiningPlace.Count; ++k)
                        set.Add(new TableSetting(new DiningPlace(room, k), room.Floor));
                }
            places = set.ToArray();
            empty = new DayLife.Held[places.Length];
            cups = new DayLife.Held[places.Length];
            for (int j = 0; j < places.Length; j++)
            {
                var p = places[j];
                var at = new Vector3(p.Cup.X, p.Level + TableSetting.HalfCup, p.Cup.Z);
                empty[j] = Cup(at, -new Vector3(p.Inward.X, 0, p.Inward.Z), Vector3.UnitY, false);
            }
            Set();
        }

        static DayLife.Held Cup(Vector3 at, Vector3 x, Vector3 y, bool water)
        {
            Vector3 z = Vector3.Cross(x, y);
            var frame = new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0,
                                      z.X, z.Y, z.Z, 0, at.X, at.Y, at.Z, 1);
            return new DayLife.Held(water ? Chattel.Water : Chattel.Beaker, frame);
        }

        public static bool Listening(in BodyInput input) =>
            input.Sip == 0 && (input.Dining.Height > 0 || input.Work.LookingUp);

        // A guest looks from the bench with feet in the aisle.
        // Resolve only the neighbour they addressed.
        public static void Listen(ref BodyInput input, float height, Point feet, float bottom,
                                  float neighbour, byte pose, IIsland island)
        {
            if (MathF.Abs(bottom - input.Bottom) > .14f || input.Sip > 0) return;
            bool seated = pose is DayLife.Sitting or DayLife.Drinking;
            var place = input.Dining;
            float rise;
            if (place.Height > 0)
            {
                if (seated)
                {
                    // Two places on this bench have the same offset.
                    if ((place.At + input.Gaze).Distance(feet) >= .086f) return;
                    rise = TableSetting.Eyes(place, bottom, neighbour) - TableSetting.Eyes(place, input.Bottom, height);
                }
                else
                {
                    if (pose != DayLife.Greeting || (place.Seat + input.Gaze).Distance(feet) >= .086f) return;
                    rise = TableSetting.StandingEyes(bottom, neighbour) - TableSetting.Eyes(place, input.Bottom, height);
                }
            }
            else
            {
                if (!input.Work.LookingUp || !seated || (input.Position + input.Gaze).Distance(feet) >= 1 ||
                    !DiningPlace.AtTable(island, feet, bottom, out place) ||
                    (input.Position + input.Gaze).Distance(place.Seat) >= .086f) return;
                rise = TableSetting.Eyes(place, bottom, neighbour) - TableSetting.StandingEyes(input.Bottom, height);
            }
            input.Pitch = MathF.Atan2(rise, input.Gaze.Length);
        }

        public void Set() => Array.Copy(empty, cups, empty.Length);

        public void Observe(in BodyPose body, in BodyInput input)
        {
            if (input.Dining.Height == 0 || body.Tool.Hand == 0) return;
            var place = new TableSetting(input.Dining, input.Bottom);
            for (int i = 0; i < places.Length; ++i)
                if (places[i].Cup.Equals(place.Cup))
                {
                    cups[i] = Cup(body.Tool.At, body.Tool.Handle, body.Tool.Axis,
                                  input.Sip > .09f && input.Sip < .52f);
                    return;
                }
        }
    }
}

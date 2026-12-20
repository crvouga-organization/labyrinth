using System;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Tests.Journey
{
    internal sealed partial class JourneyDriver
    {
        // Press straight into the nearest working resident. Their dressed
        // footprint, not the capsule alone, bounds the approach. Keep the
        // working day: the same checkpoint with the sailor standing still is
        // the control, and a worker far from both must not notice either.
        internal readonly struct ResidentPress
        {
            internal readonly int Id, Ticks;
            internal readonly float Closest, Floor;
            internal ResidentPress(int id, int ticks, float closest, float floor)
            {
                Id = id;
                Ticks = ticks;
                Closest = closest;
                Floor = floor;
            }
        }

        static bool Working(in Resident r) =>
            r.Job != Job.Sleep && r.Errand != Errand.Bed && r.Load != Goods.Tideglass;

        // Working residents in order of distance. One behind a counter or a
        // wall is a different test: the press only counts when it can meet.
        System.Collections.Generic.List<int> WorkersByDistance(float range)
        {
            var span = life.Village.Residents;
            var gaps = new float[span.Length];
            var order = new System.Collections.Generic.List<int>();
            for (int i = 0; i < span.Length; i++)
            {
                gaps[i] = span[i].Position.Distance(Here);
                if (Working(span[i]) && MathF.Abs(span[i].Y - game[0].Y) < 1.2f && gaps[i] < range) order.Add(i);
            }
            order.Sort((x, y) => gaps[x].CompareTo(gaps[y]));
            return order;
        }

        ResidentPress PressResident(int id, int ticks, int reloadAt)
        {
            var town = life.Village;
            float floor = StreetPassage.Radius(town.Residents[id]) + Mechanics.SailorRadius;
            float closest = float.MaxValue;
            Point before = town.Residents[id].Position;
            for (int tick = 0; tick < ticks; tick++)
            {
                Point at = life.Village.Residents[id].Position;
                Point toward = at - Here;
                Point move = toward.Length > .02f ? toward.Unit : default;
                Step(Approach(0, move, toward));
                var r = life.Village.Residents[id];
                float d = Here.Distance(r.Position);
                closest = MathF.Min(closest, d);
                Check(d >= floor - .006f, $"walked into resident {id}: {d:F3} m between centres, footprint {floor:F3} m");
                Check(r.Position.Distance(before) < .12f, $"resident {id} jumped {r.Position.Distance(before):F3} m in one tick");
                before = r.Position;
                if (tick == reloadAt) Reload();
            }
            return new ResidentPress(id, ticks, closest, floor);
        }

        // Stand two metres off on the visitor's own side of a worker, as a
        // player would approach, then press. False when a fitting is in the
        // way or the worker walked off: that candidate says nothing.
        bool Meets(Passages map, int id, out Point stand)
        {
            Point at = life.Village.Residents[id].Position;
            stand = at + (Here - at).Unit * 2.2f;
            try { map.Route(game, stand, 0); }
            catch (System.IO.InvalidDataException) { return false; }
            using var probe = Fork();
            try { probe.Route(stand, map: map); }
            catch (System.IO.InvalidDataException) { return false; }
            if (life.Village.Residents[id].Position.Distance(probe.Here) > 6) return false;
            int met = 0;
            for (int i = 0; i < 4 * Rules.Hz && met == 0; i++)
            {
                var r = probe.life.Village.Residents[id];
                probe.Step(probe.Approach(0, (r.Position - probe.Here).Unit, r.Position - probe.Here));
                if (probe.Here.Distance(probe.life.Village.Residents[id].Position) < StreetPassage.Radius(r) +
                    Mechanics.SailorRadius + .05f) met = 1;
            }
            return met == 1;
        }

        // Fork twice at one tick: press, and stand idle. Everything not owed
        // to the contact must match, including a worker out of earshot.
        internal string CheckResidentPassage(Passages map, float range = 12)
        {
            int id = -1, waited = 0;
            Point stand = default;
            for (; id < 0 && waited < 90; waited++)
            {
                stage = "Wait for a worker we can reach";
                foreach (int c in WorkersByDistance(range))
                    if (Meets(map, c, out stand)) { id = c; break; }
                if (id >= 0) break;
                for (int t = 0; t < Rules.Hz; t++) Step();
            }
            Check(id >= 0, $"no resident within {range:F1} m could be reached in 90 s");
            stage = $"Walk up to resident {id}";
            Route(stand, map: map);
            using var pressed = Fork();
            using var idle = Fork();
            pressed.stage = idle.stage = $"Press resident {id}";
            const int Hold = 6 * Rules.Hz;
            var near = pressed.PressResident(id, Hold, Hold / 2);
            for (int tick = 0; tick < Hold; tick++) idle.Step();
            var worker = pressed.life.Village.Residents[id];
            var control = idle.life.Village.Residents[id];
            pressed.Check(near.Closest < near.Floor + .20f,
                $"never met resident {id}, closest {near.Closest:F3} m, footprint {near.Floor:F3} m");
            pressed.Check(worker.Occupation == control.Occupation && worker.Home.Bed.Equals(control.Home.Bed) &&
                worker.Identity.Height == control.Identity.Height, "contact changed who the resident is");
            pressed.Check(pressed.game[0].Purse == idle.game[0].Purse && pressed.game[0].Credit == idle.game[0].Credit,
                "bumping a worker changed the purse");
            int distant = 0;
            var residents = life.Village.Residents;
            for (int i = 0; i < residents.Length; i++)
            {
                if (i == id || residents[i].Position.Distance(Here) < 12 + Hold * .06f) continue;
                pressed.Check(pressed.life.Village.Residents[i].Position.Equals(idle.life.Village.Residents[i].Position),
                    $"distant resident {i} reacted to a press on {id}");
                distant++;
            }
            return $"resident {id} {worker.Occupation} {worker.Job}, closest {near.Closest * 1000:F0} mm of {near.Floor * 1000:F0}, " +
                $"{worker.Position.Distance(control.Position):F2} m from the idle control, {distant} distant unchanged, " +
                $"waited {waited} s";
        }
    }
}

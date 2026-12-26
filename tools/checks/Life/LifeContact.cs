using System;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void LifeSight(FieldIsland map)
        {
            var v = new Village(map);
            var noSeats = Array.Empty<Sailor>();
            while (v.Tick < 30 * Rules.Hz)
            {
                LifeTick(map, v, noSeats);
                Resident passer = v.Residents[5];
                if (passer.Job != Job.Walk || passer.Errand == Errand.Leave ||
                    passer.Position.Distance(passer.Home.Approach) > 1 || passer.Home.Inside(passer.Position)) continue;
                var behind = new[] { LifeWitness(map, passer.Home.Door - passer.Home.Outward * 5.6f) };
                var nearby = new[] { LifeWitness(map, passer.Position + passer.Home.Outward * 2.5f) };
                var quiet = Reload(map, v);
                var hidden = Reload(map, v);
                var heard = Reload(map, v);
                var voice = Reload(map, v);
                var absent = Reload(map, v);
                var shout = new[] { new Command(1, default, 0, action: Verb.Call) };
                LifeTick(map, hidden, behind, shout);
                LifeTick(map, quiet, behind);
                LifeTick(map, heard, nearby, shout);
                nearby[0].Voice = 68;
                LifeTick(map, voice, nearby);
                nearby[0].Online = false;
                LifeTick(map, absent, nearby, shout);
                Require(behind[0].Position.Distance(passer.Position) < 9 &&
                        hidden.Residents[5].Equals(quiet.Residents[5]) && hidden.Residents[5].Job != Job.Startled &&
                        heard.Residents[5].Job == Job.Startled && heard.Residents[5].Equals(voice.Residents[5]) &&
                        absent.Residents[5].Job != Job.Startled, "hearing, wall or inactive seat");
                return;
            }
            Require(false, "no exposed commuter at the doorway");
        }

        static void LifeLoad(FieldIsland map)
        {
            var v = new Village(map);
            var noSeats = Array.Empty<Sailor>();
            // Offer the weight on a homeward step. Fork each offer from
            // the quiet day so a different passer-by who sees it first
            // cannot be mistaken for the worker on the measured return.
            int id = -1, approach = 0;
            while (v.Tick < Rules.Dusk && id < 0)
            {
                ulong next = v.Tick + 1;
                foreach (var worker in v.Residents)
                {
                    if (worker.Errand != Errand.Return || worker.Job != Job.Walk || worker.Curiosity < 8 ||
                        worker.Position.Distance(worker.Home.Approach) < 8 || (next + (ulong)worker.Id * 3) % 7 != 0)
                        continue;
                    Point cargo = worker.Position + Point.Forward(worker.Yaw) * 0.50f;
                    var sight = new CargoObservation(cargo, map.Sample(cargo).Y + Harbor.CargoHalfHeight, Grip.Free);
                    var offer = Reload(map, v);
                    // Leave the same weight on the ground while a walker
                    // brakes. A full stride cannot turn into an instant
                    // stationary grip. Keep the undisturbed day separate.
                    for (int step = 0; step < 2 * Rules.Hz && offer.Claimant < 0; ++step)
                    {
                        ulong tick = offer.Tick + 1;
                        int clock = Crew.NextClock(offer.Clock, tick, map.Climate.DaylightHours);
                        offer.Step(tick, clock, noSeats, default, sight);
                    }
                    if (offer.Claimant < 0) continue;
                    var taker = offer.Residents[offer.Claimant];
                    Require(taker.Load == Goods.None && taker.Position.Distance(cargo) <= 0.56f &&
                            taker.Speed < .115f, "remote, moving or occupied cargo claim");
                    if (taker.Id != worker.Id) continue;
                    approach = (int)(offer.Tick - v.Tick);
                    v = offer;
                    id = taker.Id;
                    break;
                }
                if (id < 0) LifeTick(map, v, noSeats);
            }
            Require(id >= 0, "no local, in-reach cargo claim");
            var carrier = v.Residents[id];
            var light = Reload(map, v);
            var heavy = Reload(map, v);
            int lightArrival = 0, heavyArrival = 0, strokes = 0, loadedStrokes = 0;
            float lightPressure = 0, heavyPressure = 0, lightSpeed = 0, heavySpeed = 0, slope = 0;
            for (int t = 1; t <= 160 * Rules.Hz && (lightArrival == 0 || heavyArrival == 0); t++)
            {
                LifeTick(map, light, noSeats);
                Resident r = heavy.Residents[id];
                var grip = new CargoObservation(r.Position + Point.Forward(r.Yaw) * 0.50f, r.Y + Harbor.GripHeight,
                                               Grip.Resident, id);
                heavy.Step(light.Tick, light.Clock, noSeats, default, grip);
                Resident a = light.Residents[id], b = heavy.Residents[id];
                if (t == 15) heavy = Reload(map, heavy);
                Require(b.Load == Goods.Tideglass && b.LoadKg == Harbor.CargoKg && !b.InBed, "lost supported load");
                if (a.Position.Distance(carrier.Home.Approach) <= 0.50f && lightArrival == 0) lightArrival = t;
                if (b.Position.Distance(carrier.Home.Approach) <= 0.50f && heavyArrival == 0) heavyArrival = t;
                if (lightArrival == 0)
                {
                    lightPressure = MathF.Max(lightPressure, a.Pressure);
                    lightSpeed = MathF.Max(lightSpeed, a.Speed);
                    foreach (var e in light.Events)
                        if (e.Source == Source.Resident && e.Id == id && e.Cue == LifeCue.Step) strokes++;
                }
                if (heavyArrival == 0)
                {
                    heavyPressure = MathF.Max(heavyPressure, b.Pressure);
                    heavySpeed = MathF.Max(heavySpeed, b.Speed);
                    slope = MathF.Max(slope, MathF.Abs(b.Slope));
                    foreach (var e in heavy.Events)
                        if (e.Source == Source.Resident && e.Id == id && e.Cue == LifeCue.Step)
                        {
                            Require(e.Amount == (int)Harbor.CargoKg && e.Surface == b.Motion.Surface,
                                    "loaded contact used the wrong surface or weight");
                            loadedStrokes++;
                        }
                }
            }
            Console.WriteLine($"resident {id} claimed after {approach} ticks, same walk 0/16 kg, arrivals +{lightArrival}/+{heavyArrival}, " +
                $"speed {lightSpeed:F2}/{heavySpeed:F2} m/s, support {lightPressure:F2}/{heavyPressure:F2}, " +
                $"steps {strokes}/{loadedStrokes}, max grade {slope:F2}");
            Require(lightArrival > 0 && heavyArrival > lightArrival && lightSpeed > heavySpeed &&
                    heavyPressure > lightPressure && strokes > 0 && loadedStrokes > strokes && slope > 0.02f,
                    "weight failed to change the physical walk");
            LifeTick(map, heavy, noSeats);
            Require(heavy.Residents[id].LoadKg == 0 && heavy.Claimant < 0, "grip release or immediate remote claim");
        }
    }
}

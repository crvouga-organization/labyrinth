using System;
using Labyrinth.Checks.Journey;
using Labyrinth.Audio;
using Labyrinth.Player;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        // Walk the full ramp in small 30 Hz inputs. The starting store is
        // accessible without a key or a climb command. Keep the same body
        // as we remount on each revolution and come back down.
        static void TowerWalk(SurveyedIsland w, QuayFitting light, MotionFrame frame, SurveyContacts contacts, ContactReport report)
        {
            Point c = light.Center;
            DistrictChecks.WatchRoom(w, light);
            var sound = new RoomSound(w);
            var reach = new SpearSpace(w);
            float store = light.Datum + LightStation.Floor;
            Require(sound.Step(c, store, 1, 0, out var stone) && stone.Surface == Footing.Stone, "Oil store footing");
            for (int i = 0; i < LightStation.Steps; i += LightStation.PerTurn)
            {
                Point p = c + LightStation.Radial(i + 4.5f) * LightStation.Pace;
                float top = light.Datum + LightStation.Nosing(i + 4);
                Require(sound.Step(p, top, 1, 21, out var boot) && boot.Surface == Footing.Timber,
                    "A wooden tread played the ground below it");
                Require(!reach.InSight(p,top+.3f,p,top-.3f) && reach.InSight(p,top+.3f,p,top+1.5f) &&
                        light.Blocks(p,top+.3f,p,top-.3f,0,0) && !light.Blocks(p,top+.3f,p,top+1.5f,0,0),
                    $"Open tread or obstructed stair on turn {i/LightStation.PerTurn}");
            }
            Point edge = c + LightStation.Post(2);
            float watch = light.Datum + LightStation.Watch;
            Require(light.Blocks(edge,watch+.2f,edge,watch+.5f,0,0) &&
                    !light.Blocks(edge,watch+1.2f,edge,watch+1.5f,0,0), "Missing landing guard or sight over it");
            Body keeper = new Body(c, light.Datum + LightStation.Floor);
            const float r = Mechanics.SailorRadius, offset = LightStation.Pace;
            Point last = LightStation.Radial(LightStation.Steps - .5f) * offset;
            Point dash = -last.Right.Unit * 4;
            var guided = Expedition.StairVelocity(last, dash);
            float feet = LightStation.Watch - .5f * LightStation.Rise;
            float speed = (LightStation.Bearing(last + guided * Rules.Seconds, feet) - feet) * Rules.Hz;
            Require(speed > 0 && speed * speed / (2 * Mechanics.Gravity) < .025f &&
                    Expedition.StairVelocity(last, last.Unit * 4).Equals(last.Unit * 4),
                "Stair throws a running sailor over the landing or checks a step across the store");
            void Go(Point to, string place)
            {
                for (int i = 0; i < 60; ++i)
                {
                    Point delta = to - keeper.Position;
                    if (delta.Length < .001f) return;
                    frame.Bodies[0] = new BodyDrive(keeper, Mechanics.SailorKg, r, Mechanics.SailorHeight,
                        delta.Unit * MathF.Min(1.65f, delta.Length * Rules.Hz), keeper.Vertical);
                    report.Begin();
                    contacts.Solve(frame, report);
                    var next = report.Read(BodyId.Seat0, frame.Bodies[0]);
                    Require(!next.Position.Equals(keeper.Position) && MathF.Abs(next.Y - keeper.Y) < .124f,
                        $"Light {w.Seed} blocked {place}, {keeper.Position - c} +{keeper.Y-light.Datum:F2} -> {next.Position-c} +{next.Y-light.Datum:F2}");
                    keeper = next;
                }
                Require(false, $"Light {w.Seed} timeout {place}");
            }
            var toe = LightStation.Radial(0);
            Go(c + toe * offset, "at the first step");
            for (int pass = 0; pass < 2; ++pass)
            for (int i = 0; i <= LightStation.Steps + 2; ++i)
            {
                int step = pass == 0 ? i : LightStation.Steps + 2 - i;
                Go(c + LightStation.Radial(step) * offset, $"tread {step} on {pass}");
                if (step % LightStation.PerTurn == 0)
                {
                    frame.Bodies[0] = new BodyDrive(keeper, Mechanics.SailorKg, r, Mechanics.SailorHeight, default, 0);
                    contacts.Bind(w, frame);
                }
                float goal = light.Datum + LightStation.Floor + Math.Min(step, LightStation.Steps) * LightStation.Rise;
                Require(MathF.Abs(keeper.Y - goal) < .105f,
                    $"Light {w.Seed} left step {step} on {pass} at {keeper.Y-light.Datum:F2}, expected {goal-light.Datum:F2}");
            }
            Go(c, "back on the store floor");
            Require(MathF.Abs(keeper.Y - light.Datum - LightStation.Floor) < .05f, $"Light {w.Seed} lost its floor");
            frame.Bodies[0] = default;
        }
    }
}

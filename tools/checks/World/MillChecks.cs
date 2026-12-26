using System;
using System.Linq;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Rendering;
using static Labyrinth.Checks.Program;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        internal static void CheckGrist(ISettlement town, Workshop art, MillShaft shaft, Ground ground)
        {
            var mill = town.Plots.Single(p => p.Use == Trade.Mill);
            var gear = shaft.Grist;
            string tag = $"mill on {town.Seed}";
            if (!gear.Fitted)
            {
                Require(mill.Walls.Half.X < 3.5f || mill.Walls.Half.Z < 3.88f,
                        $"Missing pit wheel at {tag}");
                return;
            }
            Require(gear.Pit.Bottom >= gear.Floor + .076f && gear.Pit.Box.Top == shaft.Axle + gear.Radius &&
                    gear.Frame.Bottom == gear.Floor && gear.Frame.Box.Top == gear.Feed.Bottom &&
                    gear.Frame.Box.Contains(gear.Center), $"The pit, pedestal or hopper lost its seat at {tag}");

            // Change only the working floor elevation, leaving the water
            // and the axle in place. A lower wheel takes fewer cogs.
            float gap = gear.Radius > .54f ? .519f : .84f;
            var alternate = MillShaft.Find(town.Drive, town.Plots, sill: shaft.Axle - gap - .028f);
            Require(alternate.Grist.Fitted && alternate.Grist.Teeth != gear.Teeth &&
                    alternate.Grist.Hub.Equals(gear.Hub) && alternate.Start.Equals(shaft.Start) &&
                    alternate.Grist.Pit.Bottom != gear.Pit.Bottom && alternate.Grist.Vat != gear.Vat,
                    $"Regrading the pit lost the journal or kept the same wheel at {tag}");

            art.PitWheel(gear);
            var moving = art.Take(3);
            CheckMesh(moving);
            int teeth = 0;
            var water = town as ILayeredIsland;
            Require(ChunkCorners.InSpray(water, shaft.Start.X), $"The outside journal is dry at {tag}");
            foreach (ref readonly var v in moving.Vertices.AsSpan())
            {
                float x = shaft.Axis.X * (v.X - shaft.Wall.X);
                float r = Sqrt((v.Z - shaft.Wall.Z) * (v.Z - shaft.Wall.Z) + (v.Y - shaft.Axle) * (v.Y - shaft.Axle));
                Require(x >= MillShaft.End - .0001f && x <= GristMill.GearEnd + .0001f &&
                        r <= gear.Radius + .0001f && !ChunkCorners.InSpray(water, v.X),
                        $"A rotating cog leaves its full sweep on {tag}");
                if (Abs(x - GristMill.GearEnd) < .0001f) teeth++;
            }
            // Twelve face corners per box at the engaged end.
            Require(moving.Group == 3 && teeth == gear.Teeth * 12 && moving.Indices.Length <= 700 * 3,
                    $"Loose gear, wrong tooth count or budget at {tag}, {teeth} corners and {moving.Indices.Length / 3} triangles");
            Residence? home = null;
            foreach (var resident in town.Homes)
                if (resident.Work == Trade.Mill) home = resident;
            art.GrindingFloor(gear, gear.Crown + .47f, 0x815337, 0x8c362d, home);
            var fixedParts = art.Take();
            CheckMesh(fixedParts);
            Require(fixedParts.Indices.Length <= 850 * 3, $"Too many faces on the stone bed at {tag}");
            foreach (ref readonly var v in fixedParts.Vertices.AsSpan())
            {
                var box = v.Y > gear.Crown + .001f ? gear.Feed.Box : gear.Frame.Box;
                Require(box.Contains(new Point(v.X, v.Z), .001f) && v.Y >= gear.Floor - .001f,
                        $"Pinion or spout outside the case at {tag}, {v.X:F3} {v.Y:F3} {v.Z:F3}");
            }
            Point z = new Point(0, .62f);
            var timber = new SoundContact(Cue.Foot, gear.Center + z, gear.Axle);
            var listener = new AcousticScene(gear.Center - z, gear.Axle, 0);
            Require(!ground.Visible(gear.Center - z, gear.Axle, gear.Center + z, gear.Axle) &&
                    timber.Screened(town, listener).Obstruction >= GristMill.Half,
                    $"Unscreened stones at {tag}");
            Console.WriteLine($"Grist {town.Seed} pit {2 * gear.Radius:F3} m, {gear.Teeth} cogs, " +
                              $"hopper {gear.Crown - gear.Floor:F3} m, moving {moving.Indices.Length / 3}, fixed {fixedParts.Indices.Length / 3}");
        }
    }
}

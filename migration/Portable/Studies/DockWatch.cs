using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Floor = Labyrinth.Audio.Footing;
using SurfaceType = Labyrinth.Life.Footing;

namespace Labyrinth.Checks
{
    // One observer for the whole voyage. No viewport, camera or shot times
    // are passed to the village. Record the entire census on every tick.
    internal sealed class DockWatch : IDisposable
    {
        readonly IIsland island;
        readonly Village village;
        readonly Traveler[] bodies;
        readonly AnimalFrames animals;
        readonly BinaryWriter writer;
        readonly Sailor[] crew = new Sailor[1];
        readonly Command[] commands = new Command[1];
        readonly Dictionary<string, int> counts = new Dictionary<string, int>();
        readonly string path, wildlife;
        public Conditions Weather => village.Weather;
        public int Residents => bodies.Length;

        public DockWatch(IIsland island, string path, int ticks)
        {
            this.island = island;
            this.path = path;
            village = new Village(island);
            if (island is ISettlement settlement)
                Program.Require(village.Residents.Length == settlement.Homes.Count,
                    "Observed village does not match the chart's occupied homes");
            bodies = new Traveler[village.Residents.Length];
            wildlife = Path.ChangeExtension(path, ".wild");
            animals = new AnimalFrames(island.Seed, village, wildlife, ticks);
            writer = new BinaryWriter(File.Create(path));
            writer.Write(Encoding.ASCII.GetBytes("LABCAST1"));
            writer.Write(ticks);
            writer.Write(bodies.Length);
            foreach (var resident in village.Residents) bodies[resident.Id] = new Traveler(writer, resident);
        }

        public void Dispose()
        {
            writer.Dispose();
            animals.Dispose();
        }

        public void Record(Landing.Observation observation)
        {
            if (observation.Tick > 0)
            {
                crew[0] = observation.Seat;
                commands[0] = observation.Intent;
                village.Step(observation.Tick, observation.Clock, crew, commands);
            }
            foreach (var resident in village.Residents)
                bodies[resident.Id].Record(writer, island, resident, Weather, village.Tick == 0 ? 0 : Rules.Seconds);
            animals.Record(village);
        }

        public void Sounds(Action<SoundContact, string, int> emit)
        {
            foreach (var e in village.Events)
            {
                string name = e.Source + "." + e.Cue;
                counts[name] = counts.GetValueOrDefault(name) + 1;
                ulong id = Rules.Stream(e.Tick, (ulong)e.Id + (ulong)e.Source * 256);
                if (e.Cue == LifeCue.Step && e.Source == Source.Resident)
                {
                    var floor = e.Surface switch
                    {
                        SurfaceType.Planks or SurfaceType.Indoors or SurfaceType.Threshold => Floor.Timber,
                        SurfaceType.Grass => Floor.Grass,
                        _ => Floor.Earth
                    };
                    emit(SoundContact.Step(e.Position, e.Y, floor, e.Strength, e.Wetness, id), "Resident", e.Id);
                }
                if (e.Cue == LifeCue.Sing && e.Source == Source.Bird)
                    emit(new SoundContact(Cue.Bird, e.Position, e.Y, e.Strength, id), "Bird", e.Id);
            }
        }

        public void Finish(string file, string route, string mesh)
        {
            Dispose();
            var people = new List<object>();
            float travel = 0;
            foreach (var r in village.Residents)
            {
                travel += r.Metres;
                people.Add(new { id = r.Id, job = r.Job.ToString(), trade = r.Occupation.ToString(),
                    x = r.Position.X, z = r.Position.Z, metres = r.Metres, load = r.LoadKg,
                    delays = r.DelayedTicks, deliveries = r.Deliveries, misses = r.Misses });
            }
            Console.WriteLine($"Observed {people.Count} residents over {village.Tick + 1} ticks, {travel:F1} m walked");
            File.WriteAllBytes(file, JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = 1, ticks = village.Tick + 1, hz = Rules.Hz,
                cast_sha256 = CrossingStudy.Digest(path), route_sha256 = CrossingStudy.Digest(route),
                mesh_sha256 = CrossingStudy.Digest(mesh), wild_sha256 = CrossingStudy.Digest(wildlife), people, counts,
                animals = new { sheep = village.Sheep.Length, birds = village.Birds.Length },
                limits = "Portable BodyMotion, Tailor and animal skins. No Unity, device playback or NPC speech."
            }));
        }
    }
}

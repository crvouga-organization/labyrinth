using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Session
{
    internal static partial class SnapshotCodec
    {
        // Village IDs are species-local. Reserve disjoint ranges so a carried
        // Tideglass can refer to a resident by that resident's original ID.
        const int SheepStart = 64, BirdStart = 128, Grazer = 192, Hunter = 193;
        internal static int SourceId(Source source, int id) => source switch
        {
            Source.Sheep => SheepStart + id, Source.Bird => BirdStart + id,
            Source.Wheel => -1, _ => id
        };

        static void WriteActors(BinaryWriter w, Village village, in ExpeditionSnapshot state)
        {
            var people = village.Residents;
            var sheep = village.Sheep;
            var birds = village.Birds;
            int count = people.Length + sheep.Length + birds.Length +
                (state.Grazer.Active ? 1 : 0) + (state.Hunter.Active ? 1 : 0);
            Check(people.Length <= SheepStart && sheep.Length <= BirdStart - SheepStart &&
                  birds.Length <= Grazer - BirdStart);
            w.Write((byte)count);

            void Actor(int id, Point position, float y, float yaw, Point velocity, Point gaze,
                       float load = 0, float phase = 0, float slope = 0, float climb = 0, byte pose = 0,
                       bool airborne = false, bool feeding = false, bool singing = false, float size = 1)
            {
                w.Write(checked((byte)id)); PointTo(w, position); w.Write(y); w.Write(yaw);
                PointTo(w, velocity); PointTo(w, gaze);
                w.Write(load); w.Write(phase); w.Write(slope); w.Write(climb); w.Write(pose);
                w.Write(airborne); w.Write(feeding); w.Write(singing); w.Write(size);
            }

            foreach (ref readonly var p in people)
            {
                Actor(p.Id, p.Position, p.Y, p.Yaw, p.Velocity, p.Gaze, p.LoadKg, p.Phase, p.Slope,
                      p.Motion.RiseSpeed, (byte)p.Job);
                var who = p.Identity;
                w.Write(who.Face); w.Write(who.People); w.Write(who.Age);
                w.Write(who.Height); w.Write(who.Complexion); w.Write((byte)p.Occupation);
            }
            foreach (ref readonly var s in sheep)
                Actor(SheepStart + s.Id, s.Position, s.Y, s.Yaw, s.Velocity, s.Motion.Gaze, phase: s.Phase,
                      slope: s.Motion.Slope, climb: s.Motion.RiseSpeed, pose: (byte)s.Pose, size: s.Size);
            foreach (ref readonly var b in birds)
                Actor(BirdStart + b.Id, b.Position, b.Y, b.Yaw, b.Velocity, b.Position + Point.Forward(b.Yaw),
                      phase: b.Phase, climb: b.Climb, airborne: b.Airborne, feeding: b.Feeding, singing: b.Singing);

            var g = state.Grazer;
            if (g.Active)
                Actor(Grazer, g.Position, g.Y, g.Yaw, g.Velocity,
                      state.Feeding && state.Fruit.HasValue ? state.Fruit.Value : g.Position + Point.Forward(g.Yaw),
                      climb: g.Vertical, pose: (byte)(state.Feeding ? SheepPose.Graze : state.Scared ? SheepPose.Alert :
                          g.Moving ? SheepPose.Walk : SheepPose.Stand), feeding: state.Feeding);
            var h = state.Hunter;
            if (h.Active)
                Actor(Hunter, h.Position, h.Y, h.Yaw, h.Velocity, h.Position + Point.Forward(h.Yaw), climb: h.Vertical);
        }

        static IReadOnlyList<ActorPose> ReadActors(BinaryReader r)
        {
            int count = r.ReadByte();
            Check(count <= Hunter + 1);
            var actors = new ActorPose[count];
            int previous = -1;
            for (int i = 0; i < actors.Length; i++)
            {
                int id = r.ReadByte();
                Check(id > previous && id <= Hunter);
                previous = id;
                var kind = id < SheepStart ? ActorKind.Resident : id < BirdStart || id == Grazer ? ActorKind.Sheep :
                    id < Grazer ? ActorKind.Bird : ActorKind.Hunter;
                var body = new PropPose(ReadPoint(r), Height(r), Angle(r));
                var velocity = ReadPoint(r);
                var attention = ReadPoint(r);
                float load = Scalar(r, 0, 1024), phase = Scalar(r, 0, 1);
                float slope = Scalar(r, -256, 256), climb = Scalar(r, -256, 256);
                byte pose = r.ReadByte();
                bool airborne = Flag(r), feeding = Flag(r), singing = Flag(r);
                Check(velocity.Length < 256 && (kind == ActorKind.Bird || (!airborne && !singing)));
                Check(kind switch
                {
                    ActorKind.Resident => id == i && pose <= (byte)Job.Startled,
                    ActorKind.Sheep => pose <= (byte)SheepPose.Bleat,
                    _ => pose == 0
                });
                float size = Scalar(r, 0.1f, 4);
                ResidentAppearance? appearance = null;
                if (kind == ActorKind.Resident)
                {
                    ulong face = r.ReadUInt64(), people = r.ReadUInt64();
                    int age = r.ReadInt32();
                    float height = Scalar(r, 0.5f, 3), complexion = Scalar(r, 0, 1);
                    Trade occupation = (Trade)r.ReadByte();
                    Check((uint)age <= 130 && occupation <= Trade.Grain);
                    appearance = new ResidentAppearance(face, people, age, height, complexion, occupation);
                }
                actors[i] = new ActorPose(id, kind, body, velocity, attention, load, phase, slope, climb, pose,
                                          airborne, feeding, singing, size, appearance);
            }
            return Array.AsReadOnly(actors);
        }
    }
}

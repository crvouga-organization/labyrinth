using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Session
{
    // A public view is deliberately independent of the checkpoint. The seat,
    // build and acknowledgement come from the enclosing admitted connection.
    internal static partial class SnapshotCodec
    {
        const uint Format = 0x3157564c; // LVW1

        internal static byte[] Write(Expedition game, Village village, List<PlayContact> contacts)
        {
            var state = game.Snapshot();
            using var data = new MemoryStream(2048);
            using var w = new BinaryWriter(data);
            w.Write(Format);
            w.Write(state.Run); w.Write(state.Tick); w.Write(state.Seed);
            w.Write((ushort)state.Phase); w.Write((ushort)state.Clock); w.Write((byte)state.Lid);
            w.Write(state.Wipe); w.Write((byte)state.Grip); w.Write(state.Carrier);
            PointTo(w, village.Weather.WindVelocity); w.Write(state.Weather.Rain);
            w.Write(state.Entrance.Lift); w.Write(state.Lock.Lift);
            w.Write(state.Shortcut.Lift); w.Write(state.Sluice.Lift);
            // The moving lid occludes the real object. Interaction and village
            // perception still require the fully open coffer in Expedition.
            PoseTo(w, state.Lid > 0 ? state.Cargo : default);
            PoseTo(w, state.Ballast); PoseTo(w, state.Barrel);

            int earlier = state.Hold.Visible - (state.Won ? 1 : 0);
            w.Write((byte)earlier);
            for (int i = 0; i < earlier; i++) w.Write(state.Hold[i]);
            for (int i = 0; i < Rules.Crew; i++)
            {
                var p = state[i];
                w.Write(p.Occupied); w.Write(p.Online); w.Write(p.Moving); w.Write((byte)p.Life);
                w.Write(p.Ack); w.Write(p.Trophies);
                PointTo(w, p.Position); w.Write(p.Y); w.Write(p.Yaw); w.Write(p.Pitch);
                w.Write(p.Selected); w.Write(p.Voice); w.Write(p.Items); w.Write(p.Purse);
                w.Write(p.Provisions); w.Write(p.WorkTicks);
                WriteOffers(w, game, i);
            }
            WriteActors(w, village, state);
            w.Write((ushort)contacts.Count);
            foreach (var e in contacts)
            {
                w.Write(e.Tick); w.Write(e.Sequence); w.Write((byte)e.Kind); w.Write(e.Source);
                PointTo(w, e.At); w.Write(e.Y); w.Write(e.Loudness);
            }
            Check(data.Length <= RoomLimits.Snapshot);
            return data.ToArray();
        }

        internal static PlaySnapshot Read(RoomFrame frame, RoomCharts charts, PlayOffer[][] offers)
        {
            using var r = RoomWire.Reader(frame.Bytes);
            var island = charts.Island(frame.Run);
            Check(r.ReadUInt32() == Format && r.ReadUInt32() == frame.Run &&
                  r.ReadUInt64() == frame.Tick && r.ReadUInt64() == island.Seed);
            var view = new PlaySnapshot
            {
                Island = island, Run = frame.Run, Tick = frame.Tick, Seat = -1,
                Phase = r.ReadUInt16(), Clock = r.ReadUInt16(), LidTicks = r.ReadByte(),
                Wipe = Flag(r), Grip = (Grip)r.ReadByte(), Holder = r.ReadInt32(),
                Wind = ReadPoint(r), Rain = Scalar(r, 0, 1),
                Entrance = Scalar(r, 0, Mechanics.EntranceTravel), Gate = Scalar(r, 0, Mechanics.LockTravel),
                Shortcut = Scalar(r, 0, Mechanics.LockTravel), Sluice = Scalar(r, 0, Mechanics.SluiceTravel),
                // Pan and plate are fixed force bearings. Only the shutters travel.
                PanDepression = 0, PlateDepression = 0,
                Cargo = ReadPose(r), Ballast = ReadPose(r), Barrel = ReadPose(r)
            };
            view.Won = view.Grip == Grip.Secured;
            Check(view.Phase < 2 * Harbor.Journey && view.Clock < Rules.Day && view.LidTicks <= Harbor.Open &&
                  view.Grip <= Grip.Secured && !(view.Wipe && view.Won) &&
                  view.Cargo.Visible == (view.LidTicks > 0) &&
                  (view.Grip == Grip.Free || view.LidTicks == Harbor.Open));
            int count = r.ReadByte();
            Check(count <= (view.Won ? 4 : 5) && count <= view.Run);
            var earlier = new ulong[count];
            for (int i = 0; i < count; i++)
            {
                earlier[i] = r.ReadUInt64();
                Check(earlier[i] == charts.First.Seed || earlier[i] == charts.Second.Seed);
            }
            view.EarlierVoyages = Array.AsReadOnly(earlier);

            var crew = new Sailor[Rules.Crew];
            for (int i = 0; i < crew.Length; i++)
            {
                var p = new Sailor
                {
                    Occupied = Flag(r), Online = Flag(r), Moving = Flag(r), Life = (Condition)r.ReadByte(),
                    Ack = r.ReadUInt64(), Trophies = r.ReadUInt32(),
                    Position = ReadPoint(r), Y = Height(r), Yaw = Angle(r), Pitch = Scalar(r, -1.55f, 1.55f),
                    Selected = r.ReadByte(), Voice = r.ReadByte(), Items = r.ReadByte(), Purse = r.ReadByte(),
                    Provisions = r.ReadByte(), WorkTicks = r.ReadByte()
                };
                Check((!p.Online || p.Occupied) && (!p.Moving || p.Online) && p.Life <= Condition.Asleep &&
                      p.Selected < Rules.Slots && p.Items < 1 << Rules.Slots && p.Voice <= 100 &&
                      p.Purse <= 5 && p.Provisions <= Village.ProvisionSeconds && p.WorkTicks < Rules.Hz);
                crew[i] = p;
                offers[i] = ReadOffers(r, i, p.Online);
            }
            view.Crew = Array.AsReadOnly(crew);
            view.Actors = ReadActors(r);
            Check(view.Grip switch
            {
                Grip.Player or Grip.Stowing => (uint)view.Holder < Rules.Crew && crew[view.Holder].Active,
                Grip.Resident => (uint)view.Holder < view.Actors.Count &&
                    view.Actors[view.Holder].Kind == ActorKind.Resident && view.Actors[view.Holder].Id == view.Holder,
                _ => view.Holder == -1
            });

            int n = r.ReadUInt16();
            Check(n <= VoyageGame.ContactLimit);
            var contacts = n == 0 ? Array.Empty<PlayContact>() : new PlayContact[n];
            for (int i = 0; i < n; i++)
            {
                ulong tick = r.ReadUInt64(), sequence = r.ReadUInt64();
                var kind = (ContactKind)r.ReadByte();
                int source = r.ReadInt32();
                Check(tick <= view.Tick && view.Tick - tick < VoyageGame.ContactTicks && sequence > 0 &&
                      (i == 0 || (contacts[i-1].Tick <= tick && contacts[i-1].Sequence < sequence)) &&
                      kind <= ContactKind.Rescue && source >= -1 && source <= byte.MaxValue);
                contacts[i] = new PlayContact(tick, sequence, kind, source, ReadPoint(r), Height(r), Scalar(r, 0, 1));
            }
            view.Contacts = Array.AsReadOnly(contacts);
            r.End();
            return view;
        }

        static void Check(bool ok)
        {
            if (!ok) throw new InvalidDataException("Invalid expedition snapshot.");
        }

        static void PointTo(BinaryWriter w, Point at) { w.Write(at.X); w.Write(at.Z); }

        static void PoseTo(BinaryWriter w, Body body)
        {
            PointTo(w, body.Position); w.Write(body.Y); w.Write(body.Yaw); w.Write(body.Active);
        }

        static bool Flag(BinaryReader r)
        {
            byte flag = r.ReadByte();
            Check(flag < 2);
            return flag != 0;
        }

        static float Scalar(BinaryReader r, float min, float max)
        {
            float x = r.ReadSingle();
            Check(x >= min && x <= max);
            return x;
        }

        static float Height(BinaryReader r) => Scalar(r, -4096, 4096);
        static float Angle(BinaryReader r) => Scalar(r, -10000, 10000);
        static Point ReadPoint(BinaryReader r) => new Point(Scalar(r, -1e6f, 1e6f), Scalar(r, -1e6f, 1e6f));
        static PropPose ReadPose(BinaryReader r) => new PropPose(ReadPoint(r), Height(r), Angle(r), Flag(r));
    }
}

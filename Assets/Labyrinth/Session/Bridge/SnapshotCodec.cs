using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Session
{
    // A public view is deliberately independent of the checkpoint. The seat,
    // build and acknowledgement come from the enclosing admitted connection.
    internal static partial class SnapshotCodec
    {
        const uint Format = 0x4257564c; // LVWB
        const uint EncounterFormat = 0x4357564c; // LVWC, active wildlife before contact history
        const uint HuntFormat = 0x4457564c; // LVWD, a run, then wildlife if any

        internal static void Write(BinaryWriter w, Expedition game, Village village, ContactHistory contacts,
                                   ActorSamples samples)
        {
            var state = game.Snapshot();
            w.Write(game.Hunt != null ? HuntFormat : game.Encounters.IsEmpty ? Format : EncounterFormat);
            w.Write(state.Run); w.Write(state.Tick); w.Write(state.Seed);
            w.Write((ushort)state.Phase); w.Write((ushort)state.Clock); w.Write((byte)state.Lid);
            w.Write(state.Wipe); w.Write((byte)state.Grip); w.Write(state.Carrier);
            w.Write((sbyte)state.ReachingSeat); w.Write((byte)state.ReachTicks);
            w.Write(state.HunterHealth); w.Write(state.HunterStun);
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
                w.Write(p.Provisions); w.Write(p.WorkTicks); w.Write(p.FootPhase);
                w.Write((byte)p.Gear); w.Write((byte)p.Commission); w.Write(p.Credit); w.Write(p.StrikeTicks);
            }
            // Fixed size so picking up the single apple cannot shift the roster.
            PointTo(w, state.Fruit ?? default);
            w.Write(game.FruitBottom); w.Write(state.Fruit.HasValue);
            w.Write(checked((sbyte)state.Holder));
            WriteActors(w, village, state, samples);
            // Variable-length interaction lists follow the stable actor records
            // so walking past a new offer leaves persistent identities in place.
            for (int i = 0; i < Rules.Crew; i++) WriteOffers(w, game, i);
            if (game.Hunt != null)
            {
                w.Write(game.HuntPlan.Edition);
                game.Hunt.Save(w);
                w.Write(!game.Encounters.IsEmpty);
            }
            if (!game.Encounters.IsEmpty) WildRecords.Write(w, game.Encounters);
            contacts.Write(w);
            Check(w.BaseStream.Length <= RoomLimits.Snapshot);
        }

        internal static PlaySnapshot Read(RoomFrame frame, RoomCharts charts, PlayOffer[][] offers,
                                          ActorMotion motion = null)
        {
            using var r = RoomWire.Reader(frame.Bytes);
            var view = ReadPeople(r, frame, charts, offers, motion, out uint format, out byte edition);
            return Finish(r, view, format, edition);
        }

        // The saved edition follows the last crew offer. Pause only at
        // admission, with the reader still on that same confirmed frame.
        // Existing editions keep their original synchronous mount.
        internal static async Task<PlaySnapshot> ReadWelcome(RoomFrame frame, RoomCharts charts,
            PlayOffer[][] offers, ActorMotion motion, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using var r = RoomWire.Reader(frame.Bytes);
            long until = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 125;
            var view = ReadPeople(r, frame, charts, offers, motion, out uint format, out byte edition);
            if (edition == RunPlan.Latest)
            {
                foreach (var _ in RunPlan.Steps(view.Island, view.Run))
                {
                    if (Stopwatch.GetTimestamp() < until) continue;
                    await Task.Yield();
                    token.ThrowIfCancellationRequested();
                    until = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 125;
                }
            }
            return Finish(r, view, format, edition);
        }

        static PlaySnapshot ReadPeople(BinaryReader r, RoomFrame frame, RoomCharts charts,
            PlayOffer[][] offers, ActorMotion motion, out uint format, out byte edition)
        {
            var island = charts.Island(frame.Run);
            format = r.ReadUInt32();
            Check((format == Format || format == EncounterFormat || format == HuntFormat) && r.ReadUInt32() == frame.Run &&
                  r.ReadUInt64() == frame.Tick && r.ReadUInt64() == island.Seed);
            var view = new PlaySnapshot
            {
                Island = island, Next = charts.Island(frame.Run + 1), Run = frame.Run, Tick = frame.Tick, Seat = -1,
                Phase = r.ReadUInt16(), Clock = r.ReadUInt16(), LidTicks = r.ReadByte(),
                Wipe = Flag(r), Grip = (Grip)r.ReadByte(), Holder = r.ReadInt32(),
                ReachingSeat = r.ReadSByte(), ReachTicks = r.ReadByte(),
                HunterHealth = r.ReadByte(), HunterStun = r.ReadByte(),
                Wind = ReadPoint(r), Rain = Scalar(r, 0, 1),
                Entrance = Scalar(r, 0, Mechanics.EntranceTravel), Gate = Scalar(r, 0, Mechanics.LockTravel),
                Shortcut = Scalar(r, 0, Mechanics.LockTravel), Sluice = Scalar(r, 0, Mechanics.SluiceTravel),
                // Pan and plate are fixed force bearings. Only the shutters travel.
                PanDepression = 0, PlateDepression = 0,
                Cargo = ReadPose(r), Ballast = ReadPose(r), Barrel = ReadPose(r)
            };
            view.Won = view.Grip == Grip.Secured;
            Check(Rules.ValidHunter(view.HunterHealth, view.HunterStun));
            Check(view.Phase < 2 * island.Port.Harbor.Crossing && view.Clock < Rules.Day && view.LidTicks <= Harbor.Open &&
                  view.Grip <= Grip.Secured && !(view.Wipe && view.Won) &&
                  view.Cargo.Visible == (view.LidTicks > 0) &&
                  (view.Grip == Grip.Free || view.LidTicks == Harbor.Open));
            int count = r.ReadByte();
            Check(count <= (view.Won ? 4 : 5) && count <= view.Run);
            var earlier = new ulong[count];
            for (int i = 0; i < count; i++)
            {
                earlier[i] = r.ReadUInt64();
                Check(IslandCatalogue.Contains(charts.First, charts.Second, earlier[i]));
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
                    Provisions = r.ReadByte(), WorkTicks = r.ReadByte(), FootPhase = r.ReadByte(),
                    Gear = (Gear)r.ReadByte(), Commission = (Commission)r.ReadByte(),
                    Credit = r.ReadByte(), StrikeTicks = r.ReadByte()
                };
                Check((!p.Online || p.Occupied) && (!p.Moving || p.Online) && p.Life <= Condition.Asleep &&
                      (p.FootPhase == 0 || (p.FootPhase < 255 && p.Active && p.Moving)) &&
                      p.Selected < Rules.Slots && p.Items < 1 << Rules.Slots && p.Voice <= 100 &&
                      p.Purse <= 5 && p.Provisions <= Village.ProvisionSeconds && p.WorkTicks < Rules.Hz);
                Check(Outfitter.ValidKit(p));
                crew[i] = p;
            }
            view.Crew = Array.AsReadOnly(crew);
            view.Fruit = new PropPose(ReadPoint(r), Height(r), visible: Flag(r));
            int apples = view.Fruit.Visible ? 1 : 0;
            foreach (var p in crew)
                for (int mask = p.Items; mask != 0; mask &= mask - 1) apples++;
            Check(apples == 1 && (view.Fruit.Visible || view.Fruit.Equals(default(PropPose))));
            Check(view.ReachingSeat == -1
                ? view.ReachTicks == 0
                : (uint)view.ReachingSeat < Rules.Crew && crew[view.ReachingSeat].Active &&
                  view.ReachTicks > 0 && view.ReachTicks < Harbor.ReachDuration &&
                  view.LidTicks == Harbor.Open && !view.Wipe && !view.Won &&
                  view.Grip != Grip.Stowing && !(view.Grip == Grip.Player && view.Holder == view.ReachingSeat));
            view.BarrelHolder = r.ReadSByte();
            Check(view.BarrelHolder == -1 ||
                  (uint)view.BarrelHolder < Rules.Crew && crew[view.BarrelHolder].Active &&
                  view.BarrelHolder != view.ReachingSeat &&
                  (!(view.Grip == Grip.Player || view.Grip == Grip.Stowing) || view.BarrelHolder != view.Holder));
            view.Actors = ReadActors(r, view, motion);
            // The roster is sorted and the hunter has the highest ID.
            Check((view.HunterHealth > 0) == (view.Actors.Count > 0 && view.Actors[view.Actors.Count - 1].Id == Hunter));
            for (int i = 0; i < crew.Length; i++) offers[i] = ReadOffers(r, i, view);
            Check(view.Grip switch
            {
                Grip.Player or Grip.Stowing => (uint)view.Holder < Rules.Crew && crew[view.Holder].Active,
                Grip.Resident => (uint)view.Holder < view.Actors.Count &&
                    view.Actors[view.Holder].Kind == ActorKind.Resident && view.Actors[view.Holder].Id == view.Holder,
                _ => view.Holder == -1
            });

            edition = format == HuntFormat ? r.ReadByte() : (byte)0;
            if (format == HuntFormat) Check(edition >= RunPlan.First && edition <= RunPlan.Latest);
            return view;
        }

        static PlaySnapshot Finish(BinaryReader r, PlaySnapshot view, uint format, byte edition)
        {
            var island = view.Island;
            bool wild = format == EncounterFormat;
            if (format == HuntFormat)
            {
                view.HuntPlan = RunPlan.For(island, view.Run, edition);
                Check(view.HuntPlan != null);
                view.Hunt = RunState.Load(r, view.HuntPlan);
                wild = Flag(r);
            }
            if (wild) view.Encounters = Array.AsReadOnly(WildRecords.Read(r, island));
            view.Contacts = ContactHistory.Read(r, view.Tick);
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

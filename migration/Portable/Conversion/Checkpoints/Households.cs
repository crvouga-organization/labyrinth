using System;
using Labyrinth.Contracts;

namespace Labyrinth.Migration.Checkpoints
{
    public enum Work { Walk, Tend, Greet, Startled, Rest, Sleep }
    public enum Goods { Water, Grain, Meal, Fish }
    public enum Errand { Leaving, Out, Reaping, Back, Unloading, Returning, Threshold, ToField,
        Field, Trading, CloseShop }
    public enum TaskAtFarm { Drill, Reap, Fodder, Fold, Water, Return }

    public sealed record Load(Goods Goods, byte Kg, byte Destination);
    public sealed record Shift(TaskAtFarm Task, byte Completed, ushort Effort, bool Bundle, bool Cutting);
    public sealed record Trip(Errand Errand, ushort? Leg, Shift Shift);
    public sealed record Observation(Xz At, ulong Tick);
    public sealed record Rounds(byte Stop, bool HeardCall, byte? PreviousSlot, int[] Due);
    public sealed record Needs(Trip Trip, byte Goal, Load Load, float Cycle, float Tempo, ushort Blocked,
        bool Alarmed, Xz Interrupted, ulong LastAlarm, ulong Random, uint Trips, ushort Hunger, ushort Fatigue,
        float[] Interest, int[] Observed, ushort[] Since, ulong Caution, Observation LastObject);
    public sealed record Resident(byte Id, Actor Body, Work Job, float Phase, byte LoadKg, float? Speed,
        ushort WorkTicks, ushort Glance, ulong Cooldown, Xz Attention, Rounds Rounds, Needs Needs);
    public sealed record GoodsKg(ushort Water, ushort Grain, ushort Meal, ushort Fish);
    public sealed record Stores(bool BasketAway, ulong CheckAfter, GoodsKg[] Quantities, uint GrainArrivals,
        uint EatenKg, ushort Ripening);
    public sealed record Village(Resident[] Residents, Stores Stores);

    internal sealed partial class Reader
    {
        private const int Workplaces = 9, Households = 12;
        private Village ReadVillage(uint version)
        {
            if (version == 1) return null;
            bool town = version >= 9;
            var people = new Resident[town ? Households : 4];
            for (int i = 0; i < people.Length; ++i)
            {
                byte id = U8();
                Check(id == i, "resident identity");
                people[i] = new Resident(id, ReadActor(), (Work)Variant(5), F32(), town ? U8() : (byte)0,
                    null, 0, 0, 0, null, null, null);
            }
            if (!town)
            {
                for (int i = 0; i < people.Length; ++i)
                {
                    byte stop = U8();
                    people[i] = people[i] with {
                        WorkTicks = U16(), Glance = U16(), Cooldown = U64(), Attention = Point(),
                        Rounds = new Rounds(stop, Bool(), Bool() ? U8() : null, null)
                    };
                    Check(people[i].Rounds.PreviousSlot is null or < Rules.Crew, "greeting seat");
                }
                if (version >= 5)
                    for (int i = 0; i < people.Length; ++i)
                        people[i] = people[i] with {
                            Speed = F32(), Rounds = people[i].Rounds with { Due = ReadArray(3, () => (int)U32()) }
                        };
                return new Village(people, null);
            }

            bool trips = version >= 10;
            for (int i = 0; i < people.Length; ++i)
            {
                Trip trip = trips && Bool() ? ReadTrip() : null;
                byte goal = U8();
                Load load = Bool() ? new Load((Goods)Variant(3), U8(), U8()) : null;
                Check(goal < Workplaces + Households && (load == null || load.Destination < Workplaces),
                    "workplace or load destination");
                float speed = F32(), cycle = F32(), tempo = F32();
                ushort blocked = U16();
                people[i] = people[i] with {
                    Speed = speed, WorkTicks = U16(), Glance = U16(), Cooldown = U64(), Attention = Point(),
                    Needs = new Needs(trip, goal, load, cycle, tempo, blocked, Bool(), OptionalPoint(),
                        U64(), U64(), U32(), U16(), U16(), ReadArray(Workplaces, F32),
                        ReadArray(Workplaces, () => (int)U8()), ReadArray(Workplaces, U16), U64(),
                        Bool() ? new Observation(Point(), U64()) : null)
                };
            }
            var stores = new Stores(trips && Bool(), trips ? U64() : 0,
                ReadArray(Workplaces, () => new GoodsKg(U16(), U16(), U16(), U16())), U32(), U32(), U16());
            return new Village(people, stores);
        }

        private Trip ReadTrip()
        {
            var task = (Errand)Variant(10);
            if (task == Errand.Field)
            {
                var shift = new Shift((TaskAtFarm)Variant(5), U8(), U16(), Bool(), Bool());
                Check(shift.Completed < 64, "farm task mask");
                return new Trip(task, null, shift);
            }
            ushort? leg = task is Errand.Out or Errand.Back or Errand.Trading or Errand.CloseShop ? U16() : null;
            return new Trip(task, leg, null);
        }
    }
}

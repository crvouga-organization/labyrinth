using System.IO;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    internal static partial class ChartCodec
    {
        static void WriteHouseholds(BinaryWriter w, ISettlement settlement)
        {
            var d = settlement.Drive;
            Write(w, d.Center); w.Write(d.Axle); w.Write(d.Radius); w.Write(d.HalfSpan);
            Write(w, d.Flow); w.Write(d.RadiansPerSecond); w.Write(d.Entry); w.Write(d.Exit);
            w.Write(d.Start); w.Write(d.Paddles);
            w.Write(settlement.Homes.Count);
            foreach (var h in settlement.Homes)
            {
                w.Write(h.Plot); Write(w, h.Approach); Write(w, h.Door); Write(w, h.Outward); Write(w, h.Bed);
                w.Write(h.Sill); w.Write(h.Floor); w.Write((byte)h.Work); Write(w, h.Workplace);
                w.Write(h.Founded); w.Write(h.Residents); w.Write(h.WorkMetres); w.Write(h.Income);
                w.Write(h.Shortfall); w.Write(h.Stores); w.Write(h.Trips);
            }
            w.Write(settlement.Attendant);
            w.Write(settlement.ToCounter.Count);
            foreach (var at in settlement.ToCounter) Write(w, at);
            Write(w, settlement.FarmTrailhead);
            w.Write(settlement.Grazing.Count);
            foreach (var at in settlement.Grazing) Write(w, at);
        }

        static SettledIsland ReadHouseholds(BinaryReader r, Plan plan)
        {
            plan.Drive = new MillDrive(PointAt(r), Number(r, -60, 175), Number(r, 1, 2.2f), Number(r, 0.3f, 0.7f),
                PointAt(r, 5), Number(r, -5, 5), Number(r, 0, 1.571f), Number(r, 0, 1.571f),
                Number(r, 0, 1), Count(r, 16, 16));
            int count = Count(r, 0, plan.Plots.Count);
            for (int j = 0; j < count; j++)
            {
                plan.Homes.Add(new Residence(Count(r, 0, plan.Plots.Count - 1), PointAt(r), PointAt(r),
                    PointAt(r, 1), PointAt(r), Number(r, -60, 175), Number(r, -60, 175),
                    (Trade)r.ReadByte(), PointAt(r), r.ReadByte(), r.ReadByte(), r.ReadUInt16(),
                    r.ReadUInt16(), r.ReadByte(), r.ReadUInt16(), r.ReadUInt16()));
            }
            plan.Attendant = Count(r, -1, count - 1);
            int steps = Count(r, 0, Travel.StreetLimit);
            for (int j = 0; j < steps; j++) plan.ToCounter.Add(PointAt(r));
            plan.FarmTrailhead = PointAt(r);
            int grazing = Count(r, Holding.Flock, Holding.Flock);
            for (int j = 0; j < grazing; j++) plan.Grazing.Add(PointAt(r));
            return new SettledIsland(plan);
        }
    }
}

using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // Optional surveyed information for consumers of the same occupied port.
    // The index in Homes is a stable person ID. Plot is the address, not that ID.
    public interface ISettlement : IIsland
    {
        MillDrive Drive { get; }
        IReadOnlyList<Residence> Homes { get; }
        int Attendant { get; } // -1 if the seller is not a local resident.
        IReadOnlyList<Point> ToCounter { get; }
        Point FarmTrailhead { get; }
        IReadOnlyList<Point> Grazing { get; }
    }

    // Axle elevation and radius in metres, horizontal current in m/s. Entry and
    // exit are angles in radians. Start is the initial fraction of a paddle pitch.
    public readonly struct MillDrive
    {
        public readonly Point Center, Flow;
        public readonly float Axle, Radius, HalfSpan, RadiansPerSecond, Entry, Exit, Start;
        public readonly int Paddles;

        public MillDrive(Point center, float axle, float radius, float halfSpan, Point flow,
                         float radiansPerSecond, float entry, float exit, float start, int paddles)
        {
            if (!center.Finite || !flow.Finite || !Rules.Finite(axle) ||
                !(radius > 0 && radius < 100 && halfSpan > 0 && halfSpan < 100 &&
                  radiansPerSecond * flow.Z > 0 && Rules.Finite(radiansPerSecond) &&
                  Rules.Finite(entry) && Rules.Finite(exit) && start >= 0 && start < 1 &&
                  paddles > 0 && paddles <= 256))
                throw new ArgumentException("Invalid wheel survey.");
            Center = center;
            Axle = axle;
            Radius = radius;
            HalfSpan = halfSpan;
            Flow = flow;
            RadiansPerSecond = radiansPerSecond;
            Entry = entry;
            Exit = exit;
            Start = start;
            Paddles = paddles;
        }

        public float Pitch => 2 * MathF.PI / Paddles;
        // Unwrapped absolute rotation from the lowest paddle position, in radians.
        public double Angle(double seconds) =>
            RadiansPerSecond * seconds + Math.Sign(Flow.Z) * (Start * Pitch - Entry);
        static double Fraction(double value) => value - Math.Floor(value);
        public double Phase(double seconds) => Fraction(Start + seconds * Math.Abs(RadiansPerSecond) / Pitch);
        public double LiftPhase(double seconds) => Fraction(Phase(seconds) - (Entry + Exit) / Pitch);
    }

    // The historical family at one occupied plot, and the measured final crossing
    // from the street to its bed. Household totals are in seasonal provision sacks.
    public readonly struct Residence
    {
        public readonly int Plot;
        public readonly Point Approach, Door, Outward, Bed, Workplace;
        public readonly float Sill, Floor;
        public readonly Trade Work;
        public readonly byte Founded, Residents, Shortfall;
        public readonly ushort WorkMetres, Income, Stores, Trips;

        public Residence(int plot, Point approach, Point door, Point outward, Point bed,
                         float sill, float floor, Trade work, Point workplace, byte founded,
                         byte residents, ushort workMetres, ushort income, byte shortfall, ushort stores, ushort trips)
        {
            if (plot < 0 || !approach.Finite || !door.Finite || !outward.Finite || !bed.Finite ||
                !workplace.Finite || !Rules.Finite(sill) || !Rules.Finite(floor) || floor < sill ||
                MathF.Abs(outward.Length - 1) > 0.0001f || (approach - door).Dot(outward) <= 0 ||
                (bed - door).Dot(outward) >= 0 || work > Trade.Grain || founded == 0 ||
                residents == 0 || shortfall > residents || (shortfall != 0 && stores != 0))
                throw new ArgumentException("Invalid residence.");
            Plot = plot;
            Approach = approach;
            Door = door;
            Outward = outward;
            Bed = bed;
            Sill = sill;
            Floor = floor;
            Work = work;
            Workplace = workplace;
            Founded = founded;
            Residents = residents;
            WorkMetres = workMetres;
            Income = income;
            Shortfall = shortfall;
            Stores = stores;
            Trips = trips;
        }
    }
}

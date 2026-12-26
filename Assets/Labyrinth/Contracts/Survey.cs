using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    public enum Trade : byte { Mill, Inn, Fish, Market, Garden, Grain }
    public enum Supplier : byte { Shop, Merchant, TradingBoat }

    public readonly struct Plot
    {
        public readonly Block Walls;
        public readonly Point Door;
        public readonly Trade Use;
        public Plot(Block walls, Point door, Trade use)
        {
            if (!door.Finite || use > Trade.Grain) throw new ArgumentException("Invalid plot");
            Walls = walls;
            Door = door;
            Use = use;
        }
    }

    public readonly struct Geography
    {
        public readonly Point Origin, North;
        public Geography(Point origin, Point north)
        {
            if (!origin.Finite || MathF.Abs(north.Length - 1) > 0.0001f || !north.Finite)
                throw new ArgumentException("Invalid survey orientation");
            Origin = origin;
            North = north;
        }
        public Point ToWorld(Point geographic)
        {
            Point d = geographic - Origin;
            return North.Right * d.X + North * d.Z;
        }
        public Point ToGeographic(Point world) => Origin + new Point(world.Dot(North.Right), world.Dot(North));
    }

    public readonly struct Port
    {
        public readonly Point Center, Beacon, Wheel, Well, Market, Exit;
        public readonly Harbor Harbor;
        public Point Landing => Harbor.Landing;
        public readonly Block Bridge;
        public readonly Point Counter, Seller;
        public readonly Supplier Supplier;
        public readonly byte Price, Stock;
        public readonly bool Abandoned;

        public Port(Point center, Point landing, Point beacon, Point wheel, Point well, Point market,
                    Point exit, Block bridge, Point counter, Point seller, Supplier supplier, byte price, byte stock, bool abandoned,
                    int bays = Harbor.IssuedBays, Wharf wharf = default, bool davits = false)
        {
            if (!center.Finite || !landing.Finite || !beacon.Finite || !wheel.Finite || !well.Finite ||
                !market.Finite || !exit.Finite || !counter.Finite || !seller.Finite || supplier > Supplier.TradingBoat ||
                price < 1 || price > 5 || stock == 0)
                throw new ArgumentException("Invalid port");
            Center = center; Harbor = new Harbor(landing, bays, wharf, davits); Beacon = beacon; Wheel = wheel; Well = well;
            Market = market; Exit = exit; Bridge = bridge; Counter = counter; Seller = seller; Supplier = supplier;
            Price = price; Stock = stock; Abandoned = abandoned;
        }
    }

    public readonly struct Surface
    {
        public readonly float Y, Water, Moisture, Fertility, Flood, Cover, Wear;
        public readonly Point Flow;
        public Surface(float y, float water, float moisture, float fertility, float flood,
                       float cover, float wear, Point flow)
        {
            Y = y; Water = water; Moisture = moisture; Fertility = fertility;
            Flood = flood; Cover = cover; Wear = wear; Flow = flow;
        }
        public float Depth => MathF.Max(0, Water - Y);
    }

    // Optional narrow query for walking and sight. Both outputs must match
    // Sample(at).Y and Sample(at).Water exactly, including graded ground.
    public interface IIslandLevels
    {
        float Elevation(Point at, out float water);
    }

    // The unoccupied survey, before grading for roads or foundations.
    // Resistance to erosion and wind exposure are fractions. Loss is
    // metres removed from the original uplift, negative for deposition.
    public readonly struct Bedrock
    {
        public readonly float Resistance, Exposure, Loss;

        public Bedrock(float resistance, float exposure, float loss)
        {
            Resistance = resistance;
            Exposure = exposure;
            Loss = loss;
        }
    }

    // Optional. Older archived pages contain soil and height alone.
    public interface IRockSurvey
    {
        Bedrock RockAt(Point at);
        // Direction of the long-term wind in game XZ. A unit vector
        // pointing downwind, independent of the live velocity in m/s.
        Point PrevailingWind { get; }
    }

    // Stable facts only. A guest mounts identical bytes before joining the crew.
    public interface IIsland
    {
        ulong Seed { get; }
        Geography Frame { get; }
        Port Port { get; }
        IReadOnlyList<Plot> Plots { get; }
        IReadOnlyList<Block> Walls { get; }
        IReadOnlyList<Stem> Trees { get; }
        IReadOnlyList<Point> Road { get; }
        Works Works { get; }
        Farm Farm { get; }
        Climate Climate { get; }
        Surface Sample(Point p);
    }
}

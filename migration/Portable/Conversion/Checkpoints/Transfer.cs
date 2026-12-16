using Labyrinth.Contracts;

namespace Labyrinth.Migration.Checkpoints
{
    // Schema 1. Never export an engine handle, archived solver or source
    // version switch to the new authority. All ulong values use decimal text
    // in the JSON projection, including seed IDs, clocks and random state.
    public sealed record CheckpointTransfer(int Schema, ulong Seed, string ChartSha256,
        ulong Tick, uint Clock, uint Run, WeatherClock Weather, Layout Layout, Parameters Parameters,
        Seat[] Crew, District District, Crossing Crossing, Cargo Cargo, Hold Hold,
        Village Village, Flock Flock, Herd Herd, Mechanisms Mechanisms, Reconstruction Reconstruction);

    public sealed record Wall(Xz Center, Xz Half, float Top);
    public sealed record Layout(float Bend, float Side, float Width, Wall[] Blocks, Xz Plate,
        Xz Barrel, Xz Food, Xz Pen, Xz Den, Xz Refuge, Xz Latch, Xz Prize, float HalfPlate);
    public sealed record Parameters(float GrazerKg, float FollowsFruitM, float SpeedMps, byte FleesDb,
        float ScentM, float DropM, float WeightKg, float ThresholdKg, float HalfM, ushort TravelTicks,
        float Width, float Bend, float Pot);

    public sealed record Actor(Xz Position, float Y, float Yaw, bool Alive, bool Moving);
    public sealed record Seat(int Id, Actor Actor, bool Online, Condition Fate, ulong Ack, bool[] Slots,
        byte Selected, bool Trophy, byte Voice, float Pitch, bool Participated, ushort Bleed,
        byte Provisions, byte Purse, byte Spent);
    public sealed record District(float LoadKg, float GateFraction, bool Latched, Actor Barrel,
        byte? BarrelHolder, Xz Fruit, Actor Grazer, Actor Hunter, bool Wipe, bool Scared, bool Feeding,
        ushort CropTicks, ushort FearTicks);
    public sealed record Crossing(ushort Phase, byte Lid, byte Stores)
    {
        public int Station => System.Math.Min(Phase, 2 * Harbor.Journey - Phase);
    }
    public sealed record Cargo(Grip Grip, byte? Owner, bool Found, bool Won);
    public sealed record Hold(uint Count, ulong[] Recent);

    // Historical omissions require explicit initialization/rebinding. Keep
    // original positions and provide the measured offsets separately. A
    // carrier already out on the farm track is in world coordinates.
    public sealed record Reconstruction(bool RebindSites, Xz LandingShift, Xz TownShift,
        bool InitializePrize, bool FillMissingResidents, bool InitializeBirds, bool InitializeHerd,
        bool InitializeGateFromFraction, bool? FormerSeal, bool? FormerVictory, ushort? FormerTimer,
        Placement[] Placements);

    // The source saved no sampled weather. Climate and relief are immutable
    // chart data. Together with tick, clock and run these preserve the exact
    // front, gust, and month interpolation, including across a missed dawn.
    public sealed record WeatherClock(ulong AirSeed, float YearFraction, float Front, float Gust);

    // A trusted caller resolves the exact archived chart, including generated
    // charts not in the bundled catalogue. Both digests are lowercase hex.
    public sealed record CheckpointChart(ulong Seed, string Sha256, string Signature, Xz Landing,
        Xz Market, byte InitialStores, System.Func<Rock, bool> MatchesRock = null);
    public sealed record Conversion(uint SourceVersion, ulong Draw, string SourceSha256,
        string SavedSignature, CheckpointTransfer Transfer);
}

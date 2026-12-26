using System;
using Labyrinth.Contracts;

namespace Labyrinth.Life
{
    // Added to at the end only. The last five are how the rest of a household passes the day.
    public enum Job : byte { Sleep, Rest, Walk, Tend, Greet, Startled, Mend, Sweep, Sit, Drink, Angle }
    public enum Goods : byte { None, Water, Grain, Meal, Fish, Hay, Tideglass }
    public enum Errand : byte
    {
        Bed, Leave, Return, Well, Garden, Mill, Market, Inn, Quay, Serve,
        ToFarm, Gate, Drill, Pasture, Fold, Bank, Reap, Back, ToMill, Claim, Close, Pastime
    }
    public enum SheepPose : byte { Stand, Walk, Graze, Drink, Rest, Alert, Bleat }
    public enum Footing : byte { Soil, Grass, Lane, Planks, Threshold, Indoors, Mud }
    public enum Source : byte { Resident, Sheep, Bird, Wheel, Crew }
    public enum LifeCue : byte
    {
        Step, Greet, Startle, Resume, Blocked, Wake, Sleep, Work, Collect, Deliver, Eat, Miss,
        Cut, Rack, Spill, Grind, Sale, Graze, Drink, Bleat, Shelter, TakeOff, Land, Sing, Peck, NetWater
    }

    // One contact, emitted once by the authority. Units of Amount depend on Cue
    // (kg for commerce within town, grams at the fold, coins at the seller).
    public readonly struct LifeEvent
    {
        public readonly ulong Tick;
        public readonly Source Source;
        public readonly int Id;
        public readonly LifeCue Cue;
        public readonly Point Position;
        public readonly float Y, Strength, Wetness;
        public readonly Footing Surface;
        public readonly int Amount;
        public readonly Goods Goods;

        internal LifeEvent(ulong tick, Source source, int id, LifeCue cue, Point at, float y,
                           float strength, float wetness, Footing surface, int amount, Goods goods)
        {
            Tick = tick; Source = source; Id = id; Cue = cue; Position = at; Y = y;
            Strength = strength; Wetness = wetness; Surface = surface; Amount = amount; Goods = goods;
        }
    }

    // All resolved distances are metres. Phase is a full stride in [0,1).
    // Pressure is the vertical ground reaction in body weights, including load.
    public struct Motion
    {
        public Point Position, Velocity, Gaze;
        public float Y, Yaw, Phase, RiseSpeed, Slope, Wetness, Effort, Pressure;
        public Footing Surface;
        public float Speed => Velocity.Length;
        public bool Moving => Velocity.Squared > 0.0081f;
    }

    public readonly struct Home
    {
        public readonly int Plot;
        public readonly Point Door, Bed, Approach, Outward, Turn;
        public readonly float Sill, Floor;
        public readonly Block Walls;
        internal readonly Block Bedding, Boards, Threshold;
        internal readonly int ServiceSide; // customer aisle to the right (+1) or left (-1) of the door
        public const float HalfOpening = Interior.HalfOpening;
        internal bool Fitted => !Turn.Equals(Bed);

        internal Home(Residence residence, IIsland island)
        {
            Plot = residence.Plot;
            Walls = island.Plots[Plot].Walls;
            Approach = residence.Approach;
            Door = residence.Door;
            Bed = residence.Bed;
            Outward = residence.Outward;
            Sill = residence.Sill;
            Floor = residence.Floor;
            bool fitted = !Interior.Issued(residence);
            var room = fitted ? new Interior(residence, Walls, Market.For(island).ForgePlot) : default;
            Turn = fitted ? room.Turn : Bed;
            ServiceSide = room.Service.Fitted ? Math.Sign((room.Service.Aisle - Turn).Dot(Outward.Right)) : 0;
            Bedding = fitted ? room.Bedding : default;
            Boards = fitted ? room.Boards : default;
            Threshold = fitted ? room.Threshold : default;
        }

        // Somebody else of the same household, on a mat of their own.
        internal Home(in Home family, Point bed)
        {
            this = family;
            Bed = bed;
            Bedding = default;
        }

        internal Home(int address, IIsland island)
        {
            Plot = address;
            Plot plot = island.Plots[address];
            Walls = plot.Walls;
            Point offset = plot.Door - Walls.Center;
            bool side = MathF.Abs(offset.X) - Walls.Half.X > MathF.Abs(offset.Z) - Walls.Half.Z;
            Outward = side ? new Point(offset.X < 0 ? -1 : 1, 0) : new Point(0, offset.Z < 0 ? -1 : 1);
            float extent = side ? Walls.Half.X : Walls.Half.Z;
            float lateral = (side ? Walls.Half.Z : Walls.Half.X) - HalfOpening;
            if (lateral < 0 || extent < 0.6f) throw new ArgumentException("Dwelling cannot fit a doorway and bed");
            Point along = Outward.Right;
            Door = Walls.Center + Outward * extent + along * Rules.Clamp(offset.Dot(along), -lateral, lateral);
            Approach = Door + Outward * 0.78f;
            Bed = Door - Outward * MathF.Min(2, 2 * extent - 0.45f);
            Sill = 0.065f + MathF.Max(island.Sample(Door).Y, MathF.Max(island.Sample(Door + along * 0.5f).Y,
                                                                  island.Sample(Door - along * 0.5f).Y));
            Floor = Sill + 0.028f;
            Turn = Bed;
            ServiceSide = 0;
            Bedding = Boards = Threshold = default;
        }

        public float Depth(Point at) => (Door - at).Dot(Outward);
        public bool Inside(Point at) => Depth(at) >= 0.13f && Walls.Contains(at);
        internal bool Passage(Point p, float radius)
        {
            float d = Depth(p);
            if (Fitted && d >= .2f + radius) return Walls.Contains(p, -radius);
            return d >= Depth(Approach) - .08f && d <= Depth(Bed) + .08f &&
                   MathF.Abs((p - Door).Dot(Outward.Right)) + radius < HalfOpening;
        }
    }

    // Only the appearance stream is consulted here. Economic decisions receive
    // the surveyed trade and the worker's abilities, never the pigmentation.
    public readonly struct Identity
    {
        public readonly ulong People, Face;
        public readonly int Age;
        public readonly float Complexion, Height, Voice;
        // A child of the same people, not grown yet.
        internal Identity(ulong seed, int id, int age) : this(seed, id)
        {
            Age = age;
            if (age < 17) Height *= .985f - .0275f * (17 - age);
            Voice = ResidentAppearance.VoiceOf(Face, Age);
        }

        internal Identity(ulong seed, int id)
        {
            var who = ResidentAppearance.Local(seed, (ulong)id);
            People = who.People;
            Face = who.Face;
            Age = who.Age;
            Complexion = who.Complexion;
            Height = who.Height;
            Voice = ResidentAppearance.VoiceOf(Face, Age);
        }
    }

    public struct Resident
    {
        public int Id;
        public Trade Occupation;
        public MarketRole Role; // mounted job, None on earlier charts
        public Identity Identity;
        public Home Home;
        public Motion Motion;
        public Job Job;
        public Errand Errand;
        public Point Destination;
        public Goods Load;
        public int LoadKg, CapacityKg, Meals, Deliveries, DelayedTicks, Misses;
        public float Hunger, Fatigue, Metres, Patience, Curiosity;
        public Point Position => Motion.Position;
        public Point Velocity => Motion.Velocity;
        public Point Gaze => Motion.Gaze;
        public float Y => Motion.Y;
        public float Yaw => Motion.Yaw;
        public float Phase => Motion.Phase;
        public float Speed => Motion.Speed;
        public float Slope => Motion.Slope;
        public float Wetness => Motion.Wetness;
        public float Effort => Motion.Effort;
        public float Pressure => Motion.Pressure;
        public bool Moving => Motion.Moving;
        // Rest remains the actual job on a bed. Family members can
        // sit without sleeping or changing the saved household duties.
        public Job Posture => Job == Job.Rest && Errand == Errand.Bed && Home.Fitted && Phase >= .32f &&
            LoadKg == 0 && !Moving && Position.Distance(Home.Bed) < .07f ? Job.Sit : Job;
        public bool InBed => Job == Job.Sleep && Home.Inside(Position) && Position.Distance(Home.Bed) < 0.07f;
    }

    public struct Sheep
    {
        public int Id;
        public Motion Motion;
        public SheepPose Pose;
        public Point Bed, Destination;
        public float Size, Hunger, Thirst, Fatigue, Metres;
        public int Drinks, GrazedGrams, FedGrams;
        public Point Position => Motion.Position;
        public Point Velocity => Motion.Velocity;
        public float Y => Motion.Y;
        public float Yaw => Motion.Yaw;
        public float Phase => Motion.Phase;
        public float Speed => Motion.Speed;
    }

    public struct Bird
    {
        public int Id, KernelsEaten;
        public Point Position, Velocity;
        public float Y, Yaw, Phase, Climb;
        public bool Airborne, Feeding, Singing;
        public float Speed => Velocity.Length;
    }

    // The voyage owner supplies only a physical observation. A claim is an
    // intent. Ownership changes exclusively through the caller's resolution.
    public readonly struct CargoObservation
    {
        public readonly Point Position;
        public readonly float Y;
        public readonly bool Present;
        public readonly Grip Grip;
        public readonly int Holder;
        public CargoObservation(Point at, float y, Grip grip, int holder = -1)
        {
            if (!at.Finite || !Rules.Finite(y) || grip > Grip.Secured) throw new ArgumentException("Invalid cargo");
            Position = at; Y = y; Grip = grip; Holder = holder; Present = true;
        }
    }
}

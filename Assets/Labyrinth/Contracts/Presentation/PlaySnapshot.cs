using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // A resolved body, in world metres. Yaw is in radians, positive toward +X.
    public readonly struct PropPose
    {
        public readonly Point At;
        public readonly float Bottom, Yaw;
        public readonly bool Visible;
        public PropPose(Point at, float bottom, float yaw = 0, bool visible = true)
        {
            At = at; Bottom = bottom; Yaw = yaw; Visible = visible;
        }
    }

    // In priority order from the same query that admits the local command.
    // Informational states such as Opening and SoldOut have no key binding.
    public enum OfferKind : byte
    {
        Ashore, Home, CallBoat, OpenChest, Opening, Lift, Reclaim, Pass, Stow, Lowering,
        DropCargo, Rescue, Buy, SoldOut, TooDear, Packed, Pump, Latch, TakeFruit, DropFruit,
        GripWeight, ReleaseWeight, RecoverWeight, Sleep, Next, Retry, CancelReach, Use,
        BuySpear, BuyWraps, Talk, Report, Strike, Equipped, NeedCredit, Working
    }

    public readonly struct PlayOffer
    {
        public readonly OfferKind Kind;
        public readonly int Target; // crew for Pass/Rescue, resident for Talk/Report, -1 for counter or none
        public readonly int Price, Stock;
        public readonly string Item; // short display name for food or a mechanism
        public PlayOffer(OfferKind kind, int target = -1, int price = 0, int stock = 0, string item = null)
        {
            Kind = kind; Target = target; Price = price; Stock = stock; Item = item;
        }
    }

    public enum ContactKind : byte
    {
        Foot, Grip, Release, Impact, Splash, Voice, Bell, Mechanism, Chest, Secure, Trade, Rescue, Thrust,
        // Runs. Source is a seat, a foe or a bell, or -1. A Thrust is a sailor's
        // spear from a seat, or anything else that sweeps the air from -1.
        Hit, Struck, Felled, Growl, Tell, Burst, Chime, Gain, Break, Spikes, Click, Wake
    }

    public readonly struct PlayContact
    {
        // Sequence identifies the confirmed cause within Run. Order by (Tick, Sequence).
        public readonly ulong Tick, Sequence;
        public readonly ContactKind Kind;
        public readonly int Source;
        public readonly Point At;
        public readonly float Y, Loudness; // metres and normalized 0..1 source level
        public PlayContact(ulong tick, ulong sequence, ContactKind kind, int source, Point at, float y, float loudness)
        {
            Tick = tick; Sequence = sequence; Kind = kind; Source = source; At = at; Y = y; Loudness = loudness;
        }
    }

    // Optional inhabitants in stable ID order. Intent never comes from the camera.
    public enum ActorKind : byte { Resident, Sheep, Bird, Hunter }

    public readonly struct ResidentAppearance
    {
        public readonly ulong Face, People;
        public readonly int Age;
        public readonly float Height, Complexion;
        public readonly Trade Occupation;
        public ResidentAppearance(ulong face, ulong people, int age, float height, float complexion, Trade occupation)
        {
            Face = face; People = people; Age = age; Height = height;
            Complexion = complexion; Occupation = occupation;
        }

        // A person's register follows their face and age, including
        // family members. Both are already in the room observation.
        public static float VoiceOf(ulong face, int age = 17)
        {
            float voice = .80f + .43f * Rules.Unit(face, 4);
            return age < 17 ? voice * (1 + .035f * (17 - age)) : voice;
        }

        // Occupation is supplied after the household or tenancy is chosen.
        // No appearance draw influences prices, abilities or a job.
        public static ResidentAppearance Local(ulong seed, ulong person, Trade occupation = default)
        {
            ulong people = Rules.Stream(seed, 0x50454f504c45);
            ulong face = Rules.Stream(people, person + 1);
            int age = 18 + (int)(Rules.Stream(face, 1) % 58);
            float complexion = Rules.Clamp(.15f + .70f * Rules.Unit(people, 90) +
                                            (Rules.Unit(face, 2) - .5f) * .29f, 0, 1);
            return new ResidentAppearance(face, people, age, 1.49f + .43f * Rules.Unit(face, 3),
                                          complexion, occupation);
        }
    }

    public readonly struct ActorPose
    {
        public readonly int Id;
        public readonly ActorKind Kind;
        public readonly PropPose Body;
        public readonly Point Velocity, Attention; // m/s and world point
        public readonly float LoadKg;
        public readonly float Phase, Slope, Climb, Size; // cycles, rise/run, vertical m/s, scale
        public readonly byte Pose;
        public readonly bool Airborne, Feeding, Singing;
        public readonly ResidentAppearance? Appearance;
        public ActorPose(int id, ActorKind kind, PropPose body, Point velocity, Point attention, float loadKg = 0,
            float phase = 0, float slope = 0, float climb = 0, byte pose = 0,
            bool airborne = false, bool feeding = false, bool singing = false, float size = 1,
            ResidentAppearance? appearance = null)
        {
            Id = id; Kind = kind; Body = body; Velocity = velocity; Attention = attention; LoadKg = loadKg;
            Phase = phase; Slope = slope; Climb = climb; Pose = pose;
            Airborne = airborne; Feeding = feeding; Singing = singing;
            Size = size;
            Appearance = appearance;
        }
    }

    // A published view is read-only, including its lists. Keep the most recent
    // two distinct snapshots stable for interpolation. Use the same IIsland
    // instance until the chart changes. Run changes on next island or retry.
    public sealed class PlaySnapshot
    {
        public IIsland Island, Next; // here, and where the expedition after this one lands
        public PlayBuild Authority;
        public ulong Tick;
        public uint Run;
        public int Seat, Phase, Clock, LidTicks; // local seat, launch phase, day and lid in ticks
        public bool Won, Wipe;
        public byte HunterHealth = Rules.HunterHealth, HunterStun;
        public IReadOnlyList<Sailor> Crew = Array.Empty<Sailor>(); // Rules.Crew entries in seat order
        public Point Wind; // m/s
        public float Rain; // 0..1
        public float Entrance, Gate, Shortcut, Sluice; // clear lifts in metres
        public float PanDepression, PlateDepression; // metres down from rest
        public PropPose Cargo, Ballast, Barrel, Fruit;
        public Grip Grip;
        public int BarrelHolder = -1; // crew seat or -1 when free
        public int Holder = -1; // seat or resident ID, according to Grip
        public int ReachingSeat = -1, ReachTicks; // unloaded reach, before ownership changes
        public IReadOnlyList<ulong> EarlierVoyages = Array.Empty<ulong>();
        public RunState Hunt;       // null aboard a voyage from before runs
        public RunPlan HuntPlan;
        public IReadOnlyList<PlayOffer> Offers = Array.Empty<PlayOffer>();
        public IReadOnlyList<PlayContact> Contacts = Array.Empty<PlayContact>();
        public IReadOnlyList<WildEncounter> Encounters = Array.Empty<WildEncounter>();
        public IReadOnlyList<ActorPose> Actors = Array.Empty<ActorPose>();
#if LABYRINTH_VALIDATION
        // The same instant with another cast, for load studies only.
        public PlaySnapshot Presenting(IReadOnlyList<ActorPose> actors)
        {
            var copy = (PlaySnapshot)MemberwiseClone();
            copy.Actors = actors;
            return copy;
        }
#endif
    }
}

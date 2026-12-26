using System;
using System.IO;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Simulation;

namespace Labyrinth.Session
{
    // The expedition owns the village and its clock. UnityContacts attaches the
    // current population to the same world after each Bind, including Restore.
    public sealed class VillageLife : IVoyageLife, IVoyageWeather, IVoyageCalendar, IVoyageSpeakers, IVoyageCargoObserver,
                                      IVoyageCounter, IVoyagePedestrians, IVoyageFamilies, IVoyageWoods
    {
        public Village Village { get; private set; }
        CargoObservation cargo;
        float daylight;
        bool families;

        public void Invite(bool all) => families = all;
        public void Plant(Woods woods) => Village.Plant(woods);

        public void Bind(IIsland island, byte[] saved)
        {
            cargo = default;
            daylight = island.Climate.DaylightHours;
            Village = saved == null ? new Village(island, families) : Village.Restore(island, saved);
        }

        public byte[] Save() => Village.Save();
        public byte Stock => Village.Stock;
        int IVoyageCalendar.Clock => Village.Clock;
        ReadOnlySpan<Resident> IVoyagePedestrians.Residents => Village.Residents;
        void IVoyagePedestrians.Approach(int id, BodyId source, Point pressure, float separation) =>
            Village.Approach(id, source == BodyId.Tideglass ? -1 : (int)source, pressure, separation);

        public int ResidentCount => Village.Residents.Length;
        public bool CanAnswer(int id, Sailor visitor) => Village.CanAnswer(id, visitor);
        public void Answer(int id, int seat, Point at) => Village.Answer(id, seat, at);
        public bool CanBuy(Sailor buyer) => Village.CanBuy(buyer);
        public bool TryBuy(int seat, ref Sailor buyer) => Village.TryBuy(seat, ref buyer);

        public bool AtCounter(Sailor buyer, out OfferStatus status)
        {
            var offer = Village.Offer(buyer);
            status = offer switch
            {
                SupplyOffer.SoldOut => OfferStatus.SoldOut,
                SupplyOffer.Packed => OfferStatus.Packed,
                SupplyOffer.TooDear => OfferStatus.TooDear,
                _ => OfferStatus.None
            };
            return offer != SupplyOffer.None;
        }

        public Air At(uint run, ulong tick, int clock)
        {
            if (Village.Tick != tick || Village.Clock != clock)
                throw new InvalidDataException("The settlement and voyage clocks disagree.");
            return new Air(daylight, Village.Weather.Rain, Village.Weather.Wind);
        }

        public void ObserveCargo(Body body, Grip grip, int carrier) =>
            cargo = body.Active ? new CargoObservation(body.Position, body.Y + Harbor.CargoHalfHeight, grip, carrier)
                                : default;

        public void Step(ulong tick, int clock, ReadOnlySpan<Sailor> crew, ReadOnlySpan<Command> intents) =>
            Village.Step(tick, clock, crew, intents, cargo);

        public bool TryClaim(in ExpeditionSnapshot observation, out int id)
        {
            id = Village.Claimant;
            return id >= 0 && observation.Tick == Village.Tick;
        }

        public bool TryCarrier(int id, out Body resident)
        {
            resident = default;
            if ((uint)id >= Village.Residents.Length) return false;
            var person = Village.Residents[id];
            if (person.Id != id) return false;
            resident = new Body(person.Position, person.Y, person.Yaw, person.Velocity, person.Motion.RiseSpeed);
            return true;
        }

        public void Dispose() => Village = null;
    }
}

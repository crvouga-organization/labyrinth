using System;
using System.Collections.Generic;
using System.Linq;
using Labyrinth.Contracts;

namespace Labyrinth.Migration.Checkpoints
{
    public enum Origin { World, Water, Landing, Market, Field, Launch, Cradle, Pier, Carrier, Coffer }
    public sealed record Placement(string Role, Origin Origin, Xz Offset, float? FeetY);

    internal sealed partial class Reader
    {
        private static bool Finite(Xz p) => p != null && float.IsFinite(p.X) && float.IsFinite(p.Z);

        // Keep each position in its own frame. An offset describes where to
        // start clearance checks. Never silently move an obstructed traveller.
        private Placement[] Locate(CheckpointTransfer s, CheckpointChart binding, bool inlet)
        {
            var sites = new List<Placement>();
            var landing = s.Layout.Refuge;
            var shift = s.Reconstruction.TownShift;
            var market = inlet ? new Xz(binding.Market.X - shift.X, binding.Market.Z - shift.Z)
                               : new Xz(-3.8f, -342);
            bool voyage = !s.Reconstruction.InitializePrize;
            var boat = voyage ? s.Mechanisms.Bodies.First(b => b.Role == "launch").Pose.Position : null;
            var seat = s.Mechanisms.Cradle?.Pose.Position;
            var pier = s.Mechanisms.Pier;
            bool homeShip = s.Mechanisms.Bodies.Any(b => b.Role == "lid");
            static Xz Plan(Xyz p) => new Xz(p.X, p.Z);
            void Add(string role, Origin origin, Xz at, float? y, Xz center = null, float floor = 0)
            {
                var offset = center == null ? at : new Xz(at.X - center.X, at.Z - center.Z);
                Check(Finite(offset) && (!y.HasValue || float.IsFinite(y.Value - floor)), "placement offset");
                sites.Add(new Placement(role, origin, offset, y - floor));
            }

            void LocateActor(string role, Xz at, float? y)
            {
                if (voyage && y < Harbor.Sea)
                {
                    Add(role, Origin.Water, at, y);
                    return;
                }
                // A loose fruit has only a footprint. A swimmer can be below
                // the same footprint without being supported by the deck.
                if (voyage && (!y.HasValue || y >= Harbor.Deck - 0.2f && y <= Harbor.Deck + 1.5f))
                {
                    if (homeShip && Math.Abs(at.X - (seat.X - 1.62f)) <= 3.25f &&
                        Math.Abs(at.Z - (seat.Z - 3.05f)) <= Harbor.ShipHalfLength)
                    {
                        Add(role, Origin.Cradle, at, y, Plan(seat), Harbor.Deck);
                        return;
                    }
                    if (Math.Abs(at.X - boat.X) <= Harbor.BoatHalfWidth && Math.Abs(at.Z - boat.Z) <= Harbor.BoatHalfLength)
                    {
                        Add(role, Origin.Launch, at, y, Plan(boat), Harbor.Deck);
                        return;
                    }
                    if (pier != null && Math.Abs(at.X - pier.Pose.Position.X) < pier.Shape.Parameters[0] &&
                        Math.Abs(at.Z - pier.Pose.Position.Z) < pier.Shape.Parameters[2])
                    {
                        Add(role, Origin.Pier, at, y, Plan(pier.Pose.Position), Harbor.Deck);
                        return;
                    }
                }
                float dx = Math.Abs(at.X - landing.X), dz = at.Z - landing.Z;
                bool yard = inlet ? dx <= 64 && dz >= -24 && dz <= 96
                    : landing.Z > -1 ? at.Z < 8
                    : landing.Z > -100 ? at.Z < -28
                    : dx < 33 && dz >= -0.01f && dz < 42;
                if (yard) Add(role, Origin.Landing, at, y, landing);
                else Add(role, Origin.World, at, y);
            }

            foreach (Seat p in s.Crew.Where(p => p.Participated))
            {
                string role = ActorRoles[p.Id];
                if (!homeShip && s.Cargo.Grip == Grip.Stowing && s.Cargo.Owner == p.Id)
                    Add(role, Origin.Cradle, p.Actor.Position, p.Actor.Y, Plan(seat), Harbor.Deck);
                else LocateActor(role, p.Actor.Position, p.Actor.Y);
            }
            var d = s.District;
            LocateActor("barrel", d.Barrel.Position, d.Barrel.Y);
            LocateActor("grazer", d.Grazer.Position, d.Grazer.Y);
            LocateActor("hunter", d.Hunter.Position, d.Hunter.Y);
            if (d.Fruit != null) LocateActor("fruit", d.Fruit, null);
            if (s.Village != null)
                foreach (Resident person in s.Village.Residents)
                {
                    bool field = person.Needs?.Trip?.Errand is Errand.Out or Errand.Back or Errand.Reaping or Errand.Field;
                    Add($"resident/{person.Id}", field ? Origin.Field : Origin.Market,
                        person.Body.Position, person.Body.Y, field ? null : market);
                }
            if (voyage)
            {
                var body = s.Mechanisms.Bodies.First(b => b.Role == "tideglass").Pose.Position;
                var at = Plan(body);
                float y = body.Y - Harbor.CargoHalfHeight;
                if (s.Cargo.Owner is byte id)
                {
                    var owner = s.Cargo.Grip == Grip.Resident ? s.Village.Residents[id].Body : s.Crew[id].Actor;
                    Add("tideglass", Origin.Carrier, at, y, owner.Position, owner.Y);
                }
                else if (s.Cargo.Won) Add("tideglass", Origin.Cradle, at, y, Plan(seat), Harbor.Deck);
                else if (!s.Cargo.Found && Near(body, s.Layout.Prize.X, s.Layout.Prize.Z, 0.02f))
                    Add("tideglass", Origin.Coffer, at, y, s.Layout.Prize);
                else LocateActor("tideglass", at, y);
            }
            return sites.ToArray();
        }
    }
}

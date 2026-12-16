using System;

namespace Labyrinth.Contracts
{
    public readonly struct Stem
    {
        public readonly Point At;
        public readonly float Height;
        public readonly ulong Identity;
        public Stem(Point at, float height, ulong identity)
        {
            if (!at.Finite || !Rules.Finite(height) || height <= 0) throw new ArgumentException("Invalid stem");
            At = at; Height = height; Identity = identity;
        }
    }

    public readonly struct Climate
    {
        // Monthly precipitation, latitude in radians, relative land cover and solar hours at voyage start.
        public readonly float RainMm, Latitude, DaylightHours, Humidity, HeatC;
        public Climate(float rainMm, float latitude, float daylightHours, float humidity, float heatC)
        {
            if (!(rainMm >= 0 && rainMm <= 5000 && MathF.Abs(latitude) <= MathF.PI / 2 &&
                  daylightHours > 0 && daylightHours <= 24 && humidity >= 0 && humidity <= 1 &&
                  heatC > -100 && heatC < 100)) throw new ArgumentException("Invalid climate");
            RainMm = rainMm; Latitude = latitude; DaylightHours = daylightHours;
            Humidity = humidity; HeatC = heatC;
        }
    }

    public readonly struct Farm
    {
        public readonly int Farmer;
        public readonly Point Gate, Near, Crop, Far, Pasture, Shelter, Drink, Water, Outward;
        public Farm(int farmer, Point gate, Point near, Point crop, Point far, Point pasture,
                    Point shelter, Point drink, Point water, Point outward)
        {
            if (farmer < 0 || !gate.Finite || !near.Finite || !crop.Finite || !far.Finite ||
                !pasture.Finite || !shelter.Finite || !drink.Finite || !water.Finite ||
                !outward.Finite || MathF.Abs(outward.Length - 1) > 0.001f)
                throw new ArgumentException("Invalid farm");
            Farmer = farmer; Gate = gate; Near = near; Crop = crop; Far = far;
            Pasture = pasture; Shelter = shelter; Drink = drink; Water = water; Outward = outward;
        }
    }

    public readonly struct Portal
    {
        public readonly Point Center, Outward;
        public readonly float Base, HalfWidth;
        public Portal(Point center, Point outward, float floor, float halfWidth = 2)
        {
            if (!center.Finite || !outward.Finite || MathF.Abs(outward.Length - 1) > 0.0001f ||
                !Rules.Finite(floor) || !(halfWidth > 0 && halfWidth < 100))
                throw new ArgumentException("Invalid portal");
            Center = center; Outward = outward; Base = floor; HalfWidth = halfWidth;
        }
        public Point Along(float distance) => Center + Outward * distance;
    }

    // The first lock raises a second way home. The inner sluice guards the coffer.
    public readonly struct Works
    {
        public readonly Portal Entrance, Lock, Shortcut, Sluice;
        public readonly Point Pan, Ballast, Plate, Barrel, Fruit, Pen, Den, Latch, Chest;

        public Works(Portal entrance, Portal gate, Portal shortcut, Point pan, Point ballast,
                     Portal sluice, Point plate, Point barrel, Point fruit, Point pen,
                     Point den, Point latch, Point chest)
        {
            if (!pan.Finite || !ballast.Finite || !plate.Finite || !barrel.Finite || !fruit.Finite ||
                !pen.Finite || !den.Finite || !latch.Finite || !chest.Finite)
                throw new ArgumentException("Invalid district");
            Entrance = entrance; Lock = gate; Shortcut = shortcut; Pan = pan; Ballast = ballast;
            Sluice = sluice; Plate = plate; Barrel = barrel; Fruit = fruit;
            Pen = pen; Den = den; Latch = latch; Chest = chest;
        }
    }
}

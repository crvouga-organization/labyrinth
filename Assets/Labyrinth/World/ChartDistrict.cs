using System;
using System.Collections.Generic;
using System.IO;
using Labyrinth.Contracts;

namespace Labyrinth.World
{
    internal static partial class ChartCodec
    {
        static int Count(BinaryReader r, int min, int max)
        {
            int n = r.ReadInt32();
            Check(n >= min && n <= max, "Count outside the bank budget");
            return n;
        }

        static float Number(BinaryReader r, float min, float max)
        {
            float f = r.ReadSingle();
            Check(f >= min && f <= max, "Invalid measurement");
            return f;
        }

        static void Write(BinaryWriter w, Point p) { w.Write(p.X); w.Write(p.Z); }
        static void Write(BinaryWriter w, Block b) { Write(w, b.Center); Write(w, b.Half); w.Write(b.Top); }
        static void Write(BinaryWriter w, Portal p)
        {
            Write(w, p.Center); Write(w, p.Outward); w.Write(p.Base); w.Write(p.HalfWidth);
        }

        static Point PointAt(BinaryReader r, float bound = 1800) =>
            new Point(Number(r, -bound, bound), Number(r, -bound, bound));
        static Block BlockAt(BinaryReader r, float half = 10) =>
            new Block(PointAt(r), PointAt(r, half), Number(r, -60, 180));
        static Portal PortalAt(BinaryReader r) =>
            new Portal(PointAt(r, 96), PointAt(r, 1), Number(r, -60, 160), Number(r, 2, 2));

        static void WriteDistrict(BinaryWriter w, SurveyedIsland i)
        {
            var s = i.Site;
            Write(w, i.Frame.Origin); Write(w, i.Frame.North);
            w.Write(i.Offers); w.Write(s.Id); w.Write(s.Score);
            w.Write(s.Fisheries); w.Write(s.Shelter); w.Write(s.Power); w.Write(s.Gap);
            w.Write(i.Bays.Count);
            foreach (var b in i.Bays)
            {
                w.Write((ushort)b.Index); w.Write(b.Band); w.Write(b.Clearance); w.Write(b.Distance);
            }
            var p = i.Port;
            Write(w, p.Center); Write(w, p.Landing); Write(w, p.Beacon); Write(w, p.Wheel);
            Write(w, p.Well); Write(w, p.Market); Write(w, p.Exit); Write(w, p.Bridge);
            Write(w, p.Counter); Write(w, p.Seller);
            w.Write((byte)p.Supplier); w.Write(p.Price); w.Write(p.Stock); w.Write(p.Abandoned);
            if (i.Atlas?.RegionalFlora == true)
            {
                w.Write((byte)p.Harbor.Bays);
                w.Write((sbyte)(p.Harbor.Wharf.FishSide * p.Harbor.Wharf.Count));
            }
            var f = i.Farm;
            w.Write(f.Farmer); Write(w, f.Gate); Write(w, f.Near); Write(w, f.Crop); Write(w, f.Far);
            Write(w, f.Pasture); Write(w, f.Shelter); Write(w, f.Drink); Write(w, f.Water); Write(w, f.Outward);
            var a = i.Works;
            Write(w, a.Entrance); Write(w, a.Lock); Write(w, a.Shortcut); Write(w, a.Sluice);
            Write(w, a.Pan); Write(w, a.Ballast); Write(w, a.Plate); Write(w, a.Barrel);
            Write(w, a.Fruit); Write(w, a.Pen); Write(w, a.Den); Write(w, a.Latch); Write(w, a.Chest);
            w.Write(i.Plots.Count);
            foreach (var lot in i.Plots)
            {
                Write(w, lot.Walls); Write(w, lot.Door); w.Write((byte)lot.Use);
            }
            w.Write(i.Walls.Count);
            foreach (var wall in i.Walls) Write(w, wall);
            w.Write(i.Trees.Count);
            foreach (var tree in i.Trees)
            {
                Write(w, tree.At); w.Write(tree.Height); w.Write(tree.Identity);
            }
            w.Write(i.Road.Count);
            foreach (var point in i.Road) Write(w, point);
            foreach (var c in i.History)
            {
                w.Write(c.Houses); w.Write(c.Occupied); w.Write(c.Arrivals); w.Write(c.Departures);
                w.Write(c.Repairs); w.Write(c.Fish); w.Write(c.Grain); w.Write(c.Imports); w.Write(c.Shortage);
            }
            w.Write(i.Rejections.Count);
            foreach (string reason in i.Rejections)
            {
                byte[] bytes = Text.GetBytes(reason);
                Check(bytes.Length <= 256, "Rejection detail too large");
                w.Write((ushort)bytes.Length);
                w.Write(bytes);
            }
        }

        static Reservation ReadReservation(BinaryReader r, Terrain land, Point origin)
        {
            int count = Count(r, Reservation.Required, Reservation.Limit);
            var bays = new Bay[count];
            var seen = new bool[Reservation.Total];
            int band = 5;
            for (int j = 0; j < count; j++)
            {
                int index = r.ReadUInt16();
                byte next = r.ReadByte(), clear = r.ReadByte();
                ushort distance = r.ReadUInt16();
                Check(index > Reservation.Side && index < Reservation.Total - Reservation.Side - 1 &&
                      index % Reservation.Side != 0 && index % Reservation.Side != Reservation.Side - 1 &&
                      !seen[index] && next > 0 && (next == band || next == band - 1) &&
                      clear > 0 && clear < Reservation.Side / 2 && distance % Reservation.Pitch == 0 &&
                      distance <= j * Reservation.Pitch && (distance != 0 || j == 0) &&
                      Reservation.Usable(land, index), "Invalid reservation");
                seen[index] = true;
                bays[j] = new Bay(index, next, clear, distance);
                band = next;
            }
            Check(bays[0].Geographic.Equals(origin) && bays[0].Band == 5 && band == 1, "Missing band or heart");
            return new Reservation(land, origin, bays);
        }

        static Wharf ReadWharf(BinaryReader reader)
        {
            int side = reader.ReadSByte();
            Check(Math.Abs(side) <= 2, "Invalid wharf");
            return side == 0 ? default : new Wharf(Math.Sign(side), Math.Abs(side) == 2);
        }

        static Plan ReadDistrict(BinaryReader r, Terrain land, Occupation ground, bool ports, bool wharves)
        {
            var frame = new Geography(PointAt(r, Terrain.Extent), PointAt(r, 1));
            int offers = Count(r, 1, Terrain.Length * 128);
            int id = Count(r, 0, Terrain.Length * 128 - 1), score = r.ReadInt32();
            float fish = Number(r, 0, 1), shelter = Number(r, 0, 1), power = Number(r, 0, 10000);
            float gap = Number(r, 90, 2000);
            var reserve = ReadReservation(r, land, frame.Origin);
            var port = new Port(PointAt(r), PointAt(r), PointAt(r), PointAt(r), PointAt(r), PointAt(r),
                                PointAt(r), BlockAt(r), PointAt(r), PointAt(r), (Supplier)r.ReadByte(),
                                r.ReadByte(), r.ReadByte(), r.ReadByte() switch
                                {
                                    0 => false, 1 => true, _ => throw new InvalidDataException("Bad occupancy flag")
                                }, ports ? r.ReadByte() : Harbor.IssuedBays, wharves ? ReadWharf(r) : default);
            Check(!ports || port.Harbor.Bays >= Harbor.WorkingBays, "Incomplete wharf");
            var site = new Offer(frame, port.Landing, port.Wheel, port.Bridge, id, score,
                                 fish, shelter, power, gap, port.Harbor.Bays);
            if (wharves)
            {
                var layout = WorkingShore.Fit(land, site);
                Check(port.Harbor.Wharf.FishSide == layout.FishSide && port.Harbor.Wharf.Store == layout.Store,
                      "Wharf differs from its bank");
            }
            var rejected = new List<string>();
            var plan = new Plan(land, reserve, site, offers, rejected, ground) { Port = port };
            plan.Farm = new Farm(Count(r, 0, Settlement.MaxPlots - 1), PointAt(r), PointAt(r),
                PointAt(r), PointAt(r), PointAt(r), PointAt(r), PointAt(r), PointAt(r), PointAt(r, 1));
            Portal entrance = PortalAt(r), gate = PortalAt(r), shortcut = PortalAt(r), sluice = PortalAt(r);
            plan.Works = new Works(entrance, gate, shortcut, PointAt(r, 100), PointAt(r, 100),
                sluice, PointAt(r, 100), PointAt(r, 100), PointAt(r, 100), PointAt(r, 100),
                PointAt(r, 100), PointAt(r, 100), PointAt(r, 100));
            int plots = Count(r, 6, Settlement.MaxPlots);
            for (int j = 0; j < plots; j++)
                plan.Plots.Add(new Plot(BlockAt(r, ports ? 6 : 4), PointAt(r), (Trade)r.ReadByte()));
            int walls = Count(r, 1, 640);
            for (int j = 0; j < walls; j++)
            {
                var b = BlockAt(r, 7);
                Check(MathF.Abs(b.Center.X) <= 96 && MathF.Abs(b.Center.Z) <= 96 &&
                      (b.Half.X == 0.65f || b.Half.Z == 0.65f), "Invalid stone");
                plan.Walls.Add(b);
            }
            int trees = Count(r, 0, Woodland.MaxTrees);
            for (int j = 0; j < trees; j++)
                plan.Trees.Add(new Stem(PointAt(r), Number(r, 1, 32), r.ReadUInt64()));
            int road = Count(r, 3, Travel.RoadLimit);
            for (int j = 0; j < road; j++) plan.Road.Add(PointAt(r));
            for (int j = 0; j < Settlement.Generations; j++)
            {
                int houses = Count(r, 6, Settlement.MaxPlots);
                plan.History.Add(new Census(houses, Count(r, 0, houses), Count(r, 0, houses), Count(r, 0, 64),
                    Count(r, 0, houses), Count(r, 0, 256), Count(r, 0, 256), Count(r, 0, 256), Count(r, 0, 256)));
            }
            int failures = Count(r, 0, 300);
            for (int j = 0; j < failures; j++)
            {
                int size = r.ReadUInt16();
                Check(size > 0 && size <= 256, "Oversize site diagnostic");
                var reason = r.ReadBytes(size);
                Check(reason.Length == size, "Short site diagnostic");
                rejected.Add(Text.GetString(reason));
            }
            return plan;
        }
    }
}

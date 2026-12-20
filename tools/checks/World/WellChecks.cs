using System;
using System.Linq;
using Labyrinth.Audio;
using Labyrinth.Checks.Journey;
using Labyrinth.Contracts;
using Labyrinth.Life;
using Labyrinth.Player;
using Labyrinth.Simulation;
using Labyrinth.Tests.Journey;
using Labyrinth.World;
using static Labyrinth.Checks.Program;

namespace Labyrinth.Checks
{
    internal static partial class WorldSuite
    {
        static partial void CheckWell(SurveyedIsland island)
        {
            var well = new Wellhead(island);
            var sites = island.Atlas.Town.Sites.ToArray();
            int i = Array.FindIndex(sites, x => x.Kind == Feature.Well);
            SiteRecord site = sites[i];
            var soil = island.Atlas.Land[site.Cell];
            float dig = MathF.Max(0, site.Y - AfterTime.HeadCm(soil) * .01f);
            var record = new AtlasAddress(AtlasPage.Town, site.Cell, i + 1);
            var note = AtlasInspector.Read(island.Atlas, record);
            Require(island.Frame.ToWorld(site.At).Distance(well.Center) < .001f && well.Base == site.Y &&
                    island.Sample(island.Port.Well).Y == site.Y && site.Radius == .944f && site.Height == .93f,
                    $"The occupied well on {island.Seed} moved from {site.Y} to {well.Base} m");
            Require(site.Subtype == 1 + (int)MathF.Floor(dig * 10 + .5f) &&
                    note.Text.Contains(FormattableString.Invariant($"{(site.Subtype - 1) / 10f:F1} m below ground")) &&
                    MathF.Abs(Wellhead.Lift(island) - .93f - dig) <= .0501f &&
                    note.Links.Any(x => x.Recorded && x.To.Page == AtlasPage.Land && x.To.Cell == site.Source),
                    $"Lost the well, its dig or its source on {island.Seed}");

            // Change only the measured water level under the same footing.
            int change = site.Subtype > 245 ? -10 : 10;
            sites[i].Subtype = (byte)(site.Subtype + change);
            var lower = new MarketHistory(island, sites: sites);
            Require(MathF.Abs(Wellhead.Lift(lower) - Wellhead.Lift(island) - change / 10f) < .0001f &&
                    new Wellhead(lower).Stance.Equals(well.Stance) && ReferenceEquals(lower.Atlas.Land, island.Atlas.Land),
                    "Changing the water table did not change the lift or moved dry land");
            sites[i].Subtype = 0;
            var issued = new MarketHistory(island, sites: sites);
            Require(Wellhead.Reading(0) == 1 && Wellhead.Depth(1) == 0 && Wellhead.Depth(0) == null &&
                    Wellhead.Lift(issued) == Wellhead.Lip + 1 &&
                    AtlasInspector.Read(issued.Atlas, record).Text.Contains("unmeasured"),
                    "Unmeasured depth on an issued chart");

            CheckWellContacts(island);
            var ground = new Ground(island, !island.Port.Abandoned);
            var walk = new PedestrianSearch(ground, island);
            foreach (var address in new[] { island.Port.Landing, island.Port.Market })
                Require(Rules.Finite(walk.Metres(address, well.Stance, .05f, .265f)) &&
                        Rules.Finite(walk.Metres(well.Stance, address, .05f, .315f)),
                        $"No loaded return to {address} on {island.Seed}");
            for (int j = 1; j < island.Road.Count; j++)
                Require(!well.Crosses(island.Road[j - 1], island.Road[j], Travel.Load), "Freight across the well");
        }

        internal static void CheckWellContacts(IIsland island)
        {
            var well = new Wellhead(island);
            var ground = new Ground(island, !island.Port.Abandoned);
            var center = well.Center;
            var x = new Point(2, 0);
            var z = new Point(0, 2);
            Require(!well.Egress(center, center, .265f) && !well.Egress(center + z, center, .265f) &&
                    !well.Egress(center + z * .25f, center - z, .265f) &&
                    !well.Egress(center + new Point(.88f, .10f), center + new Point(.99f, -.10f), .265f) &&
                    well.Egress(center + new Point(1.26f, .10f), center + new Point(1.5f, -.10f), .265f) &&
                    well.Egress(center + z * .25f, center + z * .26f, .265f),
                    "An embedded save can only step outwards");
            Require(!ground.Clear(center, center, .3f) && !ground.Dry(center, 0) &&
                    ground.Dry(well.Stance, .315f) && well.InReach(well.Stance, ground.Height(well.Stance)) &&
                    !well.InReach(well.Stance, well.Base + 1) && !well.InReach(center - well.Outward * 1.5f, well.Base),
                    $"Well footing or reach on {island.Seed}");
            foreach (var d in new[] { x, z, x + z, x - z })
            {
                Require(!ground.Clear(center - d, center + d, .30f) &&
                        !ground.Clear(center + d, center - d, .315f), "Free passage through masonry");
            }
            Point graze = center + new Point(1.31f, 0);
            Require(well.Crosses(graze - z, graze + z, .25f) &&
                    !well.Crosses(center + x - z, center + x + z, .315f) &&
                    !well.Crosses(center + new Point(0, 1.25f), center + z, .265f) &&
                    well.Crosses(center + new Point(0, 1.25f), center + z, .315f), "Axle or basket clearance");

            using var contacts = new SurveyContacts();
            var frame = new MotionFrame();
            contacts.Bind(island, frame);
            void Ray(Point along, float rise, bool clear, bool deferred = false)
            {
                float y = well.Base + rise;
                Point a = center - along, b = center + along;
                Require(contacts.Clear(a, y, b, y) == (deferred || clear) && ground.Visible(a, y, b, y) == clear,
                        $"Well sight line at {rise} m on {island.Seed}");
                var sound = new SoundContact(Cue.Foot, b, y).Screened(island, new AcousticScene(a, y, 0));
                Require(clear ? sound.Obstruction == 0 : sound.Obstruction >= .78f,
                        $"Well sound path at {rise} m on {island.Seed}");
            }
            Ray(z, .68f, false);
            Ray(z, 1.42f, true);
            Ray(x, 1.42f, false);
            Ray(z, 1.79f, false);
            Ray(x, 2.71f, false);
            Ray(x, 3.25f, true);

            // An issued checkpoint may have a held or loose Tideglass
            // where new stone belongs. Only that overlap delays installation.
            void Cargo(Point position, float y) => frame.Bodies[(int)BodyId.Tideglass] =
                new BodyDrive(new Body(position, y), Harbor.CargoKg, Harbor.CargoRadius,
                              Harbor.CargoHalfHeight * 2, default, 0);
            foreach (float y in new[] { well.Base, well.Base + .63f })
            {
                Cargo(center, y);
                contacts.Bind(island, frame);
                Ray(z * .35f, .84f, false, deferred: true);
                Ray(x, 1.79f, false, deferred: true);
                contacts.Solve(frame, new ContactReport());
                Ray(z * .35f, .84f, false, deferred: true);
                contacts.Bind(island, frame);
                Ray(z * .35f, .84f, false, deferred: true);
                Cargo(center + z, y + island.Sample(center + z).Y - well.Base);
                contacts.Solve(frame, new ContactReport());
                Ray(z, .68f, false);
                Ray(x, 1.79f, false);
            }
            Cargo(center + new Point(0, .944f + Harbor.CargoRadius), well.Base);
            contacts.Bind(island, frame);
            Ray(z, .68f, false);
            Cargo(center + new Point(0, .66f), well.Base + .942f);
            contacts.Bind(island, frame);
            Ray(z, .68f, false);
            Cargo(center + new Point(1.16f, 0), well.Base + 1.6f);
            Require(frame.Occupied(well), "A carried load already through the axle");
            Cargo(center + new Point(1.36f, .35f), well.Base + 1.6f);
            Require(!frame.Occupied(well) && frame.Occupied(well, squarePad: true),
                    "The two providers lost their respective corner clearances");
            // Unity rounds the load edges by 55 mm. At a 45 degree
            // contact the core corner sits one bevel radius from the edge.
            // These positions cross the flat-ended portable cylinder.
            void Tangent(string part, Point offset, float bottom)
            {
                Cargo(center + offset, well.Base + bottom);
                Require(!frame.Occupied(well) && frame.Occupied(well, squarePad: true),
                        $"Touching the {part} disabled the well at bind");
                Cargo(center + offset, well.Base + bottom - .04f);
                Require(frame.Occupied(well), $"A load inside the {part} failed to delay the well");
            }
            float inset = .055f * (1 - 1 / MathF.Sqrt(2));
            Tangent("curb", new Point(0, .944f + .30f - inset), .942f - inset);
            Tangent("axle", new Point(0, .109f + .30f - inset), 1.898f - inset);
            float slope = .632f / 1.079f;
            Tangent("ridge", default, 2.71f + .316f + .0595f / (1 + slope * slope));
            Tangent("panel", new Point(.708f, 0), 2.71f + .0595f + (.533f - .708f + .245f) * slope +
                    .055f * (MathF.Sqrt(1 + slope * slope) - 1));
            Cargo(center + new Point(0, .72f), well.Base + 2.65f);
            Require(frame.Occupied(well), "Ignored a load through the roof");
            frame.Bodies[(int)BodyId.Tideglass] = default;
            frame.Bodies[0] = new BodyDrive(new Body(center + new Point(0, .944f + Mechanics.SailorRadius), well.Base),
                                            Mechanics.SailorKg, Mechanics.SailorRadius, Mechanics.SailorHeight, default, 0);
            contacts.Bind(island, frame);
            Ray(z, .68f, false);
            frame.Bodies[0] = new BodyDrive(new Body(center + new Point(0, .924f + Mechanics.SailorRadius),
                                                     well.Base + .93f), Mechanics.SailorKg, Mechanics.SailorRadius,
                                            Mechanics.SailorHeight, default, 0);
            Require(frame.Occupied(well, squarePad: true) && !frame.Occupied(well),
                    "A flat portable sole and the rounded capsule should differ at the lip");
            frame.Bodies[0] = default;

            // One fixed solve from just outside contact, first a sailor
            // then a low free load. A clear ray is insufficient evidence.
            foreach (var id in new[] { BodyId.Seat0, BodyId.Tideglass })
            {
                float pad = id == BodyId.Seat0 ? Mechanics.SailorRadius : Harbor.CargoRadius;
                Point p = center + well.Outward * (.944f + pad + .03f);
                var drive = new BodyDrive(new Body(p, well.Base + .7f), 65, pad,
                                         id == BodyId.Seat0 ? Mechanics.SailorHeight : .4f, -well.Outward * 3, 0);
                frame.Bodies[(int)id] = drive;
                var report = new ContactReport();
                contacts.Solve(frame, report);
                Require(report.Read(id, drive).Position.Equals(p), $"Free {id} through well on {island.Seed}");
                frame.Bodies[(int)id] = default;
            }
            void Drop(Point offset, float top)
            {
                // Fast enough to cross the full thickness of either panel
                // in one tick. Use the actual load and rebind at rest.
                Point p = center + offset;
                float y = well.Base + top;
                for (int step = 0; step < 2; ++step)
                {
                    var fall = new BodyDrive(new Body(p, y + (step == 0 ? .04f : 0)), Harbor.CargoKg,
                                             Harbor.CargoRadius, 2 * Harbor.CargoHalfHeight,
                                             default, step == 0 ? -7 : 0);
                    frame.Bodies[(int)BodyId.Tideglass] = fall;
                    Require(!frame.Occupied(well, true), "A supported load deferred the well");
                    contacts.Bind(island, frame);
                    Ray(z, .68f, false);
                    var landed = new ContactReport();
                    contacts.Solve(frame, landed);
                    var load = landed.Read(BodyId.Tideglass, fall);
                    Require(load.On(Support.Other) && MathF.Abs(load.Y - y) < .0002f,
                            $"Loose load lost support at well {island.Seed} height {top}");
                    y = load.Y;
                }
            }
            Drop(new Point(0, .66f), .942f);
            Drop(default, 1.789f + .109f);
            Drop(default, 2.71f + (.632f + .119f) / 2);
            Drop(new Point(.76f, .4f), 2.71f + .119f / 2 + (.533f - .76f + Harbor.CargoRadius) * .632f / 1.079f);
            var bounds = new Point(7, 7);
            var district = new Passages(island, center - bounds, center + bounds, .25f, .315f, true);
            Reject(() => district.Route(well.Stance, center), "journey end inside a shaft");
            Point prior = well.Stance;
            var detour = district.Route(prior, center - well.Outward * 1.5f);
            Require(detour.Count > 1, "Journey cut across the well");
            foreach (var stop in detour)
            {
                Require(!well.Crosses(prior, stop, .315f), "Journey bypass grazed stone");
                prior = stop;
            }
        }
    }
}

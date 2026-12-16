using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using Labyrinth.Contracts;
using Labyrinth.Migration.Checkpoints;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        private static Body Motion(CheckpointTransfer s, string role) =>
            s.Mechanisms.Bodies.Single(b => b.Role == role);
        private static Constraint Guide(CheckpointTransfer s, string role) =>
            s.Mechanisms.Constraints.Single(g => g.Role == role);
        private static Placement Site(CheckpointTransfer s, string role) =>
            s.Reconstruction.Placements.Single(p => p.Role == role);

        private static void CompareArchivedPayload(byte[] checkpoint)
        {
            // Compare the actual sanitized inner bytes. Leave the generation,
            // reservations and their interpretation entirely with delivery.
            using var file = File.OpenRead("tools/fixtures/authority-v7.gz");
            using var source = new GZipStream(file, CompressionMode.Decompress);
            const int header = 8 + 4 * (16 + 8) + 8;
            var envelope = new byte[header + checkpoint.Length];
            source.ReadExactly(envelope);
            Require(source.ReadByte() < 0 && envelope.AsSpan(header).SequenceEqual(checkpoint),
                "archived four-seat payload");
        }

        private static void CompareVoyage(Dictionary<string, CheckpointTransfer> restored, JsonElement history)
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes("migration/reference/voyage-v1.json"));
            var voyage = doc.RootElement;
            Require(voyage.GetProperty("base").GetString() == Base, "wrong voyage revision");
            foreach (string moment in new[] { "stowing", "banked" })
            {
                CheckpointTransfer s = restored[moment];
                var expected = voyage.GetProperty("moments").GetProperty("0-" + moment);
                var item = expected.GetProperty("cargo").GetProperty("item");
                var grip = expected.GetProperty("cargo").GetProperty("grip");
                var mechanism = expected.GetProperty("lock");
                var crossing = expected.GetProperty("crossing");
                Seat lead = s.Crew[0];
                var cargo = Motion(s, "tideglass");
                float F(JsonElement obj, string property) => obj.GetProperty(property).GetSingle();
                bool At(Body body, JsonElement actor, float half, float threshold)
                {
                    Xyz p = body.Pose.Position;
                    Xyz v = body.Velocity.Linear;
                    bool moving = v.X * v.X + v.Y * v.Y + v.Z * v.Z > threshold * threshold;
                    var pos = actor.GetProperty("pos");
                    return p.X == F(pos, "x") && p.Z == F(pos, "z") && p.Y - half == F(actor, "y") &&
                           F(actor, "yaw") == 0 && moving == actor.GetProperty("moving").GetBoolean() &&
                           body.Enabled == actor.GetProperty("alive").GetBoolean();
                }
                float Lift(string role) => Guide(s, role).Travel;
                // Independent observation of the same legal input sequence.
                // Only the two baseline observer hashes should match each
                // other. The logical transfer doesn't contain solver caches.
                Require(expected.GetProperty("blake3").GetString() ==
                        history.GetProperty(moment).GetProperty("restored_blake3").GetString() &&
                    expected.GetProperty("tick").GetUInt64() == s.Tick &&
                    expected.GetProperty("clock").GetUInt32() == s.Clock &&
                    expected.GetProperty("run").GetUInt32() == s.Run &&
                    Rules.ParseSeed(expected.GetProperty("seed").GetString()) == s.Seed &&
                    expected.GetProperty("hold").GetUInt32() == s.Hold.Count &&
                    lead.Ack == expected.GetProperty("ack").GetUInt64() &&
                    lead.Selected == expected.GetProperty("slot").GetByte() &&
                    lead.Voice == expected.GetProperty("voice").GetByte() &&
                    lead.Trophy == expected.GetProperty("trophy").GetBoolean() &&
                    lead.Actor.Position == new Xz(F(expected, "x"), F(expected, "z")) &&
                    lead.Actor.Y == F(expected, "y") && lead.Actor.Yaw == F(expected, "yaw") &&
                    lead.Pitch == F(expected, "pitch") &&
                    s.Cargo.Found == expected.GetProperty("found").GetBoolean() &&
                    s.Cargo.Won == expected.GetProperty("won").GetBoolean() &&
                    (s.Cargo.Owner is byte holder
                        ? grip.GetProperty(s.Cargo.Grip.ToString()).GetByte() == holder
                        : grip.GetString() == s.Cargo.Grip.ToString()) &&
                    At(cargo, item, Harbor.CargoHalfHeight, 0.12f) &&
                    At(Motion(s, "ballast"), mechanism.GetProperty("ballast"), 0.56f, 0.08f) &&
                    (Guide(s, "shutter").Stop.Minimum > 0) == mechanism.GetProperty("caught").GetBoolean() &&
                    Math.Clamp(Lift("shutter"), 0, 4) == F(mechanism, "lift") &&
                    Math.Clamp(Lift("shortcut"), 0, 4) == F(mechanism, "shortcut_lift") &&
                    s.Mechanisms.Pan.LoadKg == F(mechanism, "load") &&
                    s.Crossing.Phase == crossing.GetProperty("phase").GetUInt16() &&
                    s.Crossing.Lid == crossing.GetProperty("lid").GetByte() &&
                    s.Crossing.Stores == crossing.GetProperty("stores").GetByte() &&
                    s.Crew.All(p => p.Provisions == crossing.GetProperty("provisions")[p.Id].GetByte() &&
                                    p.Purse == crossing.GetProperty("purse")[p.Id].GetByte()) &&
                    s.Hold.Recent.SequenceEqual(expected.GetProperty("display").EnumerateArray()
                        .Select(x => Rules.ParseSeed(x.GetString()))), "voyage " + moment);
            }
        }

        private static void CheckDetails(Dictionary<string, CheckpointTransfer> saves)
        {
            var old = saves["historical"];
            var greeting = old.Village.Residents[0];
            Require(old.Crew.All(p => p.Participated && !p.Online && p.Ack == 18) &&
                    old.Crew.Select(p => p.Actor.Position).Distinct().Count() == 4 &&
                    old.Crew[3].Actor.Position == new Xz(-3.9998674f, -358.4f) &&
                    old.Mechanisms.Constraints.Count(c => c.Role.StartsWith("perimeter/", StringComparison.Ordinal)) == 6 &&
                    old.Mechanisms.Pan == null && greeting.Job == Work.Greet && greeting.WorkTicks == 198 &&
                    greeting.Glance == 23 && greeting.Cooldown == 181 && greeting.Rounds.PreviousSlot == 0 &&
                    greeting.Rounds.Due.SequenceEqual(new[] { 18, 18, 18 }) &&
                    old.Flock.Birds[0].Habit.Random == 15654598223908905599UL &&
                    old.Flock.Birds[0].Habit.Flight == 23, "four-seat v7 memories");

            Require(saves["synthetic-01"].Village == null && saves["early-04"].Flock == null &&
                saves["early-04"].Reconstruction.InitializeBirds && saves["synthetic-04"].Flock.Birds.Length == 7 &&
                saves["synthetic-07"].Reconstruction.FormerSeal == true && !saves["synthetic-07"].Cargo.Found &&
                !saves["synthetic-07"].Cargo.Won && saves["synthetic-07"].Crew[0].Trophy &&
                saves["paid-12"].Hold.Recent.SequenceEqual(new ulong[] { 7 }), "legacy defaults or duplicate award");
            var town = saves["synthetic-09"];
            var now = saves["synthetic-13"];
            Xz prior = town.Village.Residents[0].Body.Position, delta = town.Reconstruction.TownShift;
            Xz at = now.Village.Residents[0].Body.Position;
            Require(Math.Abs(prior.X + delta.X - at.X) < 0.0001f && Math.Abs(prior.Z + delta.Z - at.Z) < 0.0001f &&
                    town.Village.Stores.Quantities.SequenceEqual(now.Village.Stores.Quantities) &&
                    !town.Village.Stores.BasketAway && now.Village.Stores.BasketAway &&
                    now.Village.Stores.CheckAfter == 28800, "household survey and basket");
            var trip = saves["passenger"];
            Require(trip.Crew[1].Participated && !trip.Crew[1].Online && trip.Crew[1].Ack == 169 &&
                    trip.Crew[1].Actor.Position == new Xz(75.13362f, -460.00925f) &&
                    !Motion(trip, "seat/1").Enabled && Motion(trip, "launch").Velocity.Linear.Z == 3.9889524f &&
                    Site(trip, "seat/1").Origin == Origin.Launch &&
                    Site(trip, "seat/1").Offset.Z + Motion(trip, "launch").Pose.Position.Z == trip.Crew[1].Actor.Position.Z &&
                    trip.Village.Residents[0].Needs.Trip.Errand == Errand.Threshold,
                    "disconnected passenger and door route");
            var rock = saves["outcrop"].Mechanisms.Rocks.Single();
            Require(rock.Model == 3 && rock.Sixteenths == 50 && rock.TileX == -6 && rock.TileZ == -15,
                "outcrop identity");

            var moving = saves["stowing"];
            var paid = saves["banked"];
            Require(paid.Weather == new WeatherClock(8518098461434410184UL, 0.00129214f,
                        0.02623634f, -0.1970712f) && Site(now, "tideglass").Origin == Origin.Coffer &&
                    Site(moving, "tideglass").Origin == Origin.Carrier &&
                    Site(moving, "tideglass").Offset.X + moving.Crew[0].Actor.Position.X ==
                        Motion(moving, "tideglass").Pose.Position.X &&
                    Site(paid, "tideglass").Origin == Origin.Cradle, "weather phase or prize offset");
            Require(Motion(moving, "tideglass").Velocity.Linear == new Xyz(7.056482f, -3.3369997f, -2.822423f) &&
                    Motion(paid, "tideglass").Kind == MotionKind.Fixed && paid.Mechanisms.Pan.LoadKg == 42 &&
                    paid.Mechanisms.Pan.Supported.SequenceEqual(new[] { "ballast" }) &&
                    paid.Mechanisms.Plate.LoadKg == 58 && paid.Mechanisms.Plate.Supported.SequenceEqual(new[] { "barrel" }) &&
                    Guide(paid, "shortcut").Stop.Maximum == 4 &&
                    Guide(now, "shortcut").Stop.Maximum == 0 &&
                    Guide(paid, "sluice").Stop.Minimum == 3.5f &&
                    Guide(paid, "perimeter/0").Drive is { MaximumForce: 360, Speed: 0.72f } &&
                    Guide(paid, "ballast").Travel == Motion(paid, "ballast").Pose.Position.Z -
                        paid.Mechanisms.Pan.Pose.Position.Z &&
                    paid.Mechanisms.Constraints.Count(c => c.Kind == GuideKind.Hinge) == 6,
                    "moving cargo or guide memory");
            Require(paid.District.CropTicks == 7096 && paid.Village.Residents[0].LoadKg == 6 &&
                    paid.Village.Residents[0].Needs.Load == new Load(Goods.Meal, 6, 0) &&
                    paid.Village.Stores.Quantities[0] == new GoodsKg(0, 0, 23, 36) &&
                    paid.Village.Stores.GrainArrivals == 14 && paid.Village.Stores.EatenKg == 44 &&
                    paid.Flock.Birds[0].Habit.Random == 5872103004920747457UL &&
                    paid.Herd.Sheep.Length == 3 && paid.Herd.FodderGrams == 496 &&
                    paid.Herd.Eaten == 504 && paid.Herd.Watered == 6, "living economy");
        }
    }
}

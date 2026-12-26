using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Player;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckRooting()
        {
            CheckWaking();
            var bank = new TrailIsland(GuideForm(Creature.Boar), population: 1, topsoil: 64);
            var range = new WildlifeRoutes(bank).Ranges[0];
            var steps = new OutdoorSteps(bank, null);
            // Hold grade, plants and water constant under exposed rock.
            var rock = new OutdoorSteps(new TrailIsland(GuideForm(Creature.Boar), population: 1), null);
            int first = 0;
            while (first < Rules.Day && (!range.ObserveSlot(first, 0, out _, out var p) ||
                   p.Action != WildAction.Feed || p.Effort < 1)) first++;
            Require(first < Rules.Day, "no meal in the rooting check");
            var site = range.Food[range.Food.Count - 1];
            var ear = site.At - new Point(8, 0);

            List<SoundContact> Listen(float yaw, int rate, int metres, AnimalSpecies species)
            {
                var field = new TrailIsland(species, population: 1, topsoil: 64);
                var batch = new WildBatch(field.Frame, new WildlifeRoutes(field));
                var heard = new List<SoundContact>();
                void Scrape(Point at, float lip, ulong id)
                {
                    if (!steps.Root(at, lip, id, out var hit)) return;
                    Require(hit.Kind == Cue.Rooting && hit.At.Equals(at) && hit.Y == field.Sample(at).Y &&
                            !steps.Root(at, lip + .14f, id, out _) && !rock.Root(at, lip, id, out _),
                            "the soil scrape left the measured lip or sounded in the air");
                    heard.Add(hit);
                }
                Action<Point, float, ulong> contact = Scrape;
                for (int i = 0; i <= rate * 4; ++i)
                {
                    float seconds = first * Rules.Seconds + i / (float)rate;
                    batch.Show(ear - new Point(metres, 0), site.Y + 1.6f, yaw, 0, seconds * Rules.Hz, seconds,
                               .9f, rooting: contact);
                    if (yaw < 0) Require(batch.Bodies == 0, "the offscreen animal was drawn");
                }
                return heard;
            }
            var boar = range.Species;
            var near = Listen(PI / 2, 60, 0, boar);
            var behind = Listen(-PI / 2, 24, 0, boar);
            Require(near.Count > 0 && near.Count == behind.Count && Listen(PI / 2, 60, 8, boar).Count == 0 &&
                    Listen(PI / 2, 60, 0, GuideForm(Creature.Deer)).Count == 0, "lost or distant rooting");
            for (int i = 0; i < near.Count; ++i)
                Require(near[i].Equals(behind[i]) && (i == 0 || near[i].Id != near[i - 1].Id),
                        "turning or changing frame rate repeated or displaced a scrape");

            // Water and a lifted snout cannot make a dry scrape.
            var pool = new Point(0, 8);
            Require(!steps.Root(pool, bank.Sample(pool).Y, 1, out _), "a submerged meal made a dry scrape");
            var skin = new WildBody(boar, true);
            int count = 0;
            void Mark(Point p, float height, ulong id) => ++count;
            foreach (var action in new[] { WildAction.Rest, WildAction.Drink, WildAction.Search, WildAction.Feed })
            {
                var held = new WildPose(site.At, site.Y, new Point(1, 0), .08f, 0, 0, action, WildSupport.Ground,
                                        action == WildAction.Feed ? .2f : 1);
                for (int i = 1; i < 150; ++i)
                    skin.Scratch(held, 7, 0, (i - 1) * Rules.Seconds, i * Rules.Seconds, Mark);
            }
            var eating = new WildPose(site.At, site.Y, new Point(1, 0), .08f, 0, 0, WildAction.Feed,
                                      WildSupport.Ground, 1, crossSlope: -.11f);
            skin.Scratch(eating, 7, 0, float.NegativeInfinity, 1.2f, Mark);
            skin.Scratch(eating, 7, 0, 0, 1.2f, Mark);
            skin.Scratch(eating, 7, 0, 1.2f, 1.2f, Mark);
            skin.Scratch(eating, 7, 0, 1.2f, 0, Mark);
            Require(count == 0, "an idle jaw, pause or clock jump made a scrape");

            // Check the source against the skinned lower snout, on a
            // slope and with the phase of a second member of the herd.
            var vertices = new AnimalSkin.Frame[skin.Coat.Length];
            float time = 0;
            void Verify(Point lip, float height, ulong id)
            {
                skin.Pose(eating, time, 1, vertices);
                float closest = float.MaxValue;
                foreach (var v in vertices)
                {
                    var q = v.At;
                    closest = Min(closest, (lip - new Point(q.X, q.Z)).Squared + (q.Y - height) * (q.Y - height));
                }
                Require(closest < .0005f * .0005f && lip.X > site.At.X + .35f * boar.Length,
                        "soil sound missed the moving jaw");
                ++count;
            }
            Action<Point, float, ulong> verify = Verify;
            for (int i = 1; i <= 3000; ++i)
            {
                float before = time;
                time = i * .001f;
                skin.Scratch(eating, 7, 1, before, time, verify);
            }
            Require(count > 0, "the second feeding animal made no contact");
        }
    }
}

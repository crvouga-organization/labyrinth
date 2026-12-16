using System;
using Labyrinth.Contracts;
using Labyrinth.Simulation;
using Labyrinth.Checks.Voyage;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void Waterworks()
        {
            using var w = new Walk();
            w.Yard();
            w.TakeFruit();
            using var kept = w.Fork();
            w.Offer();
            kept.Press(Verb.None, look: kept.Site.Side(1));
            kept.Go(kept.At(0, 149));
            kept.Wait((int)(w.Game.Tick - kept.Game.Tick));
            Require(!kept.Game.Feeding && kept.Game.Fruit == null && kept.Game[0].Items == 1 &&
                kept.Game[DoorId.Sluice].Load == 0 && kept.Game[DoorId.Sluice].Lift == 0 &&
                kept.Game[BodyId.Barrel].Position.Equals(w.Game[BodyId.Barrel].Position), "withheld fruit");
            using var quiet = w.Fork();
            w.Press(Verb.Call);
            w.Until(() => w.Game[DoorId.Sluice].Lift < 3.2f, 2 * Rules.Hz, "call, retreat and descent");
            Require(w.Game.Scared && !w.Game.Feeding && w.Game[DoorId.Sluice].Speed < 0, "interrupted grazer");
            using var descending = w.Fork();
            w.Wait(2 * Rules.Hz); descending.Wait(2 * Rules.Hz);
            quiet.Wait((int)(w.Game.Tick - quiet.Game.Tick));
            Require(w.Game.Checkpoint().AsSpan().SequenceEqual(descending.Game.Checkpoint()), "fear and descent replay");
            Require(w.Game[DoorId.Sluice].Lift == 0 && quiet.Game[DoorId.Sluice].Lift == Mechanics.SluiceTravel &&
                quiet.Game.Feeding && w.Game.Scared && w.Game.Fruit.Equals(quiet.Game.Fruit), "one omitted call");

            w.Go(w.Site.Works.Plate - w.Site.Side(1.65f));
            w.Use(UseAction.TakeFruit);
            w.Go(w.At(0, 149));
            w.MoveBarrel();
            w.Go(w.Site.Works.Barrel - w.Site.Side(1.5f));
            Require(w.Game.CanResetWeight(0), "weight recovery unavailable at the original cradle");
            w.Press(Verb.ResetWeight);
            w.Wait(3 * Rules.Hz);
            Require(w.Game[BodyId.Barrel].Position.Distance(w.Site.Works.Barrel) < 0.01f &&
                w.Game[DoorId.Sluice].Lift == 0 && w.Game[DoorId.Sluice].Load == 0, "weight recovery");

            using var light = new Walk(tuning: new VoyageTuning(20, 24));
            light.Yard(); light.TakeFruit();
            light.Press(Verb.Drop, look: light.Site.Side(1)); light.Go(light.At(0, 149)); light.Wait(8 * Rules.Hz);
            Require(light.Game.Feeding && light.Game[DoorId.Sluice].Load == 20 &&
                light.Game[DoorId.Sluice].Lift == 0, "underweight grazer");
            // Bring a second independently insufficient body onto the same plate.
            Point side = light.Site.Side(1.55f);
            light.Go(light.Site.Works.Barrel - side);
            light.Use(UseAction.TakeBarrel, look: side);
            light.Go(light.Site.Works.Plate - side, look: side);
            light.Wait(8);
            light.Use(UseAction.ReleaseBarrel);
            light.Go(light.At(0, 149));
            light.Until(() => light.Game[DoorId.Sluice].Lift == Mechanics.SluiceTravel, 6 * Rules.Hz,
                        "two light bodies raise one gate");
            Require(light.Game[DoorId.Sluice].Load == 44, "combined pressure");
            light.Press(Verb.Call);
            light.Wait(3 * Rules.Hz);
            Require(light.Game[DoorId.Sluice].Load == 24 && light.Game[DoorId.Sluice].Lift == 0,
                    "underweight barrel without the grazer");

            using var empty = new Walk(tuning: new VoyageTuning(0, 58));
            empty.Yard(); empty.TakeFruit(); empty.Press(Verb.Drop, look: empty.Site.Side(1));
            empty.Go(empty.At(0, 149)); empty.Wait(8 * Rules.Hz); empty.Reload();
            Require(!empty.Game[BodyId.Grazer].Active && !empty.Game.Feeding &&
                empty.Game[DoorId.Sluice].Load == 0 && empty.Game[DoorId.Sluice].Lift == 0 &&
                empty.Game.Fruit.Value.Distance(empty.Site.Works.Plate) < 0.04f, "absent grazer");
            Console.WriteLine("Sluice held shut at 0, 20 and 24 kg. Combined 44 kg, feeding and barrel each reached 3.5 m.");
        }

        static void FarLever()
        {
            using var w = new Walk();
            w.Yard(true);
            w.Go(w.At(0, 149));
            w.Go(w.At(0, 149), 1);
            w.Go(w.Site.Works.Plate, 1);
            w.Until(() => w.Game[DoorId.Sluice].Lift == Mechanics.SluiceTravel, Rules.Hz * 4, "load from partner");
            Require(w.Game.Hint(0).Action != UseAction.Lever, "lever through the wrong side");
            w.Go(w.At(0, 157));
            w.Game.Leave(1);
            w.Wait(3 * Rules.Hz);
            Require(w.Game[DoorId.Sluice].Lift == 0 && !w.Game.Latched, "unlatched slab falls");
            using var untouched = w.Fork();
            w.Use(UseAction.Lever);
            float onset = w.Game[DoorId.Sluice].Lift;
            Require(w.Game.Latched && onset > 0 && onset < 0.14f, "lever skipped to open");
            w.Wait(2 * Rules.Hz); w.Reload();
            var one = w.Game[DoorId.Sluice];
            Require(one.Lift >= 0.14f && one.Lift < 1.12f && one.Lift == one.Stop &&
                one.Stop % Mechanics.Tooth == 0, "single stroke or pawl");
            int strokes = 1;
            for (; strokes < 15 && w.Game[DoorId.Sluice].Stop < Mechanics.SluiceTravel; strokes++)
            {
                float old = w.Game[DoorId.Sluice].Lift;
                w.Use(UseAction.Lever);
                w.Wait(Rules.Hz);
                Require(w.Game[DoorId.Sluice].Load == 0 && w.Game[DoorId.Sluice].Lift > old, "mechanical stroke");
            }
            untouched.Wait((int)(w.Game.Tick - untouched.Game.Tick));
            Require(w.Game[DoorId.Sluice].Stop == Mechanics.SluiceTravel &&
                untouched.Game[DoorId.Sluice].Lift == 0 && !untouched.Game.Latched, "lever control");
            Console.WriteLine($"Far lever first stroke {one.Lift:F3} m, {strokes} strokes to full clearance with 0 kg");
        }
    }
}

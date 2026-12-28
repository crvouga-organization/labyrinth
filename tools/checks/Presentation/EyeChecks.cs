using System;
using System.Numerics;
using System.Threading;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.World;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The eye opens in the shade of high walls and nowhere else, and never
        // so fast that anybody sees it happen.
        static void CheckEye()
        {
            var island = Surveyor.Create(7, null, CancellationToken.None).First;
            const float noon = Rules.Day * .32f, midnight = Rules.Day * .85f;
            FrameFacts Hour(float clock, float rain = 0)
            {
                var facts = new FrameFacts();
                var day = new Daylight(clock, island.Frame.North, island.Climate, rain);
                float cover = facts.Cover(island.Climate, rain, 0);
                facts.Weather(default, 0, rain, rain, default, cover);
                facts.Light(day, island.Climate.Humidity, cover);
                return facts;
            }
            static Block[] Court(float half, float top) => new[]
            {
                new Block(new Point(half, 0), new Point(.6f, half + .6f), top), new Block(new Point(-half, 0), new Point(.6f, half + .6f), top),
                new Block(new Point(0, half), new Point(half + .6f, .6f), top), new Block(new Point(0, -half), new Point(half + .6f, .6f), top)
            };
            var eye = new Vector3(0, 1.6f, 0);
            var light = Hour(noon);
            var dusk = Hour(midnight);
            Require(dusk.LampsContribute, "night lost its lanterns");
            var moonShade = dusk.Values[FrameFacts.Side];
            var sunShade = light.Values[FrameFacts.Side];
            Require(moonShade.X < moonShade.Y && moonShade.Y < moonShade.Z &&
                    moonShade.Y > .09f && moonShade.Y < .19f && moonShade.Y < sunShade.Y,
                    $"night wall in shade {moonShade}, midday {sunShade}");
            Require(dusk.Values[FrameFacts.Wet].Z == 6.2f && light.Values[FrameFacts.Wet].W == 0,
                    "night adaptation changed lantern exposure or continued into midday");
            var storm = Hour(midnight, 1);
            Require(storm.Values[FrameFacts.Side].Y < moonShade.Y &&
                    storm.Values[FrameFacts.Key].Y < dusk.Values[FrameFacts.Key].Y,
                    "rain no longer attenuates the moon and sky");
            var key = dusk.Values[FrameFacts.Key];
            dusk.Values[FrameFacts.Wet].Z = .30f;
            Require(!dusk.LampsContribute, "lamp loop at zero exposure weight");
            dusk.Values[FrameFacts.Wet].Z = .30001f;
            Require(dusk.LampsContribute && dusk.Values[FrameFacts.Key] == key,
                    "lamp exposure threshold changed the moon or missed the start of the fade");

            var surfaces = Hour(noon);
            var sun = surfaces.Values[FrameFacts.Key];
            Require(!surfaces.SnowOrAsh, "an unoccupied survey starts with deposits");
            foreach (var theme in new[] { Theme.Frozen, Theme.Ashen, Theme.Flooded, Theme.Frozen, Theme.Plague })
            {
                var card = Themes.Card(theme);
                surfaces.Settle(card);
                bool covered = theme == Theme.Frozen || theme == Theme.Ashen;
                foreach (float rain in new[] { 0f, 1f })
                {
                    surfaces.Pass(rain, -1);
                    var land = surfaces.Values[FrameFacts.Land];
                    Require(surfaces.SnowOrAsh == covered && covered == (land.X + land.Y > 0) &&
                            land.X == card.Snow && land.Y == card.Ash && land.Z == rain &&
                            surfaces.Values[FrameFacts.Key] == sun,
                            $"a front changed the surface program or the sun on {theme}");
                }
            }

            // Beside uses the second slot to bound the loop for a lone
            // traveller. Test stale slots after a crowd leaves as well.
            var contacts = new ContactShade();
            foreach (int people in new[] { 1, ContactShade.Most, 2, 1, 0 })
            {
                contacts.Begin(eye);
                for (int i = 0; i < people; i++)
                    contacts.Foot(new Vector3(i - 3.5f, 0, 0), Vector3.UnitZ, Vector3.UnitY, 1);
                surfaces.Standing(contacts);
                Require((surfaces.Values[FrameFacts.Gather].W > 0) == (people > 0), "empty contact circle");
                for (int i = 0; i < ContactShade.Most; i++)
                {
                    var load = surfaces.Values[FrameFacts.Stand + i];
                    Require(i < people ? load == contacts.Loads[i] && load.Y != -999 : load.Y == -999,
                            $"contact {i} lost or left behind with {people} people");
                }
            }
            Require(light.Values[FrameFacts.Deck].W == 1, "an eye nobody has asked about is not the plain one");
            float Gain(Block[] walls, FrameFacts facts) => new EyeLight(walls).Adapt(eye, facts, 0);
            Require(Gain(Array.Empty<Block>(), light) == 1 && Gain(Court(5, 1.2f), light) == 1, "open ground opened the eye");
            float narrow = Gain(Court(2.5f, 9), light), wide = Gain(Court(12, 9), light), low = Gain(Court(2.5f, 4), light);
            Require(narrow > 1.3f && narrow <= EyeLight.Most && wide >= 1 && wide < narrow && low < narrow,
                $"a deep court opened the eye {narrow:F2}, a wide one {wide:F2}, a low one {low:F2}");
            Require(light.Values[FrameFacts.Deck].W == low, "the picture never heard how far the eye had opened");
            Require(MathF.Abs(Gain(Court(2.5f, 9), Hour(midnight)) - 1) < .02f, "an eye that night had opened opened again");

            // From the open ground before the gate to the inner court, at a run.
            var gate = island.Works.Entrance;
            var walk = new EyeLight(island);
            float stands = Harbor.Deck + 1.7f, most = 1, step = 0, before = 0;
            Point sea = island.Port.Harbor.Ship;
            Require(new EyeLight(island).Adapt(new Vector3(sea.X, stands, sea.Z), light, 0) == 1, "the deck of the ship lies in the shade of a wall");
            const float frame = 1 / 60f, pace = 5;
            for (int i = 0; i < 900; i++)
            {
                Point at = gate.Along(16 - MathF.Min(24, i * frame * pace));
                float gain = walk.Adapt(new Vector3(at.X, gate.Base + 1.6f, at.Z), light, i * frame);
                if (i > 0) step = MathF.Max(step, MathF.Abs(gain - before) / before);
                before = gain;
                most = MathF.Max(most, gain);
            }
            Require(step < .03f && most > 1.05f && most <= EyeLight.Most, $"walking in, the eye opened to {most:F2} and jumped {step:P1} in a frame");
            var chest = island.Works.Chest;
            float heart = new EyeLight(island).Adapt(new Vector3(chest.X, gate.Base + 1.6f, chest.Z), light, 0);
            Console.WriteLine($"The eye opens {narrow:F2} in a deep court, {wide:F2} in a wide one, {most:F2} inside the gate and {heart:F2} by the chest. At most {step:P2} a frame.");
        }
    }
}

using System;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Rendering
{
    // Clear air over the sea, in kilometres. LabyrinthDome.shader draws the
    // same integral, so the light on the ground matches the sky above it.
    // Coefficients: Hillaire 2020, "A Scalable and Production Ready Sky".
    internal static class Atmosphere
    {
        const float Ground = 6360, Top = 6440;
        static readonly Vector3 Rayleigh = new Vector3(5.802e-3f, 13.558e-3f, 33.1e-3f);
        static readonly Vector3 Ozone = new Vector3(.650e-3f, 1.881e-3f, .085e-3f);
        const float Mie = 3.996e-3f, MieLoss = 8.4e-3f;

        static float Reach(float height, float rise)
        {
            float b = height * rise, c = height * height - Top * Top;
            return -b + MathF.Sqrt(MathF.Max(0, b * b - c));
        }

        static Vector3 Loss(float altitude, float mist, out float air, out float dust)
        {
            air = MathF.Exp(-altitude / 8);
            dust = MathF.Exp(-altitude / 1.2f) * mist;
            return Rayleigh * air + new Vector3(MieLoss * dust) + Ozone * MathF.Max(0, 1 - MathF.Abs(altitude - 25) / 15);
        }

        static Vector3 Exp(Vector3 v) => new Vector3(MathF.Exp(-v.X), MathF.Exp(-v.Y), MathF.Exp(-v.Z));

        // The share of sunlight that survives the way down to a height.
        public static Vector3 Sunlight(float altitude, float rise, float mist)
        {
            float height = Ground + altitude;
            // A low sun is cut by the horizon, softly.
            float dip = Rules.Clamp((rise + .02f) / .045f, 0, 1);
            if (dip <= 0) return default;
            const int steps = 12;
            float reach = Reach(height, rise), step = reach / steps;
            Vector3 thick = default;
            for (int i = 0; i < steps; i++)
            {
                float t = (i + .5f) * step;
                float h = MathF.Sqrt(height * height + t * t + 2 * height * t * rise) - Ground;
                thick += Loss(MathF.Max(0, h), mist, out _, out _) * step;
            }
            return Exp(thick) * (dip * dip * (3 - 2 * dip));
        }

        // Radiance of clear sky for a sun of unit irradiance.
        public static Vector3 Sky(Vector3 ray, Vector3 sun, float mist)
        {
            const int steps = 10;
            float rise = MathF.Max(.004f, ray.Y), height = Ground + .02f;
            float reach = MathF.Min(Reach(height, rise), 260), facing = Vector3.Dot(ray, sun);
            float round = .0596831f * (1 + facing * facing);
            const float g = .78f;
            float beam = .0795775f * (1 - g * g) / MathF.Pow(1 + g * g - 2 * g * facing, 1.5f);
            Vector3 light = default, thick = default;
            float last = 0;
            for (int i = 1; i <= steps; i++)
            {
                float t = reach * (i / (float)steps) * (i / (float)steps), span = t - last, mid = (t + last) * .5f;
                last = t;
                float h = MathF.Sqrt(height * height + mid * mid + 2 * height * mid * rise) - Ground;
                Vector3 loss = Loss(h, mist, out float air, out float dust);
                Vector3 through = Exp(thick + loss * (span * .5f));
                thick += loss * span;
                Vector3 down = Sunlight(h, (sun.Y * (Ground + h) + mid * facing) / (Ground + h), mist);
                float again = .075f * Rules.Ease((sun.Y + .12f) / .4f);
                Vector3 source = Rayleigh * air * round + new Vector3(Mie * dust * beam);
                Vector3 spread = (Rayleigh * air + new Vector3(Mie * dust)) * again;
                light += through * (source * down + spread) * span;
            }
            return light;
        }
    }

    // Everything a surface needs to know about the light, the air, the
    // weather and the sea this frame. One owner, one order, for the game and
    // for offline pictures. LabyrinthFrame.hlsl declares the same names.
    internal sealed class FrameFacts
    {
        // The extents of the walking camera. Radians, then metres.
        // Frustum, projected coverage and distance cuts share this lens.
        public const float VerticalFov = 1.17f, NearClip = .052f, FarClip = 6000;

        // Keep the sea outside the hull in both the drawn sheet and
        // the air seen from below. A wave remains a wave beside the ship.
        Point ship;
        public void Moor(Harbor harbor)
        {
            ship = harbor.Ship;
            Vector4 Bounds(float x1, float x2, float z1, float z2) =>
                new Vector4(ship.X + (x1+x2)*.5f, ship.Z + (z1+z2)*.5f, (x2-x1)*.5f, (z2-z1)*.5f);
            Values[Hold] = Bounds(-ShipLayout.HalfHold, ShipLayout.HalfHold, ShipLayout.Aft, ShipLayout.Fore);
            Values[Wing] = Bounds(ShipLayout.HalfHold, ShipLayout.Wing, ShipLayout.WingAft, ShipLayout.WingFore);
            Values[Cabin] = Bounds(-ShipLayout.CabinSide, ShipLayout.CabinSide, ShipLayout.CabinAft, ShipLayout.CabinFore);
            Values[Hatch] = Bounds(ShipLayout.Inner, ShipLayout.Outer, ShipLayout.End, ShipLayout.Head);
            Values[Levels] = new Vector4(Harbor.Deck, ShipLayout.Floor, Harbor.Deck + ShipLayout.Ceiling,
                                          Harbor.Deck - ShipLayout.DeckThickness);
        }

        BoatPose cutter;
        public void ShelterLaunch(in BoatPose boat, in TenderRig hull)
        {
            cutter = boat;
            if (!boat.Davits)
            {
                Values[Awning] = new Vector4(boat.Center.X, boat.Center.Z + (LaunchLayout.Aft + LaunchLayout.Fore) * .5f,
                    LaunchLayout.Eaves, (LaunchLayout.Fore - LaunchLayout.Aft) * .5f);
                Values[Keel] = default;
                return;
            }
            // Negative width marks an open cutter. Store its origin and
            // the inverse of the very rotation that places the planks.
            Values[Awning] = new Vector4(hull.At.X, hull.At.Z, -1, hull.At.Y);
            var q = Quaternion.Conjugate(hull.Turn);
            Values[Keel] = new Vector4(q.X, q.Y, q.Z, q.W);
        }

        public float Under(Waters waters, Vector3 eye, float seconds, float rain)
        {
            if (eye.Y > Harbor.Sea + 3) return 0;
            Point at = new Point(eye.X, eye.Z);
            if (Values[Hold].Z > 0 && ShipLayout.Inside(at - ship, eye.Y) || cutter.Dry(at,eye.Y)) return 0;
            return MathF.Max(0, waters.Sea(at, seconds, rain) - eye.Y);
        }

        public static readonly string[] Names =
        {
            "_LabSun", "_LabKey", "_LabUp", "_LabSide", "_LabDown", "_LabHaze", "_LabWind", "_LabWet",
            "_LabSwell", "_LabField", "_LabFieldTo", "_LabBed", "_LabDeck", "_LabSlide", "_LabShelterMap", "_LabLand", "_LabSkinRate",
            "_LabGlow", "_LabGather", "_LabStand", "_LabHold", "_LabWing", "_LabCabin", "_LabHatch", "_LabShipLevels", "_LabAwning", "_LabKeel"
        };
        public const int Sun = 0, Key = 1, Up = 2, Side = 3, Down = 4, Haze = 5, Wind = 6, Wet = 7,
            Swell = 8, Field = 9, FieldTo = 10, Bed = 11, Deck = 12, Slide = 13, Shelter = 14, Land = 15, Rates = 16, Scans = 32,
            Glow = 48, Gather = 49, Stand = 50, Hold = Stand + ContactShade.Most, Wing = Hold + 1,
            Cabin = Wing + 1, Hatch = Cabin + 1, Levels = Hatch + 1, Awning = Levels + 1, Keel = Awning + 1;
        public readonly Vector4[] Values = new Vector4[Keel + 1];

        // LampLight and LampGlint ramp from zero between .30 and .42 of
        // the exposure. Fire and the luminous parts of a lamp stay visible.
        public bool LampsContribute => Values[Wet].Z > .30f;

        // What lies on surfaces stays with the island. A passing front
        // changes how much falls, even when the snow underfoot remains.
        public bool SnowOrAsh { get; private set; }
        internal static bool Deposits(in ThemeCard card) => card.Snow + card.Ash > 0;

        // The sun is drawn a little larger and dimmer than it is.
        const float SunPower = 20, MoonPower = .052f, Tipped = .38f;
        static readonly Vector3 Weigh = new Vector3(.2126f, .7152f, .0722f);
        Vector3 litFrom;
        float litMist = -1, litRain, blownAt = float.MinValue, murk, hangs = 1;
        Point blown;

        // What the island's fate lays on the land and hangs in the air.
        // The rules read the same card.
        public void Settle(in ThemeCard card)
        {
            SnowOrAsh = Deposits(card);
            Values[Land] = new Vector4(card.Snow, card.Ash, 1, card.Cold ? 1 : 0);
            murk = card.Mist;
            litMist = -1;
        }

        // Snow and ash come with the fronts, like the rain: a cold island
        // clears over the snow that lies, and for some hours the plume leans
        // the other way. Only what is seen. The rules read the same cold and
        // the same short sight all day. Set to false, they never let up.
        public bool Spells = true;

        // How much of it is falling now, from 0 to 1, low as Fronts has it.
        // Whoever draws a frame says so before asking for its cover or light.
        public void Pass(float rain, float low)
        {
            Values[Land].Z = Spells ? MathF.Max(Rules.Ease(.5f + 2.2f * low), Rules.Ease(4 * rain)) : 1;
            hangs = Fair ? .25f + .75f * MathF.Max(Rules.Ease(.55f + 1.1f * low), Rules.Ease(4 * rain)) : 1;
        }

        // Smoke in the air, and the mist that hangs with it. No ash may fall
        // for hours, but half the plume always stands over the island, and
        // its sky is never clean. Mist gathers before rain and thins after.
        const float Plume = .55f;
        float Smoke => Values[Land].Y * MathF.Max(Plume, Values[Land].Z);
        float Mist => Hung(0, false);
        float Hung(float low, bool rising) => (rising ? murk * hangs * (1 - low) : MathF.Max(murk * hangs, Dew * low)) *
            (1 - .75f * (Values[Land].Y - Smoke));

        // How far the sun has come down to the hour of long shadows: 0 all
        // through the day, 1 as it touches the sea, and gone again by night.
        // A little mist then gathers, on a clear day too. A morning is
        // fresh. The night has washed the air, and from the ship the island
        // can be read up to its hills. Little of the gold is in it.
        const float Dew = .10f, Fresh = .25f;
        static float Low(float rise) => (1 - Rules.Ease((rise - .12f) / .36f)) * Rules.Ease((rise + .16f) / .16f);

        // The front as it is seen. The first day of a voyage opens fair, and
        // until its evening no front closes the sky, unless it rains.
        public static float Front(ulong seed, double seconds, float rain)
        {
            float low = Fronts.Low(seed, (ulong)(seconds * Rules.Hz), out _, out _), t = (float)Math.Min(seconds, 9999);
            const float dusk = Rules.Dusk / Rules.Hz;
            float most = -.6f + .7f * Rules.Ease((t - 150) / 150) + .9f * Rules.Ease((t - dusk) / 120);
            return low <= most ? low : most + (low - most) * Rules.Ease(4 * rain);
        }

        // The sky goes with the fronts: cloud gathers before rain, parts after
        // it, and lies thicker over a damp island. Set to false, a dry sky
        // stands at one cover all voyage.
        public bool Fair = true;

        // Share of the sky under cloud. Snow and smoke come with a lid on, and
        // take it with them.
        public float Cover(Climate climate, float rain, float low)
        {
            bool open = Fair || Spells && Values[Land].X + Values[Land].Y > 0;
            float dry = open ? Fairest + Swing * Rules.Ease(.5f + .5f * low + .8f * (climate.Humidity - .65f)) : .27f + .12f * climate.Humidity;
            return MathF.Min(.80f, dry + .25f * rain + .10f * Values[Land].X * Values[Land].Z + .20f * Smoke + .06f * Mist);
        }
        const float Fairest = .10f, Swing = .36f;

        // Height of the open swell in metres.
        public static float Sea(float rain) => Waters.Size(rain);

        // Clouds wander over a pattern that repeats every ten kilometres.
        // The shorter way round from one place on it to another, in km.
        public static Point Travel(Point from, Point to)
        {
            Point d = to - from;
            return new Point(d.X - MathF.Round(d.X), d.Z - MathF.Round(d.Z)) * 10;
        }

        public void Light(in Daylight light, float humidity, float cover)
        {
            Vector3 sun = light.Sun;
            float rain = light.Rain, hung = Hung(Low(sun.Y), light.Rising), mist = 1 + 1.4f * humidity + 5 * rain + 3.5f * hung + 5 * Smoke;
            if (litMist < 0 || Vector3.DistanceSquared(sun, litFrom) > 4e-6f || MathF.Abs(rain - litRain) > .004f ||
                MathF.Abs(mist - litMist) > MathF.Max(.01f, .005f * mist)) Survey(sun, rain, mist, cover, light.Rising ? Fresh : 1);
            // Mist lies low and thick. Smoke and rain stand higher.
            Values[Haze] = new Vector4(.00016f + .00022f * humidity + .0021f * rain + .0052f * hung, .012f + .020f * hung * (1 - Smoke), .35f, Harbor.Sea);
        }

        void Survey(Vector3 sun, float rain, float mist, float cover, float golden)
        {
            litFrom = sun; litMist = mist; litRain = rain;
            Vector3 up = default, side = default, lean = default;
            float round = MathF.Max(1e-3f, MathF.Sqrt(sun.X * sun.X + sun.Z * sun.Z));
            // A few rays over the dome, weighted by solid angle.
            const int rings = 4, spokes = 7;
            for (int r = 0; r < rings; r++)
            {
                float rise = (r + .5f) / rings, flat = MathF.Sqrt(1 - rise * rise);
                for (int s = 0; s < spokes; s++)
                {
                    float turn = (s + .5f * (r & 1)) * 2 * MathF.PI / spokes;
                    Vector3 sky = Atmosphere.Sky(new Vector3(MathF.Cos(turn) * flat, rise, MathF.Sin(turn) * flat), sun, mist);
                    up += sky * rise;
                    side += sky * flat;
                    lean += sky * (flat * (MathF.Cos(turn) * sun.X + MathF.Sin(turn) * sun.Z) / round);
                }
            }
            up *= SunPower * 2 / (rings * spokes);
            side *= SunPower * 1.27f / (rings * spokes);
            lean *= SunPower * 1.27f * MathF.PI / 2 / (rings * spokes);
            Vector3 direct = Atmosphere.Sunlight(.02f, sun.Y, mist) * (SunPower / MathF.PI);
            float dark = 1 - Rules.Ease((sun.Y + .16f) / .16f);
            Vector3 moon = new Vector3(.55f, .74f, 1) * (MoonPower * Rules.Ease(-sun.Y / .2f));
            // Starlight, so that a clear night is dark but never empty.
            Vector3 stars = new Vector3(.0034f, .0052f, .0088f) * dark;
            up += stars + moon * .05f;
            side += stars * .8f + moon * .035f;

            // Cloud takes the key and gives some of it back as even white light.
            float grey = Vector3.Dot(direct, Weigh) * MathF.Max(0, sun.Y);
            // Broken cloud lights the shaded side of everything, and hides that
            // share of the blue. A low sun shines under it.
            float hidden = 1 - .6f * cover * Rules.Ease(sun.Y / .35f) * (1 - rain);
            Vector3 bright = direct * (.22f * cover * MathF.Max(0, sun.Y) * (1 - rain));
            up = up * hidden + bright;
            side = side * hidden + bright * .8f;
            float smoke = Smoke, snow = Values[Land].X;
            float veil = Rules.Clamp(.04f * cover + .97f * rain + .55f * smoke + .16f * Mist, 0, .985f);
            // Under a closed sky nothing lies in full sun.
            veil = MathF.Max(veil, .65f * Rules.Ease((cover - .36f) / .16f));
            Vector3 even = Vector3.Lerp(new Vector3(.94f, .98f, 1.04f), new Vector3(1.10f, .97f, .80f), smoke) * ((grey + Vector3.Dot(up, Weigh)) * .34f);
            up = Vector3.Lerp(up, even, veil);
            side = Vector3.Lerp(side, even * .62f, veil);
            bool day = sun.Y >= -.012f;
            Vector3 key = (day ? direct : moon) * (1 - veil);
            // The hour of the low sun is golden, and the eye opens for it.
            float gold = golden * Low(sun.Y) * (1 - veil);
            if (day) key *= Vector3.Lerp(Vector3.One, new Vector3(1.35f, .95f, .46f), gold);
            // One side of an evening sky is far brighter than the other. What
            // looks that way is lit by it, also where no sun comes any more.
            lean *= hidden * (1 - veil) * (1 - Rules.Ease(sun.Y / .5f)) * Rules.Ease((sun.Y + .16f) / .12f);
            Vector3 toward = day ? sun : -sun;
            if (day)
            {
                // The blue goes out of the shade. A low sun passes over the
                // ground and lands on trunks, walls and crowns, and they throw
                // some of it back.
                Vector3 calm = Vector3.Lerp(Vector3.One, new Vector3(1.15f, 1.05f, .90f), gold);
                Vector3 thrown = new Vector3(1.05f, .90f, .55f) * (Vector3.Dot(key, Weigh) * .045f * MathF.Sqrt(1 - sun.Y * sun.Y) * gold);
                up = up * calm + thrown;
                side = side * calm + thrown * 1.4f;
            }
            // Expose for a grey card lying on the ground. The eye follows
            // the light most of the way down, so dusk is dim and night is dark.
            // Under a low sun the card is tipped towards it. Lying flat it saw
            // only shade, and the shade of evening came out as bright as noon.
            float card = Vector3.Dot(up + key * MathF.Max(day ? Tipped : 0, toward.Y), Weigh);
            const float noon = 6.2f;
            float expose = MathF.Min(6.2f, 1.5f / MathF.Pow(MathF.Max(1e-4f, card), .72f) / MathF.Pow(noon, .28f));
            // A storm should feel dark, not like a grey noon.
            expose *= 1 + .42f * gold;
            expose *= (1 - .30f * rain) * (1 - .22f * smoke) * (1 - .14f * snow);

            // At night the eye has run out of exposure. Preserve the cool
            // skylight on stone in shadow without flaring every lantern.
            // Limit the extra diffuse light to .026 in sky radiance units.
            if (dark > 0)
            {
                float lift = dark * MathF.Min(3.5f, .026f / MathF.Max(.001f, Vector3.Dot(up, Weigh)));
                up *= 1 + lift;
                side *= 1 + lift;
                if (!day) key *= 1 + .35f * dark;
            }
            Vector3 fall = up + key * MathF.Max(0, toward.Y);
            // The colour of the ground comes back up. Snow lights a face from below.
            Vector3 down = fall * Vector3.Lerp(Vector3.Lerp(new Vector3(.19f, .165f, .125f), new Vector3(.15f, .145f, .14f), Values[Land].Y), new Vector3(.58f, .61f, .66f), snow);
            Values[Sun] = new Vector4(toward, day ? 1 : 0);
            Values[Key] = new Vector4(key * expose, Rules.Clamp(.35f * cover + .2f, 0, 1) * (1 - rain));
            Values[Up] = new Vector4(up * expose, SunPower * expose);
            Values[Side] = new Vector4(side * expose, mist);
            Values[Glow] = new Vector4(lean * expose, gold);
            Values[Down] = new Vector4(down * expose, MathF.Asin(Rules.Clamp(sun.Y, -1, 1)));
            Values[Wet].Z = expose;
            Values[Wet].W = dark;
        }

        // Who stands or crouches near the eye, so that the ground beside them
        // sees less of the sky. The first of them is the circle they all fit in.
        public void Standing(ContactShade contacts)
        {
            Vector3 low = new Vector3(float.MaxValue), high = new Vector3(float.MinValue);
            for (int i = 0; i < ContactShade.Most; i++)
            {
                bool here = i < contacts.Weights;
                Vector4 load = here ? contacts.Loads[i] : new Vector4(0, -999, 0, .5f);
                Values[Stand + i] = load;
                if (!here) continue;
                low = Vector3.Min(low, new Vector3(load.X, load.Y, load.Z) - new Vector3(4 * load.W));
                high = Vector3.Max(high, new Vector3(load.X, load.Y, load.Z) + new Vector3(4 * load.W));
            }
            Values[Gather] = contacts.Weights == 0 ? new Vector4(0, -999, 0, 0) : new Vector4((low + high) / 2, (high - low).Length() / 2);
        }

        // How far the eye has opened in the shade. 1 on open ground.
        public void Open(float gain) => Values[Deck].W = gain;

        public void Weather(Point wind, float seconds, float rain, float soaked, Point drift, float cover)
        {
            Values[Wind] = new Vector4(wind.X, wind.Z, wind.Length, seconds);
            Values[Wet].X = rain;
            Values[Wet].Y = soaked;
            Values[Deck] = new Vector4(drift.X, drift.Z, cover, Values[Deck].W > 0 ? Values[Deck].W : 1);
            // Gusts ride on the air, so add up how far it has blown.
            float passed = seconds - blownAt;
            blown = passed >= 0 && passed < 1 ? blown + wind * passed : wind * seconds;
            blownAt = seconds;
            blown = new Point(blown.X % 65536, blown.Z % 65536);
            Values[FieldTo].Z = blown.X;
            Values[FieldTo].W = blown.Z;
        }
    }
}

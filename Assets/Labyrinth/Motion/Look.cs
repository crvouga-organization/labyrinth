using System;
using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // Who somebody is to look at: their build and face, what they wear and
    // the dyes. Follows from an identity, an age, a trade and a people. The
    // same facts always give the same person, on every machine.
    public sealed class Look
    {
        public readonly float[] Build;
        public readonly List<string> Wears = new List<string>();
        readonly uint[] dye = new uint[(int)Dye.Count];
        readonly Figure figure;
        readonly ulong identity;
        float grime, stubble, fast = 1;
        bool forBed;
        Vector3[] cuffs;

        static readonly string[] Axes =
        {
            "head-oval", "head-round", "head-rectangular", "head-square", "head-triangular", "head-invertedtriangular", "head-diamond",
            "head-scale-vert", "head-scale-horiz", "head-scale-depth", "forehead-trans-forward", "forehead-temple", "forehead-nubian",
            "eyebrows-angle-up", "eyebrows-trans-down", "eyebrows-trans-forward",
            "eye-scale", "eye-trans-out", "eye-height2", "eye-corner2-up", "eye-bag", "eye-eyefold-down",
            "nose-scale-vert", "nose-scale-horiz", "nose-scale-depth", "nose-hump", "nose-curve-concave", "nose-point-up", "nose-point-width",
            "nose-volume", "nose-width1", "nose-nostrils-width",
            "mouth-scale-horiz", "mouth-upperlip-volume", "mouth-lowerlip-volume", "mouth-angles-up",
            "chin-prominent", "chin-width", "chin-height", "chin-jaw-drop",
            "cheek-bones", "cheek-volume", "cheek-inner", "ear-scale", "ear-wing", "ear-lobe"
        };
        // Shapes of a skull exclude each other. The rest add up.
        const int Skulls = 7;

        Look(Figure figure, ulong identity)
        {
            this.figure = figure;
            this.identity = identity;
            Build = new float[figure.Morphs];
        }

        float Unit(ulong use) => Rules.Unit(identity, 0x5000 + use);
        float Signed(ulong use) => 2 * Unit(use) - 1;
        // Near the middle more often than at either end.
        float Drawn(ulong use) => Unit(use) + Unit(use + 0x800) + Unit(use + 0x1000) - 1.5f;
        T Pick<T>(ulong use, params T[] from) => from[Math.Min(from.Length - 1, (int)(Unit(use) * from.Length))];
        void Shape(string axis, float amount) => Build[figure.Morph(axis)] = amount;
        void Wear(params string[] pieces) { foreach (var p in pieces) if (p != null) Wears.Add(p); }

        // A resident, a guest of the run, or anybody else with a wardrobe.
        // For bed they hang up the hat and unshoulder their bag. A coif stays on.
        public static Look Of(Figure figure, BodyShape shape, in Wardrobe worn, bool forBed = false)
        {
            var look = new Look(figure, shape.Identity) { forBed = forBed };
            bool beard = look.Body(shape, worn);
            look.Dyes(worn);
            look.Dress(worn, beard);
            return look;
        }

        bool Man => Build[figure.Morph("male")] > 0;

        bool Body(BodyShape shape, in Wardrobe worn)
        {
            bool man = Unit(1) < .5f;
            Shape("male", (man ? 1 : -1) * (.72f + .33f * Unit(2)));
            float old = Rules.Clamp((worn.Age - 34) / 44f, 0, 1.15f);
            Shape("old", old * old * (3 - 2 * Math.Min(1, old)));
            if (worn.Age < 17) Shape("child", Rules.Clamp((17 - worn.Age) / 8f, 0, 1));
            float labour = worn.Work switch { Trade.Mill => .35f, Trade.Fish => .28f, Trade.Garden => .18f, Trade.Grain => .3f, _ => 0 };
            if (worn.Cut == Garment.Apron && worn.Work == null) labour = .5f;
            float mass = Drawn(3) * .85f + .10f * old, muscle = labour + Drawn(4) * .5f;
            Shape(mass > 0 ? "heavy" : "thin", Math.Min(.95f, Math.Abs(mass)));
            Shape(muscle > 0 ? "strong" : "slack", Math.Min(.85f, Math.Abs(muscle)));
            if (mass > .15f && old > .1f) Shape("belly", Math.Min(.55f, (mass - .1f) * (.5f + Unit(5))));
            // Shoulders as wide as the ones that do the reaching.
            Shape("shoulders", Rules.Clamp((shape.Shoulders / shape.Height - .222f) / .030f, -1, .8f));
            Shape("hips", Drawn(6) * .7f);
            Shape("chestdeep", Drawn(7) * .7f);
            Shape("neckthick", Drawn(8) * .5f + (man ? .12f : -.1f));
            // A village is one people. Each of them leans their own way from it.
            ulong people = worn.People == 0 ? identity : worn.People;
            float People(ulong use) => Rules.Unit(people, 0x5100 + use);
            Shape("african", Rules.Clamp(People(1) * .8f - .15f + .35f * Signed(9), -.1f, .9f));
            Shape("asian", Rules.Clamp(People(2) * .8f - .15f + .35f * Signed(10), -.1f, .9f));
            Face(old, .95f);
            return man && worn.Age > 19;
        }

        void Face(float old, float strength)
        {
            int skull = Math.Min(Skulls - 1, (int)(Unit(20) * Skulls));
            Build[figure.Morph(Axes[skull])] = strength * (.35f + .55f * Unit(21));
            for (int i = Skulls; i < Axes.Length; i++)
                Build[figure.Morph(Axes[i])] = strength * .62f * Drawn(32 + (ulong)i);
            // Nobody is born worried. These three read as a mood, so at rest they only go the other way.
            Shape("eyebrows-angle-up", -.5f * Math.Abs(Build[figure.Morph("eyebrows-angle-up")]));
            Shape("eyebrows-trans-down", .7f * Math.Abs(Build[figure.Morph("eyebrows-trans-down")]) - .1f);
            Shape("mouth-angles-up", .8f * Math.Abs(Build[figure.Morph("mouth-angles-up")]));
            // Something people remember them by.
            for (ulong k = 0; k < 3; k++)
                Build[figure.Morph(Pick(22 + k, "nose-scale-depth", "nose-scale-vert", "nose-hump", "nose-width1", "chin-prominent", "chin-width",
                    "cheek-bones", "ear-wing", "ear-scale", "eyebrows-trans-forward", "mouth-scale-horiz", "eye-height2"))] =
                    strength * (Unit(26 + k) < .32f ? -.75f : .85f);
            Shape("mouth-laugh-lines-in", .5f * old);
            Shape("head-fat", Math.Max(0, Build[figure.Morph("heavy")] * .55f));
            Shape("neck-double", Math.Max(0, Build[figure.Morph("heavy")] - .35f) * .8f);
            Shape("chin-cleft", Unit(30) < .2f ? .7f : 0);
            Shape("eye-epicanthus-in", Rules.Clamp(Build[figure.Morph("asian")], 0, 1) * .7f);
        }

        static readonly uint[] Hides = { 0x4b2f1f, 0x3a2519, 0x5e3f28, 0x2c211b, 0x6d4b30 };
        static readonly uint[] Homespun = { 0x4a4238, 0x5a4d3c, 0x38393b, 0x6a5a45, 0x3f4637, 0x54402f, 0x2f3640 };
        // What roots, leaves, bark and the sheep themselves give. Madder, woad,
        // weld, weld over woad, madder over woad, onion skins and walnut.
        static readonly uint[] Plants =
        {
            0x744e43, 0x846759, 0x4b5665, 0x6c767e, 0x877a5a, 0x5a5f4c, 0x6b6b59, 0x594a4d, 0x83684e, 0x514435
        };
        static readonly uint[] Fleeces = { 0xa59880, 0x8b8070, 0x6b6257, 0x4a4037, 0x36332f };
        static readonly uint[] Irises = { 0x4a2e1a, 0x3b2414, 0x5c3d1f, 0x6f6233, 0x4e6b52, 0x5a7d92, 0x3f5f7c };

        // The nearest thing to a colour that a village can boil up. Hue counts for more than depth.
        static uint Plant(uint wanted, float kept)
        {
            var w = Rgb(wanted);
            float light = (w.X + w.Y + w.Z) / 3, best = 9;
            uint found = 0;
            foreach (uint plant in Plants)
            {
                var c = Rgb(plant);
                float depth = (c.X + c.Y + c.Z) / 3;
                float off = Vector3.Distance((w - new Vector3(light)) * .45f, c - new Vector3(depth)) + .22f * MathF.Abs(light - depth);
                if (off < best) { best = off; found = plant; }
            }
            return Wardrobe.Mix(found, wanted, kept);
        }

        void Dyes(in Wardrobe worn)
        {
            // A third wear wool as it came off the sheep. One in ten has something new and strong.
            float means = Unit(66), strong = means > .9f ? .42f : .08f;
            this[Dye.Skin] = worn.Skin;
            this[Dye.Hair] = this[Dye.Lash] = worn.Hair;
            this[Dye.Coat] = means < .34f ? Fleeces[Rules.Stream(identity, 0x5067) % (ulong)Fleeces.Length] : Plant(worn.Coat, strong);
            this[Dye.Linen] = Wardrobe.Mix(worn.Linen, 0xb0a288, .45f + .35f * Unit(60));
            this[Dye.Trim] = Plant(worn.Sash, strong);
            this[Dye.Legs] = Homespun[Rules.Stream(identity, 0x5061) % (ulong)Homespun.Length];
            this[Dye.Leather] = Hides[Rules.Stream(identity, 0x5062) % (ulong)Hides.Length];
            this[Dye.Sole] = 0x1d1713;
            this[Dye.Wool] = Wardrobe.Mix(Plant(worn.Sash, 0), 0x6b6458, .2f + .5f * Unit(63));
            this[Dye.Metal] = 0x8d949a;
            fast = .78f + .22f * Unit(65);
            this[Dye.Mouth] = 0x4a1c1c; this[Dye.Tooth] = 0xb9ab90;
            // Pale eyes go with pale people more often than not.
            float light = ((worn.Skin >> 8) & 255) / 255f;
            this[Dye.Eye] = Irises[(int)Math.Min(Irises.Length - 1, Unit(64) * (light > .62f ? 7 : light > .5f ? 4.4f : 2.9f))];
            grime = worn.Work switch { Trade.Mill => .35f, Trade.Fish => .55f, Trade.Garden => .8f, Trade.Grain => .7f, _ => .3f };
        }

        uint this[Dye slot]
        {
            get => dye[(int)slot];
            set => dye[(int)slot] = value;
        }

        void Dress(in Wardrobe worn, bool beard)
        {
            var work = worn.Work;
            // What keeps the sun, the rain or the flour off.
            float hat = Unit(70);
            string cover = work switch
            {
                Trade.Fish => hat < .5f ? "hat.knit" : hat < .72f ? "hat.felt" : hat < .85f ? "hat.band" : null,
                Trade.Garden => hat < .55f ? "hat.straw" : hat < .75f ? "hat.coif" : hat < .85f ? "hat.felt" : null,
                Trade.Grain => hat < .4f ? "hat.straw" : hat < .65f ? "hat.felt" : hat < .75f ? "hat.coif" : null,
                Trade.Mill => hat < .5f ? "hat.coif" : hat < .7f ? "hat.knit" : null,
                Trade.Inn => hat < .35f ? "hat.coif" : hat < .5f ? "hat.band" : null,
                _ => hat < .3f ? "hat.felt" : hat < .45f ? "hat.knit" : hat < .55f ? "hat.band" : null
            };
            if (worn.Cut == Garment.Mantle && cover == "hat.straw" || forBed && cover != "hat.coif") cover = null;
            Head(cover, beard, worn.Age);
            bool gown = !Man && Unit(71) < .62f && worn.Cut != Garment.Jacket && worn.Cut != Garment.Smock;
            bool boots = work == Trade.Fish || work == Trade.Garden ? Unit(72) < .7f : Unit(72) < .35f;
            bool rolled = work == Trade.Inn || work == Trade.Mill || work == Trade.Garden ? Unit(73) < .8f : Unit(73) < .3f;
            switch (worn.Cut)
            {
                case Garment.Smock: Wear("smock", "smockskirt", Unit(74) < .5f ? "belt" : "sash"); rolled = false; break;
                case Garment.Jacket: Wear("coat", Unit(74) < .75f ? "coatskirt" : "smockskirt", Unit(75) < .6f ? "belt.wide" : "sash.wide"); rolled = false; break;
                case Garment.Mantle:
                    Wear(gown ? "bodice" : Unit(74) < .5f ? "vest" : "jumper", "mantle", Unit(75) < .7f ? "hooddown" : null, "belt");
                    if (Wears.Contains("jumper")) rolled = false; else Wear(rolled ? "underrolled" : "undershirt");
                    break;
                case Garment.Apron when !gown:
                    Wear(rolled ? "rolled" : "shirt", "apron", Unit(75) < .5f ? "belt" : "sash"); break;
                default:
                    Wear(rolled ? "underrolled" : "undershirt", gown ? "bodice" : "vest", gown ? null : Unit(75) < .5f ? "belt" : "sash");
                    if (worn.Cut == Garment.Apron) Wear("apron");
                    break;
            }
            Wear(rolled ? "skin.forearms" : "skin.hands");
            Lower(gown, boots, Unit(76) < .35f);
            if (worn.Cut != Garment.Mantle && Unit(77) < (work == Trade.Fish ? .4f : .16f)) Wear("scarf");
            if (Unit(78) < (work == Trade.Market ? .7f : .22f))
            {
                if (!forBed) Wear("strap", "satchel");
            }
            else if (worn.Cut != Garment.Jacket && Unit(79) < .45f) Wear("pouch");
        }

        void Lower(bool gown, bool boots, bool breeches)
        {
            if (gown) Wear("longskirt", "shoes", "stockings");
            else if (boots) Wear("tucked", "boots");
            else if (breeches) Wear("breeches", "stockings", "shoes");
            else Wear("trousers", "shoes");
        }

        void Head(string cover, bool beard, int age)
        {
            Wear("skin.head", "eye.L", "eye.R", "lash.L", "lash.R", "teeth", Man || age > 60 ? "brow.full" : "brow.fine");
            string style = Man
                ? age > 42 && Unit(80) < .35f ? "ring" : Pick(81, "crop", "crop", "swept", "parted", "curly", "round", "bob")
                : Pick(81, "bun", "bun", "braid", "braid", "tail", "long", "bob", "curly", "round", "parted");
            Hair(style, cover);
            Wear(cover);
            if (!beard) return;
            float grown = Unit(82) + (age > 45 ? .12f : 0);
            if (grown > .80f) Wear("beard.full", "beard.lip");
            else if (grown > .60f) Wear("beard.short", "beard.lip");
            else if (grown > .52f) Wear("beard.lip");
            else if (grown > .46f) Wear("beard.chops");
            stubble = grown > .42f ? .42f : .15f + .55f * Unit(83);
        }

        // Under a hat only the hair below it shows.
        void Hair(string style, string cover)
        {
            bool covered = cover != null && cover != "hat.band";
            string roots = style == "bun" || style == "braid" || style == "tail" ? "hair.pulled" :
                           style == "long" || style == "bob" ? "hair.parted" : "hair." + style;
            if (covered && style != "ring") roots = "hair.under";
            Wear(roots);
            if (style == "bun" && !covered || style == "braid" || style == "tail" || style == "long" || style == "bob") Wear("hair." + style);
        }

        internal static Look Watch(Figure figure, BodyShape shape)
        {
            var look = new Look(figure,shape.Identity);
            var worn = Wardrobe.For(shape.Identity,0x746172,39,.468f,Trade.Fish);
            bool beard = look.Body(shape,worn);
            look.Dyes(worn);
            look[Dye.Coat] = 0x275d58;
            look[Dye.Trim] = 0xbd6d35;
            look[Dye.Linen] = 0xd9ceb3;
            look[Dye.Legs] = 0x3d3b3b;
            look.Head("hat.band",beard,worn.Age);
            look.Wear("underrolled","vest","sash","skin.forearms","tucked","boots");
            return look;
        }

        // A short sea jacket clears the rowing thwart. Its waist is
        // tucked into the sash. The breeches keep their full seat.
        internal static Look BoatKeeper(Figure figure, BodyShape shape)
        {
            var look = new Look(figure,shape.Identity);
            var worn = Wardrobe.For(shape.Identity,0x746172,46,.681f,Trade.Fish);
            bool beard = look.Body(shape,worn);
            look.Dyes(worn);
            look[Dye.Coat] = 0x22425c;
            look[Dye.Linen] = 0xf3ead4;
            look[Dye.Trim] = 0xca8732;
            look[Dye.Wool] = 0x285353;
            look[Dye.Legs] = 0x4e4742;
            look.fast = .98f;
            look.Head("hat.knit",beard,worn.Age);
            look.Wear("coat","sash.wide","skin.hands","tucked","boots");
            var marks = figure.Marks(look.Build);
            look.cuffs = new[] {marks[(int)Joint.HandL],marks[(int)Joint.HandR]};
            return look;
        }

        // The four of the home ship. Nobody should have to look twice to know
        // which of them is on the far bank, so height, outline and the two
        // largest colours all differ.
        public static Look Crew(Figure figure, BodyShape shape, int seat, Ware armour = Ware.None, bool forBed = false)
        {
            var look = new Look(figure, (ulong)seat) { forBed = forBed };
            look.Sailor(shape, seat, armour);
            return look;
        }

        void Sailor(BodyShape shape, int seat, Ware armour)
        {
            Shape("shoulders", Rules.Clamp((shape.Shoulders / shape.Height - .222f) / .030f, -1, .8f));
            Face(0, .7f);
            bool plated = armour == Ware.Jerkin || armour == Ware.Mail;
            void Colours(uint skin, uint hair, uint coat, uint linen, uint legs, uint leather, uint trim, uint wool, uint iris)
            {
                this[Dye.Skin] = skin; this[Dye.Hair] = this[Dye.Lash] = hair; this[Dye.Coat] = coat; this[Dye.Linen] = linen;
                this[Dye.Legs] = legs; this[Dye.Leather] = leather; this[Dye.Trim] = trim; this[Dye.Wool] = wool; this[Dye.Eye] = iris;
                this[Dye.Metal] = 0x9aa1a6; this[Dye.Mouth] = 0x4a1c1c; this[Dye.Tooth] = 0xb9ab90; this[Dye.Sole] = 0x1d1713;
            }
            void Over(params string[] usual)
            {
                if (!plated) { Wear(usual); return; }
                if (armour == Ware.Mail) Wear("mail", "mailskirt", "undershirt", "belt.wide");
                else Wear("jerkin", "jerkinskirt", "undershirt", "belt.wide");
            }
            grime = .45f;
            fast = .95f;
            switch (seat)
            {
                case 0: // The bosun: a broad woad jumper, a madder cap and a full beard.
                    Shape("male", 1); Shape("strong", .55f); Shape("heavy", .35f); Shape("chin-width", .5f); Shape("nose-width1", .5f);
                    Colours(0xdba279, 0x6b3a1e, 0x2a3647, 0xb8ad93, 0x2f2b27, 0x3f2a1c, 0x3f4f62, 0x6f4a40, 0x4f7186);
                    Hair("crop", "hat.knit");
                    Wear("hat.knit", "brow.full", "beard.full", "beard.lip");
                    Over("smock", "smockskirt", "belt"); Wear("skin.hands", "tucked", "boots");
                    break;
                case 1: // The pilot: a long weld coat and a black braid.
                    Shape("male", -.9f); Shape("strong", .25f); Shape("thin", .15f); Shape("cheek-bones", .7f); Shape("asian", .55f); Shape("eye-epicanthus-in", .4f);
                    Colours(0xc98f63, 0x17120f, 0xb3a47c, 0xc6bb9f, 0x6f6655, 0x4a3120, 0x55706c, 0x55706c, 0x3b2414);
                    Hair("braid", null);
                    Wear("brow.fine", "scarf");
                    Over("coat", "coatskirt", "belt.wide"); Wear("skin.hands", "tucked", "boots");
                    break;
                case 2: // The purser: white sleeves, a black vest, a wide hat and a satchel.
                    Shape("male", .85f); Shape("thin", .45f); Shape("african", .85f); Shape("head-rectangular", .4f); Shape("chin-prominent", .4f);
                    Colours(0x5a3525, 0x120e0d, 0x29292e, 0xd6ccb4, 0x857558, 0x563a26, 0x9a8249, 0x7f7667, 0x3b2414);
                    string brim = forBed ? null : "hat.felt";
                    Hair("crop", brim);
                    Wear(brim, "brow.full", "beard.lip");
                    if (plated) Over(); else Wear("undershirt", "vest", "sash");
                    Wear("skin.hands", "breeches", "stockings", "shoes");
                    if (!forBed) Wear("strap", "satchel");
                    break;
                default: // The forager: a moss green cape over madder wool and a cloud of red hair.
                    Shape("male", -.75f); Shape("heavy", .3f); Shape("hips", .4f); Shape("head-round", .5f); Shape("nose-point-up", .5f);
                    Colours(0xefc3a0, 0x8f4a2a, 0x617540, 0xb9ac8c, 0x753f2a, 0x5c3d28, 0x8d4a3a, 0x8d4a3a, 0x4e7a52);
                    Hair("round", null);
                    Wear("brow.fine", "mantle", "hooddown");
                    if (plated) Over(); else Wear("jumper", "belt");
                    Wear("skin.hands", "trousers", "shoes");
                    break;
            }
            Wear("skin.head", "eye.L", "eye.R", "lash.L", "lash.R", "teeth");
            stubble = seat == 2 ? .5f : 0;
        }

        // sRGB. Ambient light goes in the fourth byte.
        // The painter's pale skins are brighter than any skin out of doors, and the deepest darker: even
        // that sends back a twentieth of the light, and is brown rather than red.
        static Vector3 Muted(Vector3 c)
        {
            float grey = c.X * .3f + c.Y * .59f + c.Z * .11f;
            float pale = Rules.Ease((grey - .52f) / .28f);
            c = Vector3.Lerp(new Vector3(grey), c, .80f + .16f * pale) * new Vector3(.97f, .97f - .03f * pale, 1 - .10f * pale);
            c *= 1 + (.38f * Math.Max(0, .45f - grey) - .42f * Math.Max(0, grey - .58f)) / Math.Max(.15f, grey);
            return new Vector3(c.X, Math.Max(c.Y, c.X * .67f), Math.Max(c.Z, c.X * .52f));
        }

        // The bare skin of a person as one number, for the places where hair lets it through.
        internal float Hide
        {
            get
            {
                var c = Muted(Rgb(this[Dye.Skin])) * 255;
                return MathF.Floor(c.X) + MathF.Floor(c.Y) * 256 + MathF.Floor(c.Z) * 65536;
            }
        }

        internal uint Tint(Dye slot, Vector3 at, Vector3 normal, float shade, float blood, float beard)
        {
            if (cuffs != null && slot == Dye.Coat &&
                (Vector3.DistanceSquared(at,cuffs[0]) < .0037f || Vector3.DistanceSquared(at,cuffs[1]) < .0037f ||
                 at.Y > .827f && MathF.Abs(at.X) < .064f))
                slot = Dye.Linen;
            var c = Rgb(this[slot]);
            float light = (c.X + c.Y + c.Z) / 3;
            if (slot == Dye.Skin)
            {
                c = Muted(c);
                // Blood shows more through pale skin, and darker on dark.
                var flushed = new Vector3(c.X * (.98f + .02f * light), c.Y * (.62f + .10f * (1 - light)), c.Z * (.60f + .14f * (1 - light)));
                // Lips are skin as well, a little redder and no more than that.
                c = Vector3.Lerp(c, flushed, .70f * blood * (1 - .40f * Rules.Ease((blood - .66f) / .30f)));
                // A face is never one colour: yellower at the brow, ruddier here and there.
                float uneven = MathF.Sin(at.X * 83 + 3 * MathF.Sin(at.Y * 61 + Phase)) * MathF.Sin(at.Y * 97 + at.Z * 71 + Phase * 2);
                c *= Vector3.One + new Vector3(.012f, .035f, .045f) * uneven;
                // What was shaved this morning is the same skin, only darker. Fair hair hardly shows.
                var hair = Rgb(this[Dye.Hair]);
                float depth = 1 - .8f * (hair.X * .3f + hair.Y * .59f + hair.Z * .11f);
                if (stubble > 0) c *= Vector3.One - new Vector3(.40f, .375f, .34f) * (beard * stubble * depth);
                shade = .32f + .68f * shade;
            }
            else if (slot != Dye.Eye && slot != Dye.Mouth && slot != Dye.Tooth && slot != Dye.Metal)
            {
                // Plant dyes, washed often. Uneven, bleached on the shoulders,
                // and with the road on the hem.
                if (slot != Dye.Hair && slot != Dye.Lash) c = Vector3.Lerp(new Vector3(c.X * .3f + c.Y * .59f + c.Z * .11f) * new Vector3(1.03f, 1, .93f), c, fast) * .94f;
                // Hair is brown, never violet, and copper only in the sun.
                if (slot == Dye.Hair || slot == Dye.Lash)
                {
                    c = Vector3.Lerp(new Vector3(c.X * .3f + c.Y * .59f + c.Z * .11f), c, .80f);
                    c = new Vector3(c.X, Math.Min(c.Y, c.X * .97f), Math.Min(c.Z, c.X * (light > .5f ? .93f : .84f))) * .92f;
                    // Not even black hair is soot.
                    c *= Math.Max(1, .15f / Math.Max(.05f, (c.X + c.Y + c.Z) / 3));
                }
                float patch = MathF.Sin(at.X * 31 + 2 * MathF.Sin(at.Y * 17 + Phase)) + MathF.Sin(at.Z * 37 + at.Y * 23 + Phase * 2);
                c *= 1 + .035f * patch;
                if (slot != Dye.Hair && slot != Dye.Lash)
                {
                    c = Vector3.Lerp(c, new Vector3(light) * 1.15f + new Vector3(.06f, .053f, .035f), .30f * Math.Max(0, normal.Y) * Rules.Clamp((at.Y - .5f) * 4, 0, 1));
                    float mud = grime * Rules.Clamp((.20f + .025f * patch - at.Y) / .20f, 0, 1);
                    c = Vector3.Lerp(c, new Vector3(.33f, .26f, .185f), .7f * mud * mud);
                }
            }
            float dark = Math.Min(1.25f, shade);
            c *= .62f + .38f * dark;
            uint Byte(float v) => (uint)(Rules.Clamp(v, 0, 1) * 255 + .5f);
            return Byte(c.X) | Byte(c.Y) << 8 | Byte(c.Z) << 16 | Byte(shade) << 24;
        }

        float Phase => (identity & 63) * .1f;
        static Vector3 Rgb(uint c) => new Vector3((c >> 16) & 255, (c >> 8) & 255, c & 255) / 255f;
    }
}

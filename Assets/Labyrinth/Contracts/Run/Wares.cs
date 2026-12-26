using System;

namespace Labyrinth.Contracts
{
    public enum Ware : byte
    {
        None, Bandage, Tonic, Bread, Flask, Firepot, Salt, Handbell, Rope, Key, Moonwort, Hammerhead,
        Knife, Spear, Axe, Maul, Jerkin, Mail,
        // Second edition
        Honey, Broth, Rum, Smokepot, Snare, Songbird, Charm, Chart, Ladder, Planks, Whetstone, Picks, Swill,
        Cutlass, Billhook, Cloak, Herbmask, Buckler, Count
    }

    public enum WareUse : byte { None, Heal, Cure, Oil, Throw, Weapon, Armour, Carry, Set, Look, Mend }

    // What a thing is called, what it costs and what it does. Adding an item
    // means adding a row.
    public readonly struct WareCard
    {
        public readonly string Name, Blurb;
        public readonly WareUse Use;
        public readonly byte Stack, Price, Power, Windup, Recover, Wear;
        public readonly float Reach, Arc; // metres from the chest, cosine of the half angle
        public WareCard(string name, string blurb, WareUse use, byte stack, byte price, byte power = 0,
                        byte windup = 0, byte recover = 0, byte wear = 0, float reach = 0, float arc = 0)
        {
            Name = name; Blurb = blurb; Use = use; Stack = stack; Price = price; Power = power;
            Windup = windup; Recover = recover; Wear = wear; Reach = reach; Arc = arc;
        }
    }

    // Metres along the tool from the centre of the closed hand. The narrow
    // shaft ends at Neck. Only the part above that needs the full sweep of
    // the head. The attack card separately includes the hunter's reach.
    public readonly struct WeaponFit
    {
        // Radius in metres through the grasp, including the binding.
        public const float HandleRadius = .020f;
        public readonly float Butt, Neck, Tip, Radius;

        WeaponFit(float butt, float neck, float tip, float radius)
        {
            Butt = butt;
            Neck = neck;
            Tip = tip;
            Radius = radius;
        }

        public static WeaponFit Of(Ware tool) => tool switch
        {
            Ware.Spear => new WeaponFit(.081f, 0, Outfitter.SpearLength, .057f),
            Ware.Axe => new WeaponFit(.135f, .43f, .655f, .16f),
            Ware.Maul => new WeaponFit(.14f, .54f, .70f, .155f),
            Ware.Cutlass => new WeaponFit(.10f, .40f, .8104f, .14f),
            Ware.Billhook => new WeaponFit(.14f, .47f, .64f, .207f),
            Ware.Count => new WeaponFit(.10f, .30f, .56f, .054f), // rival's cudgel
            _ => new WeaponFit(.07f, .06f, .25f, .032f)
        };
    }

    public static class Wares
    {
        static readonly WareCard[] cards =
        {
            new WareCard("nothing", "", WareUse.None, 0, 0),
            new WareCard("bandage", "Mends two hearts.", WareUse.Heal, 3, 3, 4),
            new WareCard("tonic", "Cures poison. Mends one heart.", WareUse.Cure, 2, 3, 2),
            new WareCard("bread", "Mends one heart.", WareUse.Heal, 4, 1, 2),
            new WareCard("oil flask", "Two and a half minutes of light.", WareUse.Oil, 3, 2),
            new WareCard("firepot", "Throw it. Burns brambles and staggers most things.", WareUse.Throw, 3, 4, 5),
            new WareCard("grave salt", "Throw it. Old, drowned things hate it.", WareUse.Throw, 3, 3, 2),
            new WareCard("handbell", "Ring it. Nobody in town will say what it is for.", WareUse.Throw, 1, 5, 1),
            new WareCard("rope and hook", "Climb a marked wall. It stays there for the way back.", WareUse.Carry, 2, 4),
            new WareCard("iron key", "Fits one coffer in the hedge ring.", WareUse.Carry, 1, 0),
            new WareCard("moonwort", "Pale leaves. The healer wants it.", WareUse.Carry, 1, 0),
            new WareCard("smith's maul head", "It has the smith's mark on it.", WareUse.Carry, 1, 0),
            new WareCard("ship's knife", "Quick and short. Never breaks.", WareUse.Weapon, 1, 0, 1, 4, 11, 0, 1.75f, .5f),
            new WareCard("spear", "Long reach. Keeps them off you.", WareUse.Weapon, 1, 8, 2, 7, 17, 60, 2.85f, .82f),
            new WareCard("axe", "Slow. Cuts wide and hits hard.", WareUse.Weapon, 1, 9, 4, 13, 24, 55, 2.15f, .3f),
            new WareCard("maul", "Very slow. Breaks stone.", WareUse.Weapon, 1, 10, 5, 16, 28, 70, 2.1f, .55f),
            new WareCard("leather jerkin", "Takes the edge off some blows.", WareUse.Armour, 1, 7, 1, wear: 14),
            new WareCard("ringmail", "Turns most blows. Loud and heavy.", WareUse.Armour, 1, 14, 2, wear: 18),
            new WareCard("comb of honey", "Mends three hearts, slowly. A blow stops it.", WareUse.Heal, 2, 4, 6),
            new WareCard("hot broth", "Mends one heart and warms you through.", WareUse.Heal, 2, 3, 2),
            new WareCard("rum", "Warms you. The next two blows hurt less.", WareUse.Heal, 2, 3),
            new WareCard("smoke pot", "Throw it. Whatever hunts you loses you in the smoke.", WareUse.Throw, 2, 5),
            new WareCard("snare", "Set it behind you. The next thing to cross it is held fast.", WareUse.Set, 2, 4),
            new WareCard("clockwork bird", "Wind it and set it down. It sings, and they go to look.", WareUse.Set, 1, 6),
            new WareCard("iron charm", "Takes the one blow that would have ended you. Then it is only iron.", WareUse.Carry, 1, 12),
            new WareCard("maze chart", "Hold it in the maze. It tells you which way the next gate lies.", WareUse.Look, 1, 9),
            new WareCard("ladder", "Climbs a marked wall in half the time, loaded too. It comes with you.", WareUse.Carry, 1, 7),
            new WareCard("planks", "Lay them over a pool. They stay.", WareUse.Carry, 2, 3),
            new WareCard("whetstone", "Takes half the wear off a weapon.", WareUse.Mend, 2, 4),
            new WareCard("picklocks", "Open one iron lock without its key.", WareUse.Carry, 1, 8),
            new WareCard("swill", "Somebody sold you this. It does nothing at all.", WareUse.Carry, 3, 0),
            new WareCard("cutlass", "Quick and wide. Light on stone and soon blunt.", WareUse.Weapon, 1, 9, 2, 5, 13, 44, 1.95f, .1f),
            new WareCard("billhook", "A long reach that hooks. Cuts brambles, and briars twice.", WareUse.Weapon, 1, 11, 3, 11, 20, 60, 2.6f, .5f),
            new WareCard("wool cloak", "Warm and quiet. They notice you later. No help against a blow.", WareUse.Armour, 1, 8, 0, wear: 24),
            new WareCard("herb mask", "Keeps fever out. No help against a blow.", WareUse.Armour, 1, 5, 0, wear: 30),
            new WareCard("buckler", "Stops one blow dead. Then it needs ten breaths.", WareUse.Armour, 1, 11, 0, wear: 12),
        };

        public static WareCard Card(Ware good) => cards[(int)good];
        public static bool Valid(Ware good) => good < Ware.Count;
        public static bool Pocketed(Ware good) => good != Ware.None && Valid(good) && !IsWeapon(good) && !IsArmour(good);
        public static bool IsWeapon(Ware good) => Valid(good) && cards[(int)good].Use == WareUse.Weapon;
        public static bool IsArmour(Ware good) => Valid(good) && cards[(int)good].Use == WareUse.Armour;

        static Wares()
        {
            if (cards.Length != (int)Ware.Count) throw new InvalidOperationException("Missing item card");
        }
    }

    public readonly struct Lot
    {
        public readonly Ware Ware;
        public readonly byte Count;
        public Lot(Ware good, byte count = 1) { Ware = good; Count = count; }
        public bool Empty => Count == 0;
    }
}

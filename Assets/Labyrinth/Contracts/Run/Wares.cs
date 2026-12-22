using System;

namespace Labyrinth.Contracts
{
    public enum Ware : byte
    {
        None, Bandage, Tonic, Bread, Flask, Firepot, Salt, Handbell, Rope, Key, Moonwort, Hammerhead,
        Knife, Spear, Axe, Maul, Jerkin, Mail, Count
    }

    public enum WareUse : byte { None, Heal, Cure, Oil, Throw, Weapon, Armour, Carry }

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
        };

        public static WareCard Card(Ware good) => cards[(int)good];
        public static bool Valid(Ware good) => good < Ware.Count;
        public static bool Pocketed(Ware good) => good > Ware.None && good < Ware.Knife;
        public static bool IsWeapon(Ware good) => good >= Ware.Knife && good <= Ware.Maul;
        public static bool IsArmour(Ware good) => good == Ware.Jerkin || good == Ware.Mail;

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

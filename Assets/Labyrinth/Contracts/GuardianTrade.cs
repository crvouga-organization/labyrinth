namespace Labyrinth.Contracts
{
    public readonly partial struct GuardianHome
    {
        // WorkTicks already spent in the current second cannot be traded.
        public bool CanTrade(in Sailor p)
        {
            if (!p.Active || p.Selected != Outfitter.TalkSlot || p.StrikeTicks != 0) return false;
            if (Kind == GuardianKind.Vey) return (p.Gear & Gear.Spear) != 0 && p.Provisions == 0;
            return Kind == GuardianKind.Orro && (p.Gear & Gear.Wraps) == 0 &&
                p.Provisions * Rules.Hz - p.WorkTicks >= RationSeconds * Rules.Hz;
        }

        string Ask => Kind == GuardianKind.Vey ? "Ask Vey about the weight lock" : "Ask Orro about the hunter";

        internal string Terms(in Sailor p)
        {
            if (p.Selected != Outfitter.TalkSlot) return Ask + "  /  4  Trade";
            if (Kind == GuardianKind.Vey)
            {
                if (CanTrade(p)) return $"Give Vey your spear for {RationSeconds} s of provisions";
                return Ask + (p.Provisions > 0 ? "  /  Pack full" : "  /  Bring a spear to trade for food");
            }
            if (CanTrade(p)) return $"Give Orro {RationSeconds} s of provisions for foot wraps";
            return Ask + ((p.Gear & Gear.Wraps) != 0 ? "  /  Wraps on" :
                $"  /  Bring {RationSeconds} s of provisions for wraps");
        }
    }

    public static partial class Guardians
    {
        // Only invoked for a confirmed Use. The two refuges are far apart,
        // so the confirmed position identifies the speaker without a wire ID.
        public static string Prompt(IIsland island, in Sailor sailor, out int source)
        {
            var homes = For(island);
            for (int i = 0; i < homes.Count; i++)
            {
                var home = homes[i];
                if ((home.At - sailor.Position).Squared > 4) continue;
                source = home.Source;
                return home.Terms(sailor);
            }
            source = -1;
            return null;
        }
    }
}

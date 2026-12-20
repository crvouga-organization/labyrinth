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

        const string AskVey = "Ask Vey about the weight lock", AskOrro = "Ask Orro about the hunter";
        const string Trade = "  /  4  Trade";

        // Both prices are fixed at the refuge. Format them once on mount,
        // even if four visitors keep the offer in view for many snapshots.
        static (string, string) TradeText(GuardianKind kind, byte seconds) => kind == GuardianKind.Vey
            ? ($"Give Vey your spear for {seconds} s of provisions", AskVey + "  /  Bring a spear to trade for food")
            : ($"Give Orro {seconds} s of provisions for foot wraps", AskOrro + $"  /  Bring {seconds} s of provisions for wraps");

        internal string Terms(in Sailor p)
        {
            if (p.Selected != Outfitter.TalkSlot) return Kind == GuardianKind.Vey ? AskVey + Trade : AskOrro + Trade;
            if (CanTrade(p)) return quote;
            if (Kind == GuardianKind.Vey)
                return p.Provisions > 0 ? AskVey + "  /  Pack full" : request;
            return (p.Gear & Gear.Wraps) != 0 ? AskOrro + "  /  Wraps on" : request;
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

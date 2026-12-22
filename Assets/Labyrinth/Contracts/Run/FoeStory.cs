using System;

namespace Labyrinth.Contracts
{
    // What the island remembers about each of the six that may wait at the
    // heart. The people who tell it are in RunStory. They leave these gaps
    // for whichever one this run has.
    public static class FoeStory
    {
        public readonly struct Legend
        {
            public readonly string Past, Tale, Cure, Seen, Mural, Known;
            public Legend(string past, string tale, string cure, string seen, string mural, string known)
            {
                Past = past; Tale = tale; Cure = cure; Seen = seen; Mural = mural; Known = known;
            }
        }

        static readonly Legend warden = new Legend(
            "the thing at the centre drowned long ago.",
            "A man who promised a town he'd hold back the sea. He did. Then nobody came to say he could stop.",
            "With {weak}. When it touches him he remembers, and stands still. Hit him then. I'd say be kind, but be quick.",
            "Him. Big fellow.",
            "A crowned man holds back the sea. Someone offers him {weak}. He has lowered his hands.",
            "The Warden cannot bear {weak}.");

        static readonly Legend[] others =
        {
            new Legend("what sits at the centre was planted there, and has not stopped growing.",
                "A gardener. They asked her for a hedge nobody could cross. She gave them all of herself. It's still coming up.",
                "With {weak}. She lets go of the ground when it burns, and she's nothing without the ground. Watch where she points.",
                "Her. Rooted to the spot, and don't think that helps.",
                "A woman stands in the earth to her waist. Someone holds {weak} to her hem. The hedges have fallen open.",
                "The Rootmother cannot bear {weak}."),
            new Legend("the thing at the centre used to mend nets, before the nets were for people.",
                "A netmaker. The best there was. She said she'd catch whatever came up from the sea. She's never said what she caught.",
                "With {weak}. It goes up her threads faster than she does. Down she comes. Don't stand where you were standing.",
                "Her. Legs. I'd rather not go on.",
                "A many-armed figure hangs above a street of threads. Below, someone lifts {weak}. The threads are already gone.",
                "The Weaver cannot bear {weak}."),
            new Legend("what lies at the centre came up a drain when it was the size of a thumb.",
                "They kept her in the cistern to clean it. She cleaned it. Then she cleaned the well, and the cellar, and the cellarman.",
                "With {weak}. It dries her, and the floor as well. Then there's somewhere to put your feet.",
                "Her. Pale. I had to throw the boots away.",
                "A soft white shape fills a court from wall to wall. A child pours {weak} in a ring. Inside it the floor is dry.",
                "The Pale Mother cannot bear {weak}."),
            new Legend("the thing at the centre was cast, not born. It rang every hour until the hours ran out.",
                "The bell from the old harbour church. They hung it in there to keep time for the dead. It learned to walk so it could be punctual.",
                "With {weak}. It can't abide another voice in the same note. It cracks. Step through the sound, not away from it.",
                "Not so much a him as a noise.",
                "A walking bell strikes itself. Rings spread from it like water. Someone small lifts {weak}, and the bell is split.",
                "The Carillon cannot bear {weak}."),
            new Legend("the thing at the centre has had no eyes since before the walls.",
                "A king who had every lamp put out so nobody would see how old he was. He hears very well now. He's had the practice.",
                "With {weak}. Close to, it's all he can hear. Till then walk softly, and keep a wall at your back. He won't see it.",
                "Him. Up there. I kept very quiet and he kept very hungry.",
                "A crowned bat bends its ear to a street. One person stands still beside a wall. Another holds {weak} over their head.",
                "The Blind King cannot bear {weak}."),
        };

        public static Legend Of(FoeKind boss) => boss >= FoeKind.Rootmother && boss <= FoeKind.BlindKing ? others[boss - FoeKind.Rootmother] : warden;

        // The gaps that a boss fills. The weakness itself is filled in afterwards.
        public static string Fill(string text, RunPlan plan)
        {
            if (text.IndexOf("{boss", StringComparison.Ordinal) < 0) return text;
            var it = Of(plan.Boss);
            return text.Replace("{boss-past}", it.Past).Replace("{boss-tale}", it.Tale).Replace("{boss-cure}", it.Cure)
                .Replace("{boss-seen}", it.Seen).Replace("{boss-mural}", it.Mural).Replace("{boss-known}", it.Known)
                .Replace("{boss}", Foes.Card(plan.Boss).Name);
        }
    }
}

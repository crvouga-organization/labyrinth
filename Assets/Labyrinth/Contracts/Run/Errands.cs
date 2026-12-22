using System;

namespace Labyrinth.Contracts
{
    // Somewhere on the island that is worth the walk. Each keeps one or two
    // things that belong there. An errand may send the crew to one of them.
    public enum PlaceKind : byte
    {
        None, Beacon, Well, Barrow, Gibbet, Hives, Kiln, Tower, Boathouse, Stones, Trap, Orchard, Smokehouse, Cell, Cart, Bank, Count
    }

    // Where a place would stand: high, low, among trees, near the port, near the maze.
    [Flags] public enum Lie : byte { Any = 0, High = 1, Low = 2, Trees = 4, Near = 8, Far = 16 }

    public readonly struct PlaceCard
    {
        public readonly string Name, Say;    // "the old well", and what people know of it
        public readonly float Solid;
        public readonly Lie Lie;
        public readonly Ware First, Second;  // what is always there, and what is there when luck allows
        public readonly byte Count, Coins;
        public readonly FoeKind Guard;       // what has moved in
        public readonly byte Guards;
        public PlaceCard(string name, string say, float solid, Lie lie, Ware first, byte count, Ware second, byte coins = 0,
                         FoeKind guard = FoeKind.Rat, byte guards = 0)
        {
            Name = name; Say = say; Solid = solid; Lie = lie; First = first; Count = count; Second = second; Coins = coins;
            Guard = guard; Guards = guards;
        }
    }

    public static class Places
    {
        static readonly PlaceCard[] cards =
        {
            default,
            new PlaceCard("the dark beacon", "It has a view of the whole road.", 1.3f, Lie.High, Ware.Flask, 1, Ware.Firepot),
            new PlaceCard("the old well", "People drop things in it. People drop everything in it.", 1.05f, Lie.Near, Ware.Rope, 1, Ware.Handbell, 3),
            new PlaceCard("the barrow", "Somebody important. Nobody remembers who.", 1.5f, Lie.Far, Ware.Salt, 2, Ware.Charm, 4, FoeKind.Moth, 1),
            new PlaceCard("the gibbet", "Empty this year.", .5f, Lie.High, Ware.Picks, 1, Ware.Cutlass, 2),
            new PlaceCard("the hives", "Nobody has kept them since spring.", .9f, Lie.Trees, Ware.Honey, 2, Ware.None),
            new PlaceCard("the charcoal kiln", "Mind the lid. It is never quite out.", 1.4f, Lie.Trees, Ware.Firepot, 2, Ware.Smokepot),
            new PlaceCard("the watchtower", "The last guard drew what he could see from it.", 1.3f, Lie.High | Lie.Far, Ware.Chart, 1, Ware.Spear),
            new PlaceCard("the boathouse", "There is no boat in it. That is a different story.", 1.6f, Lie.Low, Ware.Planks, 2, Ware.Buckler),
            new PlaceCard("the standing stones", "Nine of them. Pim has checked.", 1.2f, Lie.High, Ware.Tonic, 1, Ware.Songbird, 2),
            new PlaceCard("the fish trap", "It still catches things. Mostly fish.", .9f, Lie.Low, Ware.Snare, 2, Ware.Bread),
            new PlaceCard("the last orchard", "The apples are fine. The path to it is not.", .7f, Lie.Near | Lie.Trees, Ware.Bread, 2, Ware.Bandage),
            new PlaceCard("the smokehouse", "You can smell it from the road. So can everything.", 1.3f, Lie.Near, Ware.Bread, 2, Ware.Broth, 0, FoeKind.Rat, 2),
            new PlaceCard("the hermit's cell", "He went into the maze to be alone.", 1.3f, Lie.Trees | Lie.Far, Ware.Bandage, 2, Ware.Charm),
            new PlaceCard("the broken cart", "It was going the other way, fast.", 1.2f, Lie.Far, Ware.Whetstone, 1, Ware.Billhook, 3),
            new PlaceCard("the sandbank", "What the tide leaves, it wants back.", .8f, Lie.Low, Ware.Buckler, 1, Ware.Whetstone, 5, FoeKind.Rat, 2),
        };

        public static PlaceCard Card(PlaceKind kind) => cards[(int)kind];
        static Places()
        {
            if (cards.Length != (int)PlaceKind.Count) throw new InvalidOperationException("Missing place");
        }
    }

    // Visit: do something at each place. Clear: put down what lives there.
    // Stand: hold a place while things come. Lead: bring somebody back.
    // Race: get there in time. Riddle: choose the right answer.
    public enum QuestKind : byte { Visit, Clear, Stand, Lead, Race, Riddle }

    public enum Quest : byte
    {
        Letter, Watch, Verse,
        Perrin, Bones, Suppers,
        Lamp, Rods, Mile, Spring, Cart,
        Wolves, Spoons, Hat, Tideline,
        Whispers, Bees,
        Empty, Nines, Count
    }

    public struct QuestCard
    {
        public string Name;
        public Person Giver;
        public QuestKind Kind;
        public PlaceKind Place;
        public byte Count;          // places to visit, foes to clear or waves to stand
        public Ware Needs;          // used up at each place
        public FoeKind Foe;
        public byte Foes;           // guards, or the pack to be cleared
        public short Seconds;
        public sbyte Only;          // Theme it belongs to, or -1
        public string Ask, Offer, Yes, Wait, Done; // the crew asks, they explain, the crew agrees, they fret, they thank
        public string Act;          // what the use key does there
        public string Note;
        public Ware Give, Or;       // a choice of thanks
        public byte GiveCount, OrCount, Coins;
        public Mark Learn;
        public bool Friend;         // will stand at the quay when the crew comes running
        public string[] Answers;    // a riddle's. The first is right.
        public string Wrong;        // what a wrong one gets
    }

    public static class Quests
    {
        static readonly QuestCard[] cards = Write();
        public static QuestCard Card(Quest e) => cards[(int)e];

        static QuestCard[] Write()
        {
            var c = new QuestCard[(int)Quest.Count];
            void Add(Quest e, QuestCard card) => c[(int)e] = card;

            Add(Quest.Letter, new QuestCard
            {
                Name = "A letter for the hermit", Giver = Person.Smith, Kind = QuestKind.Visit, Place = PlaceKind.Cell, Count = 1, Only = -1,
                Ask = "Is that a letter?", Offer = "For the hermit. Three years of it. Leave it at the cell in the trees, would you? Don't read it. It rhymes.",
                Yes = "I'll take it.", Wait = "Not there yet? No. No hurry. It has only been three years.",
                Done = "And no answer. Well. He always was a listener. Here, I made these for a braver version of me.",
                Act = "Leave the letter", Note = "Marrow's letter goes to the hermit's cell in the trees.",
                Give = Ware.Buckler, GiveCount = 1, Or = Ware.Whetstone, OrCount = 2
            });
            Add(Quest.Watch, new QuestCard
            {
                Name = "The night watch", Giver = Person.Smith, Kind = QuestKind.Stand, Place = PlaceKind.Beacon, Count = 2, Seconds = 45, Only = -1,
                Foe = FoeKind.Hound, Foes = 2,
                Ask = "Who watches the road?", Offer = "Nobody. The last one ran. Light the brazier at the beacon and stand by it until the hounds lose heart. Then I'll come myself.",
                Yes = "I'll stand it.", Wait = "Light it, stand close, and don't wander off after the first one.",
                Done = "I could hear it from here. When you come out of that maze, look for me on the quay. I'll be the one with the hammer.",
                Act = "Light the brazier and stand watch", Note = "Hold the dark beacon until the hounds give up.",
                Give = Ware.Snare, GiveCount = 2, Or = Ware.Firepot, OrCount = 2, Friend = true
            });
            Add(Quest.Verse, new QuestCard
            {
                Name = "The best verse", Giver = Person.Smith, Kind = QuestKind.Riddle, Only = -1,
                Ask = "Stuck on a rhyme?", Offer = "\u201cThe Warden stands beneath the tide. He holds the door, and...\u201d And what? I've been at it since Tuesday.",
                Yes = "", Wait = "\u201c...and...\u201d",
                Done = "Oh, that's horrible. That's perfect. Give me your weapon. No, the other end.",
                Act = "", Note = "Marrow needs a rhyme.", Give = Ware.Whetstone, GiveCount = 2, Coins = 6,
                Answers = new[] { "\u201c...and we're outside.\u201d", "\u201c...hammer hammer hammer.\u201d", "\u201c...he's very wide.\u201d" },
                Wrong = "No. No, I can feel the anvil judging us. Never mind."
            });
            Add(Quest.Perrin, new QuestCard
            {
                Name = "Perrin is late", Giver = Person.Healer, Kind = QuestKind.Lead, Place = PlaceKind.Orchard, Count = 1, Only = -1,
                Ask = "Is somebody missing?", Offer = "Perrin. Seven, all elbows. Went to the last orchard for apples before breakfast. Bring them back at a walk.",
                Yes = "I'll fetch them.", Wait = "The last orchard. Try calling. Then try mentioning cake.",
                Done = "In one piece! I'm going to sit down. You'll have friends on the quay tonight, and take this. It was their mother's.",
                Act = "Tell Perrin it is time to go home", Note = "Perrin is at the last orchard and should be at Odile's.",
                Give = Ware.Charm, GiveCount = 1, Or = Ware.Honey, OrCount = 2, Friend = true
            });
            Add(Quest.Bones, new QuestCard
            {
                Name = "Put back the bones", Giver = Person.Healer, Kind = QuestKind.Visit, Place = PlaceKind.Barrow, Count = 3, Only = (sbyte)Theme.Haunted,
                Ask = "Why are the graves open?", Offer = "Somebody has been borrowing. There are three piles of them about the hill. Put them back under something. Be polite.",
                Yes = "I'll be polite.", Wait = "Three piles. If one of them moves, you have found the wrong sort.",
                Done = "Then they'll sleep tonight, and so will I. None of them will trouble the road now. Take the salt anyway.",
                Act = "Cover the bones", Note = "Three piles of bones want covering.",
                Give = Ware.Salt, GiveCount = 3, Or = Ware.Charm, OrCount = 1, Learn = Mark.Truce
            });
            Add(Quest.Suppers, new QuestCard
            {
                Name = "Supper for the chalked doors", Giver = Person.Healer, Kind = QuestKind.Visit, Count = 2, Needs = Ware.Bread, Only = (sbyte)Theme.Plague,
                Ask = "Who feeds the sick?", Offer = "Nobody, that's rather the trouble. Two houses outside the town. Leave a loaf at each door, knock, and step well back.",
                Yes = "I'll knock.", Wait = "Two doors, a loaf each. Hesper bakes. The barrel by the market has some.",
                Done = "They're eating. That's most of medicine. Wear this in there, and nothing you breathe or meet will give you a fever.",
                Act = "Leave a loaf and knock", Note = "Two chalked doors outside town want a loaf each.",
                Give = Ware.Herbmask, GiveCount = 1, Or = Ware.Tonic, OrCount = 3
            });
            Add(Quest.Lamp, new QuestCard
            {
                Name = "The dark lamp", Giver = Person.Builder, Kind = QuestKind.Visit, Place = PlaceKind.Beacon, Count = 1, Needs = Ware.Flask, Only = -1,
                Ask = "Is the beacon meant to be dark?", Offer = "No, and I've counted forty nights. It only wants a flask of oil. Fill it, and whoever still sails will stand by you on the quay.",
                Yes = "I'll light it.", Wait = "One flask, up at the beacon. It's a hundred and six steps. Not one of them is level.",
                Done = "I saw it from here! Forty-one would have been too many. There'll be friends on the quay. And this. I made two.",
                Act = "Fill the lamp from your flask", Note = "The dark beacon wants a flask of oil.",
                Give = Ware.Ladder, GiveCount = 1, Or = Ware.Rope, OrCount = 2, Friend = true
            });
            Add(Quest.Rods, new QuestCard
            {
                Name = "The surveyor's rods", Giver = Person.Builder, Kind = QuestKind.Visit, Count = 3, Only = -1,
                Ask = "Have you lost something?", Offer = "Three brass rods. I left them standing on the hill in a straight line. Then the hill moved. Fetch them and I'll draw you the maze.",
                Yes = "I'll look for them.", Wait = "Brass, taller than you, with a red rag on top. Three. I'd remember if it were four.",
                Done = "One, two, three. There. That's the maze as it was on Monday. It has been restless, but the gates don't move.",
                Act = "Pull up the brass rod", Note = "Three brass rods stand about the hills.",
                Give = Ware.Chart, GiveCount = 1, Or = Ware.Planks, OrCount = 2, Coins = 4
            });
            Add(Quest.Mile, new QuestCard
            {
                Name = "The long mile", Giver = Person.Builder, Kind = QuestKind.Race, Place = PlaceKind.Stones, Count = 1, Seconds = 0, Only = -1,
                Ask = "You look like you want to bet.", Offer = "I say nobody can reach the standing stones before I finish counting. I count fast. Touch the tallest. Starting when you nod.",
                Yes = "Start counting.", Wait = "Too slow! I'd stopped for tea. Want to go again?",
                Done = "I'd got as far as the last ten. That's never happened. Fair's fair, and the coins are honest.",
                Act = "Touch the tallest stone", Note = "Pim is counting. Touch the tallest standing stone.",
                Give = Ware.Rum, GiveCount = 1, Or = Ware.Smokepot, OrCount = 1, Coins = 12
            });
            Add(Quest.Spring, new QuestCard
            {
                Name = "Thaw the spring", Giver = Person.Builder, Kind = QuestKind.Visit, Place = PlaceKind.Well, Count = 1, Needs = Ware.Firepot, Only = (sbyte)Theme.Frozen,
                Ask = "What does the town drink?", Offer = "Icicles. The old well is frozen as deep as I can measure. One fire pot down the shaft, and stand somewhere else.",
                Yes = "I'll warm it up.", Wait = "One fire pot, down the old well. Then stand somewhere else. That part matters.",
                Done = "Water! Moving water! Take the cloak. It was for the well.",
                Act = "Drop a fire pot down the shaft", Note = "The old well is frozen. A fire pot would thaw it.",
                Give = Ware.Cloak, GiveCount = 1, Or = Ware.Broth, OrCount = 2, Coins = 3
            });
            Add(Quest.Cart, new QuestCard
            {
                Name = "The drowned cart", Giver = Person.Builder, Kind = QuestKind.Visit, Place = PlaceKind.Cart, Count = 1, Needs = Ware.Planks, Only = (sbyte)Theme.Flooded,
                Ask = "Where is the rest of your timber?", Offer = "On a cart. The cart is in the mud. Put planks under the wheel and it'll walk out by itself. More or less.",
                Yes = "I'll get it moving.", Wait = "Planks, under the wheel. The near one. Pull it out by the horse end. There is no horse.",
                Done = "That's nine boards I'd given up on. Help yourself. In this weather you'll want them.",
                Act = "Wedge planks under the wheel", Note = "Pim's cart is stuck. It wants planks under the wheel.",
                Give = Ware.Billhook, GiveCount = 1, Or = Ware.Planks, OrCount = 2, Coins = 5
            });
            Add(Quest.Wolves, new QuestCard
            {
                Name = "Teeth in the smokehouse", Giver = Person.Keeper, Kind = QuestKind.Clear, Place = PlaceKind.Smokehouse, Count = 3, Only = -1,
                Foe = FoeKind.Hound, Foes = 3,
                Ask = "Trouble with the hams?", Offer = "Three hounds have moved into the smokehouse. That's my winter in there. I'd go myself, but I like having legs.",
                Yes = "I'll clear them out.", Wait = "Three of them. They leap. Everyone who's told me about it has mentioned the leaping.",
                Done = "You smell of ham. It suits you. Honey, for the bites, and I've not forgotten how to say thank you in coins.",
                Act = "", Note = "Three hounds sleep at the smokehouse.",
                Give = Ware.Honey, GiveCount = 2, Or = Ware.Jerkin, OrCount = 1, Coins = 8
            });
            Add(Quest.Spoons, new QuestCard
            {
                Name = "Who takes the spoons", Giver = Person.Keeper, Kind = QuestKind.Riddle, Only = -1,
                Ask = "You're counting spoons.", Offer = "{spoons}",
                Yes = "", Wait = "One of them is lying. Only one. I've been lied to by professionals and I still can't tell.",
                Done = "...Out of that sleeve! Four of them! Well, now you know what that one's word is worth. This is yours.",
                Act = "", Note = "Somebody is stealing Hesper's spoons.", Give = Ware.Rum, GiveCount = 1, Or = Ware.Bandage, OrCount = 2, Coins = 7,
                Learn = Mark.Liar, Answers = new[] { "", "", "" }, Wrong = "I asked. It wasn't. I've had to give away a great deal of soup."
            });
            // Nobody on the island can answer these two. The old stones can,
            // on this island or on one the crew has already died on.
            Add(Quest.Empty, new QuestCard
            {
                Name = "The empty place", Giver = Person.Keeper, Kind = QuestKind.Riddle, Only = -1,
                Ask = "Who is that place laid for?", Offer = "My mother laid it every night, and hers did. Nobody ever told me who it's for. It'll be cut in a stone up there somewhere. If you've read his name, say it.",
                Yes = "", Wait = "", Done = "Aldous. Then he's ours, and he's been standing in the cold all this time. He was afraid of one thing, my mother said: {weak}. Ring this. He'll know it.",
                Act = "", Note = "Hesper lays a place for somebody whose name she has lost.", Give = Ware.Handbell, GiveCount = 1, Or = Ware.Broth, OrCount = 2, Coins = 4,
                Learn = Mark.Weakness, Answers = new[] { "Aldous Lowe.", "Isolde Corrow.", "Captain Rudd." }, Wrong = "No. No, that's nobody. I'd have felt it. Sit down, love, the soup's hot anyway."
            });
            Add(Quest.Nines, new QuestCard
            {
                Name = "The builder's name", Giver = Person.Builder, Kind = QuestKind.Riddle, Only = -1,
                Ask = "Who built the maze?", Offer = "Somebody who counted in nines. I've measured her work for thirty years and I don't know what to call her. It must be written down on something.",
                Yes = "", Wait = "", Done = "Isolde Corrow. Isolde. That's nine letters if you leave out the ones I don't like. Here. I drew her maze. I'd only been waiting for a name to put on it.",
                Act = "", Note = "Pim would like to know who built the maze.", Give = Ware.Chart, GiveCount = 1, Or = Ware.Ladder, OrCount = 1, Coins = 5,
                Answers = new[] { "Isolde Corrow.", "Aldous Lowe.", "The Drowned Warden." }, Wrong = "That's four rings short of a sensible answer. I'll keep looking."
            });
            Add(Quest.Hat, new QuestCard
            {
                Name = "The captain's hat", Giver = Person.Keeper, Kind = QuestKind.Visit, Place = PlaceKind.Gibbet, Count = 1, Only = (sbyte)Theme.Pirates,
                Foe = FoeKind.Rival, Foes = 1,
                Ask = "How do I get past the toll?", Offer = "Captain Rudd lost a hat at cards. It's nailed to the gibbet with a man watching it. Bring it to me and I'll see she gets it back.",
                Yes = "I'll fetch the hat.", Wait = "Black, feathered, ridiculous. It's on the gibbet. So was he, for a while.",
                Done = "She cried. Don't say I said so. There's no toll for you now, and her crew won't lift a hand on the way out.",
                Act = "Pull the hat off its nail", Note = "The captain's hat is nailed to the gibbet.",
                Give = Ware.Cutlass, GiveCount = 1, Or = Ware.Smokepot, OrCount = 2, Learn = Mark.Truce
            });
            Add(Quest.Tideline, new QuestCard
            {
                Name = "What the tide left", Giver = Person.Keeper, Kind = QuestKind.Visit, Place = PlaceKind.Bank, Count = 1, Only = -1,
                Foe = FoeKind.Rat, Foes = 3,
                Ask = "What's that map on the wall?", Offer = "My grandfather's. X marks a sandbank. He never found it, because he'd drawn it upside down. It's by the low ground.",
                Yes = "I'll dig.", Wait = "The sandbank, on the low ground. Dig where the crabs aren't. Or where they are. He was vague.",
                Done = "He was right! He was right the whole time, the old goat. Half's yours. No. More than half.",
                Act = "Dig where the X is", Note = "Hesper's grandfather marked a sandbank on the low ground.",
                Give = Ware.Picks, GiveCount = 1, Or = Ware.Songbird, OrCount = 1, Coins = 9
            });
            Add(Quest.Whispers, new QuestCard
            {
                Name = "The whispering well", Giver = Person.Sedge, Kind = QuestKind.Visit, Place = PlaceKind.Well, Count = 1, Needs = Ware.Rope, Only = -1,
                Ask = "Who were you talking to?", Offer = "The old well. It says the same three words, over and over. Hang a rope down it and listen. My knees won't go.",
                Yes = "I'll listen.", Wait = "Take a rope. It mumbles.",
                Done = "Ah. {runes}. That's the order on the pillars. He used to say it in his sleep, before he was a warden.",
                Act = "Hang a rope down the well and listen", Note = "Mother Sedge says the old well talks.",
                Give = Ware.Songbird, GiveCount = 1, Or = Ware.Salt, OrCount = 2, Learn = Mark.Runes
            });
            Add(Quest.Bees, new QuestCard
            {
                Name = "Tell the bees", Giver = Person.Sedge, Kind = QuestKind.Visit, Place = PlaceKind.Hives, Count = 1, Only = -1,
                Ask = "Why are you wearing black?", Offer = "Their keeper died, and nobody has told the bees. They have to be told, or they leave. Knock, and say it plainly.",
                Yes = "I'll tell them.", Wait = "Knock three times. Say it plainly. They know when you're being clever.",
                Done = "And they stayed. Good. Now I'll tell you something plainly. He cannot bear {weak}. Use it kindly.",
                Act = "Knock, and tell the bees", Note = "Somebody has to tell the bees.",
                Give = Ware.Honey, GiveCount = 2, Or = Ware.Smokepot, OrCount = 1, Learn = Mark.Weakness
            });
            for (int i = 0; i < c.Length; i++)
                if (c[i].Name == null) throw new InvalidOperationException("Unwritten errand " + (Quest)i);
            return c;
        }
    }
}

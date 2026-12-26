using System;

namespace Labyrinth.Contracts
{
    public enum Theme : byte { Plague, Haunted, Overgrown, Pirates, Flooded, Frozen, Ashen, Masked, Count }
    public enum Curse : byte { Leaden, Singing, Burning, Thirsting, Drowning, Jealous, Gathering, Greedy, Count }
    public enum Person : byte { Smith, Healer, Builder, Keeper, Sedge, Peddler, Tobin, Ansel, Quint, Captain, Issa, Corin, Wren, Perrin,
        Una, Halvard, Merrit, Merrow, Dask, Maren, Ibb, Esker, // the maze
        Count }

    // What this run remembers. One bit each, for the whole crew.
    public enum Mark : byte
    {
        None, Weakness, Runes, RedThread, Rumour, FalseRumour,
        MoonwortJob, MoonwortDone, MaulJob, MaulReturned, MaulKept, TobinJob, TobinFound, TobinDone,
        Blessed, RunesOpen, BellsOpen, Hired, Fed, AnselTrusted, AnselExposed, WardenDown,
        SedgeMet, Poem, Tablet1, Tablet2, Tablet3, WroteHome,
        // The island of the second edition. Five errands, each asked for,
        // done and paid. The rest is what the crew has been told or has settled.
        Asked0, Asked1, Asked2, Asked3, Asked4, Ready0, Ready1, Ready2, Ready3, Ready4, Paid0, Paid1, Paid2, Paid3, Paid4,
        Heard0, Heard1, Heard2, TollPaid, TollRun, Unmasked, Offended, IssaHired, CorinHired, WrenHired, Liar, Truce, Parting,
        // The maze of the second edition.
        HalvardFed, DaskPaid, DaskDefied, Threaded, MarenDoubts, WorksHeld,
        Count
    }

    // Something a choice does besides trading goods and remembering.
    public enum Deed : byte { None, Heal, Repair, Sharpen, Hire, Ambush, Meal, Bless,
        Keen, Balance, Silver, Enlist, Wager, Wrong, Farewell,
        Shortcut, Duel, Vow }

    public enum Talk : byte
    {
        None,
        Smith, SmithArms, SmithArmour, SmithMend, SmithPoem, SmithJob, SmithMaul, SmithThanks,
        Healer, HealerJob, HealerThanks, HealerWarn,
        Builder, BuilderRope, BuilderMaze,
        Keeper, KeeperRumour, KeeperTrue, KeeperFalse, KeeperThread, KeeperBram, KeeperBrother, KeeperThanks,
        Sedge, SedgeAsk, SedgeTell, SedgeShop,
        Peddler, PeddlerMore,
        Tobin, TobinThanks, TobinHint,
        Ansel, AnselWay, AnselAsk, AnselCaught,
        Quint, QuintSteel, QuintSmall, QuintTell,
        // The second edition. The plan writes these, and some of the above
        // again, for each run.
        SmithTemper, SmithNeed, HealerShelf, HealerNeed, BuilderShelf, BuilderNeed, KeeperNeed, SedgeNeed,
        Heard0, Heard1, Heard2,
        Captain, CaptainThreat, CaptainPaid,
        Issa, IssaWant, IssaSelf, IssaWhy, Corin, CorinWant, CorinSelf, CorinWhy, Wren, WrenWant, WrenSelf, WrenWhy, Perrin,
        Ask0, Ask1, Ask2, Ask3, Ask4, Wait0, Wait1, Wait2, Wait3, Wait4, Done0, Done1, Done2, Done3, Done4,
        Fail0, Fail1, Fail2, Fail3, Fail4,
        MaskRight, MaskWrong, ShutOut, Friend,
        // The maze.
        Una, UnaLive, Halvard, HalvardThanks, HalvardTell, Merrit, MerritRule, MerritDoor, MerritFear,
        Merrow, MerrowRule, MerrowDoor, MerrowFear, Dask, DaskDeal, DaskThreat, DaskFight,
        Maren, MarenThread, MarenDoubt, Ibb, IbbRead, IbbPillars, IbbWake, Esker, EskerHold, EskerWhy, QuintOut,
        Count
    }

    public struct Choice
    {
        public string Text;
        public Talk Next;
        public byte Cost;
        public Ware Take;
        public Ware Give;
        public byte Count;
        public byte Coins;         // paid to the crew
        public Mark Need, Bar, Set;
        public Deed Deed;
    }

    public readonly struct Page
    {
        public readonly Person Who;
        public readonly string Line;
        public readonly Choice[] Choices;
        public Page(Person who, string line, params Choice[] choices) { Who = who; Line = line; Choices = choices; }
    }

    // People and their words. To add a person, a job or a twist, add pages.
    // Braces are filled in from this run's plan. At most four choices show.
    public static partial class RunStory
    {
        // Voice contacts already carry the source in a byte. Named people
        // follow the two guardians and keep the same identity on the road.
        const int FirstVoice = Guardians.Orro + 1;
        public const int FirstRival = FirstVoice + (int)Person.Count;
        public static int VoiceSource(Person who) => who < Person.Count ? FirstVoice + (int)who : -1;
        public static Person VoiceOwner(int source) =>
            (uint)(source - FirstVoice) < (uint)Person.Count ? (Person)(source - FirstVoice) : Person.Count;

        public static readonly string[] Names =
        {
            "Marrow Tain, smith", "Odile Fenn, healer", "Pim Corrow, builder", "Hesper Lowe, the Slack Tide",
            "Mother Sedge", "Quill, peddler", "Tobin Lowe", "Brother Ansel", "Quint, also a peddler",
            "Captain Nance Rudd", "Issa Vane, sellsword", "Corin Hale, guide", "Wren Ashby, lamplighter", "Perrin, aged seven",
            "Una Reed, gardener", "Halvard Pike, surveyor", "Merrit", "Merrow", "Dask Orrin, treasure hunter",
            "Sister Maren", "Ibb, under-librarian", "Esker Vann, clockmender"
        };

        internal static Choice Bye(string text = "That's all.") => new Choice { Text = text };
        internal static Choice Go(string text, Talk next, Mark need = Mark.None, Mark bar = Mark.None, Mark set = Mark.None) =>
            new Choice { Text = text, Next = next, Need = need, Bar = bar, Set = set };
        internal static Choice Buy(Ware good, byte cost, Talk back, byte count = 1) =>
            new Choice { Text = "Buy " + Wares.Card(good).Name, Cost = cost, Give = good, Count = count, Next = back };

        static readonly Page[] pages = Write();
        internal static Page Read(Talk talk) => pages[(int)talk];

        static Page[] Write()
        {
            var p = new Page[(int)Talk.Count];

            p[(int)Talk.Smith] = new Page(Person.Smith, "Steel is honest. Verse, less so. What do you need?",
                Go("Weapons", Talk.SmithArms), Go("Armour", Talk.SmithArmour), Go("Mend or sharpen", Talk.SmithMend),
                Go("You look worried.", Talk.SmithJob));
            p[(int)Talk.SmithArms] = new Page(Person.Smith, "Spear for reach. Axe for crowds. Maul for anything made of stone.",
                Buy(Ware.Spear, 8, Talk.SmithArms), Buy(Ware.Axe, 9, Talk.SmithArms), Buy(Ware.Maul, 10, Talk.SmithArms),
                Go("Back", Talk.Smith));
            p[(int)Talk.SmithArmour] = new Page(Person.Smith, "Leather creaks. Rings jingle. Being dead is very quiet.",
                Buy(Ware.Jerkin, 7, Talk.SmithArmour), Buy(Ware.Mail, 14, Talk.SmithArmour), Go("Back", Talk.Smith));
            p[(int)Talk.SmithMend] = new Page(Person.Smith, "Hand it here. Mind the pointed end. Both ends, on that one.",
                new Choice { Text = "Mend what I carry", Cost = 3, Deed = Deed.Repair, Next = Talk.SmithMend },
                new Choice { Text = "Put a real edge on it", Cost = 6, Deed = Deed.Sharpen, Next = Talk.SmithMend },
                Go("Is that a poem on the anvil?", Talk.SmithPoem, bar: Mark.Poem, set: Mark.Poem), Go("Back", Talk.Smith));
            p[(int)Talk.SmithPoem] = new Page(Person.Smith,
                "\u201cO hammer, thou art like a hammer.\u201d ...You're kind. Nobody has ever let me finish. Take this.",
                new Choice { Text = "It's very direct.", Give = Ware.Firepot, Count = 1, Next = Talk.Smith });
            p[(int)Talk.SmithJob] = new Page(Person.Smith,
                "My apprentice took my best maul head to the hollow tree and never came back. Look for smoke that isn't there.",
                new Choice { Text = "I found it. Here.", Take = Ware.Hammerhead, Need = Mark.MaulJob, Bar = Mark.MaulReturned,
                             Set = Mark.MaulReturned, Give = Ware.Jerkin, Count = 1, Deed = Deed.Repair, Next = Talk.SmithThanks },
                Go("I'll look for them.", Talk.None, bar: Mark.MaulJob, set: Mark.MaulJob),
                new Choice { Text = "Haft it for me instead.", Take = Ware.Hammerhead, Bar = Mark.MaulReturned, Set = Mark.MaulReturned,
                             Give = Ware.Maul, Count = 1, Deed = Deed.Sharpen, Next = Talk.SmithMaul },
                Go("Back", Talk.Smith));
            p[(int)Talk.SmithMaul] = new Page(Person.Smith,
                "You'd carry it in there? ...Then break something for both of them. No charge.", Bye("I will."));
            p[(int)Talk.SmithThanks] = new Page(Person.Smith,
                "So that's that. I'd write something, but it would only rhyme. Take the jerkin. It was cut for them.", Bye("I'm sorry."));

            p[(int)Talk.Healer] = new Page(Person.Healer, "Sit. Don't bleed on the good stool. I faint, so be quick.",
                Buy(Ware.Bandage, 3, Talk.Healer), Buy(Ware.Tonic, 3, Talk.Healer),
                new Choice { Text = "Patch me up properly", Cost = 4, Deed = Deed.Heal, Next = Talk.Healer },
                Go("Anything you need?", Talk.HealerJob));
            p[(int)Talk.HealerJob] = new Page(Person.Healer,
                "Moonwort. It grows at the old shrine in the trees. Bring me a sprig and I'll make it worth the walk.",
                new Choice { Text = "Here's your moonwort.", Take = Ware.Moonwort, Bar = Mark.MoonwortDone, Set = Mark.MoonwortDone,
                             Give = Ware.Tonic, Count = 2, Next = Talk.HealerThanks },
                Go("I'll find some.", Talk.None, bar: Mark.MoonwortJob, set: Mark.MoonwortJob),
                Go("What kills people in there?", Talk.HealerWarn), Go("Back", Talk.Healer));
            p[(int)Talk.HealerThanks] = new Page(Person.Healer,
                "Lovely. Two tonics. And a fact: {boss-past} It still flinches from {weak}.",
                new Choice { Text = "That helps.", Set = Mark.Weakness });
            p[(int)Talk.HealerWarn] = new Page(Person.Healer,
                "Mostly, not leaving. If it growls, dodge late, not early. If it is stone, don't blink.", Go("Back", Talk.Healer));

            p[(int)Talk.Builder] = new Page(Person.Builder, "Nine paces from my door to yours. I counted. What are we building?",
                Buy(Ware.Rope, 4, Talk.Builder), Buy(Ware.Firepot, 4, Talk.Builder), Buy(Ware.Flask, 2, Talk.Builder),
                Go("Ever been inside?", Talk.BuilderMaze));
            p[(int)Talk.BuilderMaze] = new Page(Person.Builder,
                "Gods, no. But I've measured it. Two rings. Look for iron staples in the wall: that's where a rope will hold.",
                Go("What holds the inner gate?", Talk.BuilderRope), Go("Back", Talk.Builder));
            p[(int)Talk.BuilderRope] = new Page(Person.Builder,
                "One pair of boots lifts it waist high. Try two, or push the sledge onto the pan and stand with it. When it catches, a shorter way home opens.",
                Go("Back", Talk.Builder));

            p[(int)Talk.Keeper] = new Page(Person.Keeper, "Welcome to the Slack Tide. Heroes drink on credit. Survivors pay it.",
                new Choice { Text = "Hot supper", Cost = 2, Deed = Deed.Meal, Next = Talk.Keeper },
                new Choice { Text = "What do people say?", Cost = 1, Next = Talk.KeeperRumour },
                Go("I could use a strong back.", Talk.KeeperBram, bar: Mark.Hired),
                Go("Who's the empty chair for?", Talk.KeeperBrother, bar: Mark.TobinDone));
            p[(int)Talk.KeeperRumour] = new Page(Person.Keeper, "People say all sorts. Some of them even mean it.",
                Go("About the thing at the centre?", Talk.KeeperTrue, bar: Mark.Rumour, set: Mark.Rumour),
                Go("Another version of that?", Talk.KeeperFalse, need: Mark.Rumour, bar: Mark.FalseRumour, set: Mark.FalseRumour),
                Go("About people in the maze?", Talk.KeeperThread, bar: Mark.RedThread, set: Mark.RedThread),
                Go("Back", Talk.Keeper));
            p[(int)Talk.KeeperTrue] = new Page(Person.Keeper,
                "{tales} One of them has really been inside.",
                Go("Which one?", Talk.KeeperFalse), Go("Back", Talk.Keeper));
            p[(int)Talk.KeeperFalse] = new Page(Person.Keeper,
                "One pays in coins gone green from old water. The other pays in promises. I know whose word I'd carry in there.",
                Go("Back", Talk.Keeper));
            p[(int)Talk.KeeperThread] = new Page(Person.Keeper,
                "Some folk went in and now they serve it. Red thread at the wrist. They're ever so helpful.",
                Go("Back", Talk.Keeper));
            p[(int)Talk.KeeperBram] = new Page(Person.Keeper,
                "Bram there carries barrels for me. He'll carry you, if it comes to that. Once. Eleven coins, and bring him back.",
                new Choice { Text = "Hire Bram", Cost = 11, Bar = Mark.Hired, Set = Mark.Hired, Deed = Deed.Hire },
                Go("Back", Talk.Keeper));
            p[(int)Talk.KeeperBrother] = new Page(Person.Keeper,
                "My brother Tobin. Went in to draw a map. He's got a terrible sense of direction. I should have said.",
                new Choice { Text = "I found him. He's alive.", Need = Mark.TobinFound, Bar = Mark.TobinDone, Set = Mark.TobinDone,
                             Next = Talk.KeeperThanks },
                Go("I'll keep an eye out.", Talk.None, bar: Mark.TobinJob, set: Mark.TobinJob), Go("Back", Talk.Keeper));
            p[(int)Talk.KeeperThanks] = new Page(Person.Keeper,
                "...Sit down. Everything on this shelf is yours. I'm going to shout at him for a week.",
                new Choice { Text = "Take the bandages.", Give = Ware.Bandage, Count = 3 },
                new Choice { Text = "Take the firepots.", Give = Ware.Firepot, Count = 3 });

            p[(int)Talk.Sedge] = new Page(Person.Sedge, "You're loud. Good. Quiet ones come here to steal the spoons.",
                Go("What's at the centre?", Talk.SedgeAsk), Go("Do you sell anything?", Talk.SedgeShop), Bye("Just passing."));
            p[(int)Talk.SedgeAsk] = new Page(Person.Sedge,
                "{boss-tale}",
                new Choice { Text = "How do I stop that?", Cost = 4, Set = Mark.Weakness, Next = Talk.SedgeTell },
                Go("Back", Talk.Sedge));
            p[(int)Talk.SedgeTell] = new Page(Person.Sedge,
                "{boss-cure}",
                Go("Back", Talk.Sedge));
            p[(int)Talk.SedgeShop] = new Page(Person.Sedge, "Everything has a use. Most of it isn't the use you think.",
                Buy(Ware.Salt, 3, Talk.SedgeShop), Buy(Ware.Handbell, 5, Talk.SedgeShop), Buy(Ware.Bread, 1, Talk.SedgeShop),
                Go("Back", Talk.Sedge));

            p[(int)Talk.Peddler] = new Page(Person.Peddler, "Finest prices in the whole maze! I checked. I'm the only one.",
                Buy(Ware.Bandage, 5, Talk.Peddler), Buy(Ware.Flask, 4, Talk.Peddler), Go("What else?", Talk.PeddlerMore), Bye());
            p[(int)Talk.PeddlerMore] = new Page(Person.Peddler, "Slightly used. The last owner was only slightly dead.",
                Buy(Ware.Firepot, 6, Talk.PeddlerMore), Buy(Ware.Rope, 6, Talk.PeddlerMore), Buy(Ware.Tonic, 5, Talk.PeddlerMore),
                Go("Back", Talk.Peddler));

            p[(int)Talk.Tobin] = new Page(Person.Tobin, "Is that a face? A real one? I've been drawing the same corner for days.",
                new Choice { Text = "Here, let me bind that leg.", Take = Ware.Bandage, Bar = Mark.TobinFound, Set = Mark.TobinFound,
                             Next = Talk.TobinThanks },
                Go("What did you find?", Talk.TobinHint, need: Mark.TobinFound), Bye("Wait here."));
            p[(int)Talk.TobinThanks] = new Page(Person.Tobin,
                "Tell Hesper I was right about the inner ring. Three pillars, and the order is {runes}. I drew it. Look!",
                new Choice { Text = "It's a good drawing.", Set = Mark.Runes });
            p[(int)Talk.TobinHint] = new Page(Person.Tobin,
                "Pillars: {runes}. And don't trust the helpful one. Nobody down here is helpful.", Bye("Thank you."));

            p[(int)Talk.Ansel] = new Page(Person.Ansel,
                "Peace, traveller. You look lost. I know every turn of this place. A red thread at my wrist, to find my way.",
                Go("Show me the way.", Talk.AnselWay, bar: Mark.AnselTrusted, set: Mark.AnselTrusted),
                Go("Why the red thread?", Talk.AnselAsk),
                Go("You serve the Warden.", Talk.AnselCaught, need: Mark.RedThread, bar: Mark.AnselExposed, set: Mark.AnselExposed),
                Bye("No, thank you."));
            p[(int)Talk.AnselWay] = new Page(Person.Ansel, "Here, in the light. The keeper said I'd know a thief by the eyes.",
                new Choice { Text = "Put the sling down, Ansel.", Deed = Deed.Ambush });
            p[(int)Talk.AnselAsk] = new Page(Person.Ansel, "An old custom. Everyone who stays wears one. You will too, I think.",
                Go("Back", Talk.Ansel));
            p[(int)Talk.AnselCaught] = new Page(Person.Ansel,
                "...The keeper talks too much. Take what's in my satchel and say you never saw me. He listens at the walls.",
                new Choice { Text = "Take the satchel and go.", Give = Ware.Firepot, Count = 2 });

            p[(int)Talk.Quint] = new Page(Person.Quint, "You met my brother Quill? He cheats people. I charge more, because I'm honest.",
                Buy(Ware.Mail, 22, Talk.Quint), Go("Show me steel", Talk.QuintSteel), Go("Smaller things", Talk.QuintSmall),
                new Choice { Text = "What's behind the last gate?", Cost = 12, Bar = Mark.Weakness, Set = Mark.Weakness, Next = Talk.QuintTell });
            p[(int)Talk.QuintSteel] = new Page(Person.Quint, "One owner each. They'd have wanted you to have them. I asked. They didn't say no.",
                Buy(Ware.Spear, 12, Talk.QuintSteel), Buy(Ware.Axe, 14, Talk.QuintSteel),
                new Choice { Text = "Put an edge on mine", Cost = 10, Deed = Deed.Sharpen, Next = Talk.QuintSteel }, Go("Back", Talk.Quint));
            p[(int)Talk.QuintSmall] = new Page(Person.Quint, "Everything has been washed. Most of it by the sea.",
                Buy(Ware.Bandage, 6, Talk.QuintSmall), Buy(Ware.Firepot, 7, Talk.QuintSmall), Buy(Ware.Salt, 6, Talk.QuintSmall),
                Go("Back", Talk.Quint));
            p[(int)Talk.QuintTell] = new Page(Person.Quint,
                "{boss-seen} I sold a man {weak} once and he came back out, so there's that. No refunds on the others.",
                Go("Back", Talk.Quint));
            WriteMaze(p);
            for (int i = 1; i < (int)Talk.SmithTemper; i++)
                if (p[i].Line == null) throw new InvalidOperationException("Unwritten page " + (Talk)i);
            return p;
        }

        // The order in which an instruction reaches the crew. A sign on a
        // stone sets a mark, so a clue that was read is also remembered.
        public static readonly (string Title, string Text, Mark Set)[] Stones =
        {
            ("Harbour board", "THE MAZE GATE SHUTS AT NIGHTFALL AND OPENS AT DAWN. The island grows worse each day. So does the maze.", Mark.None),
            ("Shrine mural", "Three pillars, painted in order: {runes}.", Mark.Runes),
            ("Heart mural", "{boss-mural}", Mark.Weakness),
            ("First tablet", "WE ASKED HIM TO HOLD THE GATE UNTIL THE TIDE TURNED. The rest is worn away.", Mark.Tablet1),
            ("Second tablet", "THE WALLS WERE BUILT TO KEEP THE SEA OUT. A later hand has added: and him in.", Mark.Tablet2),
            ("Third tablet", "WHOEVER LIFTS THE GLASS LIFTS THE PROMISE. IT WILL WANT KEEPING.", Mark.Tablet3),
        };

        public static readonly (string Name, string Text)[] Themes =
        {
            ("Plague-struck", "Bites and claws carry fever. Keep a tonic."),
            ("Haunted", "Moths crowd the dark. Lantern oil burns faster."),
            ("Overgrown", "Brambles have the run of the place. Fire is your friend."),
        };

        public static readonly (string Name, string Text)[] Curses =
        {
            ("The Leaden Tideglass", "It is heavier than it looks. You cannot run with it."),
            ("The Singing Tideglass", "It hums. Everything in the maze can hear it."),
            ("The Burning Tideglass", "It shines. It lights your way, and shows you to all of them."),
            ("The Thirsting Tideglass", "It drinks from whoever holds it. Pass it on, or put it down."),
            ("The Drowning Tideglass", "Flames drown near it. No lantern, no fire pot, no warm hearth."),
            ("The Jealous Tideglass", "It screams when you let go of it. Everything comes to look."),
            ("The Gathering Tideglass", "It grows heavier while you hold it. Set it down a moment and it forgets."),
            ("The Greedy Tideglass", "It eats what is in your pockets, one thing at a time. Then it starts on you."),
        };

        public static readonly string[] Symbols = { "wave", "crown", "eye", "flame" };
        public static readonly Ware[] Weaknesses = { Ware.Firepot, Ware.Salt, Ware.Handbell };
        static readonly string[] weakness = { "fire", "grave salt", "a ringing bell" };

        public static string Fill(string text, RunPlan plan)
        {
            if (text.IndexOf('{') < 0) return text;
            text = FillMaze(text, plan);
            text = FoeStory.Fill(text, plan);
            const string green = "One paid me in wet, green coins and said the thing hates {good}. ";
            const string mother = "One swore on his mother's life that it hates {bad}. ";
            return text.Replace("{weak}", weakness[plan.Weakness])
                .Replace("{runes}", $"{Symbols[plan.Rune(0)]}, {Symbols[plan.Rune(1)]}, {Symbols[plan.Rune(2)]}")
                .Replace("{tales}", plan.TrueFirst ? green + mother : mother + green)
                .Replace("{good}", weakness[plan.Weakness]).Replace("{bad}", weakness[plan.Decoy]);
        }
    }
}

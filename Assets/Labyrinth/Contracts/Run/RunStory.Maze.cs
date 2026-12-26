using System;

namespace Labyrinth.Contracts
{
    // Everybody who lives in the maze, or cannot leave it, and what is cut
    // into its stones.
    public static partial class RunStory
    {
        // Stones found inside the maze follow the ones of the island. Any
        // number from here up is read from this list.
        public const int MazeStones = 200;

        static readonly (string Title, string Text, Mark Set)[] mazeStones =
        {
            ("A stone by the great pillar", "Go round me as the shadow never goes, against the sun, and go round twice. I painted a door for you.", Mark.None),
            ("A stone by the great pillar", "Go round me as the shadow never goes, against the sun, and go round three times. I painted a door for you.", Mark.None),
            ("A stone by the great pillar", "Go round me with the sun, the way a clock was taught to go, and go round twice. I painted a door for you.", Mark.None),
            ("A stone by the great pillar", "Go round me with the sun, the way a clock was taught to go, and go round three times. I painted a door for you.", Mark.None),
        };

        public static (string Title, string Text, Mark Set) Stone(int arg) => arg >= MazeStones ? mazeStones[arg - MazeStones] : Stones[arg];

        // The page somebody in the maze opens with, or None for the others.
        public static Talk MazeFirst(Person who) => who switch
        {
            Person.Una => Talk.Una, Person.Halvard => Talk.Halvard, Person.Merrit => Talk.Merrit, Person.Merrow => Talk.Merrow,
            Person.Dask => Talk.Dask, Person.Maren => Talk.Maren, Person.Ibb => Talk.Ibb, Person.Esker => Talk.Esker, _ => Talk.None
        };

        static void WriteMaze(Page[] p)
        {
            // Trade, at the price of being somewhere nobody else will go.
            p[(int)Talk.Una] = new Page(Person.Una, "Mind the lettuces. They are the only things in here I trust.",
                new Choice { Text = "Sit down and eat with them", Cost = 4, Deed = Deed.Meal, Next = Talk.Una }, Buy(Ware.Flask, 4, Talk.Una),
                new Choice { Text = "Trade moonwort for lamp oil", Take = Ware.Moonwort, Give = Ware.Flask, Count = 3, Next = Talk.Una },
                Go("How do you live in here?", Talk.UnaLive));
            p[(int)Talk.UnaLive] = new Page(Person.Una,
                "By not being interesting. Carry a light and you are interesting. Run, and you are supper. The walls? Oh, they come and go.",
                Go("Back", Talk.Una));

            // Trapped, and worth feeding.
            p[(int)Talk.Halvard] = new Page(Person.Halvard,
                "Nine days. I ate the lunch, then the map. If that is bread, I will tell you anything. If it isn't, I'll make something up.",
                new Choice { Text = "Give them the bread.", Take = Ware.Bread, Bar = Mark.HalvardFed, Set = Mark.HalvardFed,
                             Deed = Deed.Shortcut, Next = Talk.HalvardThanks },
                Go("What was on the map?", Talk.HalvardTell), Bye("Wait here."));
            p[(int)Talk.HalvardThanks] = new Page(Person.Halvard,
                "It was only ever hunger holding me down. I'll go on ahead. There's a ladder up on one of the walls, and I'll have it down for you.",
                Bye("Mind how you go."));
            p[(int)Talk.HalvardTell] = new Page(Person.Halvard,
                "This is {h.here}, that much I'm sure of. Ladders lie along the tops of the walls. They only let down from the far side. Tasted of ink.",
                Go("Back", Talk.Halvard));

            // Two sisters. One of them cannot help it.
            p[(int)Talk.Merrit] = new Page(Person.Merrit,
                "I'm Merrit, and this is {m.here}. One of us two always lies. My sister Merrow will tell you it's me.",
                Go("What should I mind here?", Talk.MerritRule), Go("Is there a painted door?", Talk.MerritDoor),
                Go("What does he fear?", Talk.MerritFear), Bye());
            p[(int)Talk.MerritRule] = new Page(Person.Merrit, "{m.rule} Everybody knows that.", Go("Back", Talk.Merrit));
            p[(int)Talk.MerritDoor] = new Page(Person.Merrit, "{m.door}", Go("Back", Talk.Merrit));
            p[(int)Talk.MerritFear] = new Page(Person.Merrit, "He can't abide {m.fear}. I have seen him flinch.", Go("Back", Talk.Merrit));
            p[(int)Talk.Merrow] = new Page(Person.Merrow,
                "You've met Merrit? Then you have heard it wrong already. I'm Merrow, and you are standing in {w.here}.",
                Go("What should I mind here?", Talk.MerrowRule), Go("Is there a painted door?", Talk.MerrowDoor),
                Go("What does he fear?", Talk.MerrowFear), Bye());
            p[(int)Talk.MerrowRule] = new Page(Person.Merrow, "{w.rule} I'd stake my sister on it.", Go("Back", Talk.Merrow));
            p[(int)Talk.MerrowDoor] = new Page(Person.Merrow, "{w.door}", Go("Back", Talk.Merrow));
            p[(int)Talk.MerrowFear] = new Page(Person.Merrow, "Bring him {w.fear} and he'll stand like a post. Ask anybody but her.", Go("Back", Talk.Merrow));

            // A rival. Settle it now, or meet again on the way out.
            p[(int)Talk.Dask] = new Page(Person.Dask,
                "So you came for it too. I've been in here longer, and I have the better coat. Let's not be stupid about this.",
                new Choice { Text = "Ten coins, and you help us out.", Cost = 10, Bar = Mark.DaskPaid, Set = Mark.DaskPaid, Next = Talk.DaskDeal },
                Go("And if I say no?", Talk.DaskThreat, bar: Mark.DaskPaid),
                new Choice { Text = "Let's settle it here.", Bar = Mark.DaskPaid, Set = Mark.DaskDefied, Deed = Deed.Duel, Next = Talk.DaskFight },
                Bye("I'll think about it."));
            p[(int)Talk.DaskDeal] = new Page(Person.Dask,
                "Done. When it all goes wrong, one of the ladders will be down for you. My friends would have charged more.", Bye("See that it is."));
            p[(int)Talk.DaskThreat] = new Page(Person.Dask,
                "Then you find your own way out. You can buy a great deal for ten coins. Time, for instance.",
                Go("Back", Talk.Dask));
            p[(int)Talk.DaskFight] = new Page(Person.Dask, "Honestly? Here? ...Fine. Mind the coat.", Bye("Mind yours."));

            // A kindness that is not one.
            p[(int)Talk.Maren] = new Page(Person.Maren, "You're bleeding on a saint. Never mind. They used to love company.",
                Go("Why the red thread?", Talk.MarenThread, bar: Mark.Threaded),
                Go("\u201cTo keep the sea out, and him in.\u201d", Talk.MarenDoubt, need: Mark.Tablet2, bar: Mark.MarenDoubts, set: Mark.MarenDoubts),
                Bye("Sorry."));
            p[(int)Talk.MarenThread] = new Page(Person.Maren,
                "It costs a little blood. Show the thread and my sisters will let you pass. Let one see the glass in your hands and she'll know what your promise was worth.",
                new Choice { Text = "Tie it on.", Bar = Mark.Threaded, Set = Mark.Threaded, Deed = Deed.Vow },
                Go("Back", Talk.Maren));
            p[(int)Talk.MarenDoubt] = new Page(Person.Maren,
                "...That isn't the verse we sing. Who cut that? I need to go and read it for myself. Take this. I shan't be fetching anybody.",
                new Choice { Text = "Take the grave salt.", Give = Ware.Salt, Count = 2 });

            // Knowledge, paid for in light.
            p[(int)Talk.Ibb] = new Page(Person.Ibb, "Sh. Whisper. Quieter. Lovely. We lend to anybody who brings their own oil.",
                new Choice { Text = "Oil, for a book about him.", Take = Ware.Flask, Bar = Mark.Weakness, Set = Mark.Weakness, Next = Talk.IbbRead },
                new Choice { Text = "Oil, for one about pillars.", Take = Ware.Flask, Bar = Mark.Runes, Set = Mark.Runes, Next = Talk.IbbPillars },
                new Choice { Text = "Could you bind this wound?", Cost = 8, Deed = Deed.Heal, Next = Talk.Ibb },
                Go("What if the books wake?", Talk.IbbWake));
            p[(int)Talk.IbbRead] = new Page(Person.Ibb,
                "Shelf nine, under Promises. \u201cHe could be reached by {weak}, and by nothing else.\u201d Somebody has cried on this page.",
                Go("Back", Talk.Ibb));
            p[(int)Talk.IbbPillars] = new Page(Person.Ibb, "\u201c{runes}, in that order.\u201d And a very small drawing of a duck.",
                Go("Back", Talk.Ibb));
            p[(int)Talk.IbbWake] = new Page(Person.Ibb, "Stand still and look like furniture. I have managed it for years.", Go("Back", Talk.Ibb));

            p[(int)Talk.Esker] = new Page(Person.Esker,
                "Hold this. Don't turn it. ...You turned it. That's all right, it was wrong anyway.",
                new Choice { Text = "Can you stop the blades?", Cost = 12, Bar = Mark.WorksHeld, Set = Mark.WorksHeld, Next = Talk.EskerHold },
                Go("What is all this for?", Talk.EskerWhy), Bye());
            p[(int)Talk.EskerHold] = new Page(Person.Esker,
                "There. A spanner in it. Axes and hands alike. It will hold, waking or not. It's the one thing in here I ever did properly.",
                Bye("Thank you."));
            p[(int)Talk.EskerWhy] = new Page(Person.Esker,
                "He promised to hold the gate until the tide turned. Somebody had to tell him how long that was. It has been a while.",
                Go("Back", Talk.Esker));

            // Getting out is the dear part, and the purse is no use after.
            p[(int)Talk.QuintOut] = new Page(Person.Quint, "Everybody buys for the way in. Look at that shelf. Look at this one. Which has dust on it?",
                Buy(Ware.Charm, 18, Talk.QuintOut), Buy(Ware.Mail, 22, Talk.QuintOut),
                new Choice { Text = "Mend what I carry", Cost = 8, Deed = Deed.Repair, Next = Talk.QuintOut }, Go("Back", Talk.Quint));
        }

        // What the stall by the last gate offers a crew of the second edition.
        internal static readonly Page Stall = new Page(Person.Quint, "You met my brother Quill? He cheats people. I charge more, because I'm honest.",
            Go("Show me steel", Talk.QuintSteel), Go("Something for the way out", Talk.QuintOut), Go("Smaller things", Talk.QuintSmall),
            new Choice { Text = "What's behind the last gate?", Cost = 12, Bar = Mark.Weakness, Set = Mark.Weakness, Next = Talk.QuintTell });

        // What the sister who lies has to say about where she is sitting.
        static readonly string[] wrong =
        {
            "", "The roots are slow. Run, and they miss you.", "Walk in while the bells are open. The air is sweetest then.",
            "Stand close in under a chimney. It's the safest spot there is.", "Keep in under the windows. They can't see you there.",
            "Stop between the axes and count them.", "If it roars, lie down flat. It passes over.", "If the books rise, run for it.",
            "Rest by a tomb whenever you're tired. They like the company.", "Walk against the hand. It gives way.", ""
        };

        static string FillMaze(string text, RunPlan plan)
        {
            if (text.IndexOf('.') < 0 || text.IndexOf('{') < 0) return text;
            if (text.Contains("{h.here}")) text = text.Replace("{h.here}", Here(plan, Person.Halvard, true));
            foreach (var (key, who, honest) in new[] { ("m", Person.Merrit, plan.MerritHonest), ("w", Person.Merrow, !plan.MerritHonest) })
            {
                if (!text.Contains("{" + key + ".")) continue;
                var area = plan.Home(who);
                int laps = honest ? plan.Laps : -plan.Laps;
                string door = laps == 0 ? "Not this time. Somebody has washed it off." :
                    $"In the court with the great pillar. Go round it {(laps > 0 ? "with" : "against")} the sun, {(Math.Abs(laps) == 2 ? "twice" : "three times")}, and the paint is a door.";
                text = text.Replace("{" + key + ".here}", Here(plan, who, honest))
                    .Replace("{" + key + ".rule}", honest ? MazeAreas.Card(area).Rule : wrong[(int)area])
                    .Replace("{" + key + ".door}", door)
                    .Replace("{" + key + ".fear}", honest ? "{good}" : "{bad}");
            }
            return text;
        }

        // Where somebody sits, or some other part of the maze that is not it.
        static string Here(RunPlan plan, Person who, bool honest)
        {
            var kind = plan.Home(who);
            if (!honest)
                for (int i = 1; i < (int)AreaKind.Heart; i++)
                {
                    var other = (AreaKind)(1 + ((int)kind - 1 + i) % ((int)AreaKind.Heart - 1));
                    if (MazeAreas.Card(other).Ring == MazeAreas.Card(kind).Ring) { kind = other; break; }
                }
            string name = MazeAreas.Card(kind).Name;
            return name.StartsWith("The ", StringComparison.Ordinal) ? "the " + name.Substring(4) : name;
        }
    }
}

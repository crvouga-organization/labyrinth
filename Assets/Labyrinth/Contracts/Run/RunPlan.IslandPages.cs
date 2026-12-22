using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // What people say in this run. The shelves follow the island, the errands
    // follow the plan, and one of the three by the inn is not to be believed.
    public sealed partial class RunPlan
    {
        Page[] book;

        public Page Read(Talk talk)
        {
            var page = book?[(int)talk] ?? default;
            return page.Line != null ? page : RunStory.Read(talk);
        }

        static readonly string[] MateNames = { "Issa", "Corin", "Wren" };
        public string LiarName => MateNames[(int)FalseMate - (int)MateKind.Issa];

        // Plenty sells for less. What is scarce costs twice as much.
        Choice Sell(Ware good, Talk back, byte count = 1)
        {
            int price = Wares.Card(good).Price;
            if (good == Card.Plenty || good == Card.Also) price = Math.Max(1, (price * 2 + 1) / 3);
            else if (good == Card.Scarce) price *= 2;
            return RunStory.Buy(good, (byte)price, back, count);
        }

        static Mark Of(Mark first, int i) => first + (byte)i;
        static Talk Of(Talk first, int i) => first + (byte)i;

        void WriteBook(Dice dice)
        {
            book = new Page[(int)Talk.Count];
            var go = (Func<string, Talk, Choice>)((text, next) => RunStory.Go(text, next));
            void Say(Talk talk, Person who, string line, params Choice[] choices) => book[(int)talk] = new Page(who, line, choices);
            string Voice(Person who, string plain, string masked, string wrong) => !Card.Masked ? plain : who == Impostor ? wrong : masked;

            // Arms: three of five, and always something that cuts where brambles grow.
            var arms = new List<Ware> { Ware.Spear, Ware.Axe, Ware.Maul, Ware.Cutlass, Ware.Billhook };
            dice.Shuffle(arms);
            if (arms.IndexOf(Ware.Axe) > 2) { arms.Remove(Ware.Axe); arms.Insert(dice.Below(3), Ware.Axe); }
            var coats = new List<Ware> { Ware.Jerkin, Ware.Mail, Card.Cold ? Ware.Cloak : Theme == Theme.Plague ? Ware.Herbmask : Ware.Buckler };

            Say(Talk.Smith, Person.Smith, Voice(Person.Smith, "Steel is honest. Verse, less so. What do you need?",
                    "Come in, come in, and mind the tin. Is it steel you lack, or the nerve to go back?", "Welcome. What do you need?"),
                go("Weapons", Talk.SmithArms), go("Armour", Talk.SmithArmour), go("Work on what I carry", Talk.SmithMend),
                go("Anything troubling you?", Talk.SmithNeed));
            Say(Talk.SmithArms, Person.Smith, "Every one of them has been tested on a door. Mine. You'll see I have a curtain now.",
                Sell(arms[0], Talk.SmithArms), Sell(arms[1], Talk.SmithArms), Sell(arms[2], Talk.SmithArms), go("Back", Talk.Smith));
            Say(Talk.SmithArmour, Person.Smith, "One coat each. If you find a better one, leave this where somebody will need it.",
                Sell(coats[0], Talk.SmithArmour), Sell(coats[1], Talk.SmithArmour), Sell(coats[2], Talk.SmithArmour), go("Back", Talk.Smith));
            Say(Talk.SmithMend, Person.Smith, "Hand it here. Mind the pointed end. Both ends, on that one.",
                new Choice { Text = "Mend what I carry", Cost = 3, Deed = Deed.Repair, Next = Talk.SmithMend },
                go("Put a temper on it", Talk.SmithTemper),
                RunStory.Go("Is that a poem on the anvil?", Talk.SmithPoem, bar: Mark.Poem, set: Mark.Poem), go("Back", Talk.Smith));
            Say(Talk.SmithTemper, Person.Smith, "Keen cuts deeper. Balanced is quicker back. Silver is for whatever ought to be dead. It holds one, not three.",
                new Choice { Text = "Keen", Cost = 6, Deed = Deed.Keen, Next = Talk.SmithMend },
                new Choice { Text = "Balanced", Cost = 6, Deed = Deed.Balance, Next = Talk.SmithMend },
                new Choice { Text = "Silvered", Cost = 8, Deed = Deed.Silver, Next = Talk.SmithMend }, go("Back", Talk.SmithMend));
            Need(Talk.SmithNeed, Person.Smith, "Me? No. Well. Sit on something that isn't hot.", go("You look worried.", Talk.SmithJob), Talk.Smith);

            var strong = Theme == Theme.Plague ? Ware.Herbmask : Card.Cold ? Ware.Broth : Ware.Charm;
            Say(Talk.Healer, Person.Healer, Voice(Person.Healer, "Sit. Don't bleed on the good stool. I faint, so be quick.",
                    "Is that blood? Don't tell me. Turn round. Now, hold still while I look at the wall.", "Sit. Show me the wound. All of it. Lovely."),
                Sell(Ware.Bandage, Talk.Healer), go("What else is on the shelf?", Talk.HealerShelf),
                new Choice { Text = "Patch me up properly", Cost = 4, Deed = Deed.Heal, Next = Talk.Healer }, go("Anything you need?", Talk.HealerNeed));
            Say(Talk.HealerShelf, Person.Healer, "The blue one works. The green one also works, but on something else.",
                Sell(Ware.Tonic, Talk.HealerShelf), Sell(Ware.Honey, Talk.HealerShelf), Sell(strong, Talk.HealerShelf), go("Back", Talk.Healer));
            Need(Talk.HealerNeed, Person.Healer, "Sleep. Failing that, two pairs of hands and somebody who doesn't argue.",
                go("Are you short of anything?", Talk.HealerJob), Talk.Healer);
            Say(Talk.HealerWarn, Person.Healer, Common(), go("Back", Talk.Healer));

            Say(Talk.Builder, Person.Builder, Voice(Person.Builder, "Nine paces from my door to yours. I counted. What are we building?",
                    "You're the fourth today, and that's eleven boots. One of you hopped. What are we building?", "Oh, about a dozen people today. What do you want?"),
                Sell(Ware.Rope, Talk.Builder), Sell(Ware.Firepot, Talk.Builder), go("Something bigger", Talk.BuilderShelf),
                go("Can I ask you something?", Talk.BuilderNeed));
            Say(Talk.BuilderShelf, Person.Builder, "The ladder is eleven rungs. It was twelve. We don't talk about the twelfth.",
                Sell(Ware.Ladder, Talk.BuilderShelf), Sell(Ware.Planks, Talk.BuilderShelf), Sell(Ware.Snare, Talk.BuilderShelf), go("Back", Talk.Builder));
            Need(Talk.BuilderNeed, Person.Builder, "You can ask two things. That was one.", go("Ever been inside the maze?", Talk.BuilderMaze), Talk.Builder);

            Say(Talk.Keeper, Person.Keeper, Voice(Person.Keeper, "Welcome to the Slack Tide. Heroes drink on credit. Survivors pay it.",
                    "Drink, it's a feast! If you see my brother in there, tell him the soup's on. It's always on.", "Welcome. No family, me. Drink?"),
                new Choice { Text = "Hot supper", Cost = (byte)(Card.Masked ? 0 : 2), Deed = Deed.Meal, Next = Talk.Keeper },
                go("What do people say?", Talk.KeeperRumour), go("I could use some company.", Talk.KeeperBram),
                go("Anything you need?", Talk.KeeperNeed));
            Say(Talk.KeeperRumour, Person.Keeper, "All sorts. The ones who swear to it are lying. The ones who saw it can't stop telling you what it smelled of.",
                RunStory.Go("About the thing at the centre?", Talk.KeeperTrue, set: Mark.Rumour),
                RunStory.Go("About people who go in?", Talk.KeeperThread, set: Mark.RedThread),
                new Choice { Text = "About the island?", Cost = 1, Set = Mark.Heard0, Next = Talk.Heard0 }, go("Back", Talk.Keeper));
            Say(Talk.KeeperThread, Person.Keeper,
                "Some come back serving it. They want no pay, they hide their cuffs, they swear on their mothers. Honest folk may do one of those. Never two.",
                go("Back", Talk.KeeperRumour));
            Say(Talk.KeeperBram, Person.Keeper, "Bram carries my barrels. He'll take a corner of anything, and he'll carry you, once. Or ask those three outside. Look at their hands.",
                new Choice { Text = "Hire Bram", Cost = Mates.Card(MateKind.Bram).Fee, Bar = Mark.Hired, Set = Mark.Hired, Deed = Deed.Enlist },
                new Choice { Text = "Send somebody home", Deed = Deed.Farewell, Next = Talk.KeeperBram }, go("Back", Talk.Keeper));
            Need(Talk.KeeperNeed, Person.Keeper, "Ha! Where's the list?", RunStory.Go("Who's the empty chair for?", Talk.KeeperBrother, bar: Mark.TobinDone), Talk.Keeper);
            Hearsay(dice);

            Say(Talk.Sedge, Person.Sedge, "You're loud. Good. Quiet ones come here to steal the spoons.",
                go("What's at the centre?", Talk.SedgeAsk), go("Do you sell anything?", Talk.SedgeShop), go("Do you need anything?", Talk.SedgeNeed),
                RunStory.Bye("Just passing."));
            Say(Talk.SedgeShop, Person.Sedge, "Everything has a use. Most of it isn't the use you think.",
                Sell(Ware.Salt, Talk.SedgeShop), Sell(Ware.Handbell, Talk.SedgeShop), Sell(Ware.Songbird, Talk.SedgeShop), go("Back", Talk.Sedge));
            Need(Talk.SedgeNeed, Person.Sedge, "At my age you don't need. You mislay.", go("What do you know about him?", Talk.SedgeAsk), Talk.Sedge);
            Say(Talk.PeddlerMore, Person.Peddler, "Slightly used. The last owner was only slightly dead.",
                RunStory.Buy(Ware.Smokepot, 7, Talk.PeddlerMore), RunStory.Buy(Ware.Snare, 6, Talk.PeddlerMore),
                RunStory.Buy(Ware.Tonic, 5, Talk.PeddlerMore), go("Back", Talk.Peddler));

            Say(Talk.Captain, Person.Captain, "That's the road to the maze, and this year it's mine. Pay, and you'll never have seen a road so safe.",
                new Choice { Text = "Pay the toll", Cost = 6, Bar = Mark.TollPaid, Set = Mark.TollPaid, Next = Talk.CaptainPaid },
                RunStory.Go("And if I don't?", Talk.CaptainThreat, bar: Mark.TollPaid),
                RunStory.Go("We're square, Captain.", Talk.CaptainPaid, need: Mark.TollPaid), RunStory.Bye("Another time."));
            Say(Talk.CaptainThreat, Person.Captain, "Then you'll want to be quick. Three of mine, and they're bored. Or go round. It's all brambles and bad luck out there.",
                go("Let me think.", Talk.Captain));
            Say(Talk.CaptainPaid, Person.Captain, "Good as my word. Going in, that is. If you come out carrying it, that's different, and we both knew that.",
                RunStory.Bye("Understood."));

            for (int i = 0; i < 3; i++)
            {
                var who = (Person)((int)Person.Issa + i);
                var mate = (MateKind)((int)MateKind.Issa + i);
                var card = Mates.Card(mate);
                Talk home = Of(Talk.Issa, 4 * i);
                bool Has(Sign sign) => (signs[i] & sign) != 0;
                Say(home, who, Mates.Greets[i], go("What are you good for, and what does it cost?", Of(home, 1)), go("Show me your wrists.", Of(home, 2)),
                    go("Why would you go in there?", Of(home, 3)),
                    new Choice { Text = "Come with me.", Cost = (byte)(Has(Sign.Free) ? 0 : card.Fee), Bar = Of(Mark.IssaHired, i), Set = Of(Mark.IssaHired, i), Deed = Deed.Enlist });
                Say(Of(home, 1), who, Skills[i] + " " + Mates.Says(mate, 0, Has(Sign.Free)), go("Back", home));
                Say(Of(home, 2), who, Mates.Says(mate, 1, Has(Sign.Cuffs)), go("Back", home));
                Say(Of(home, 3), who, Mates.Says(mate, 2, Has(Sign.Oath)), go("Back", home));
            }
            Say(Talk.Perrin, Person.Perrin, "I'm not lost. The path is lost. I've been waiting for it to come back. Do you know any songs?",
                new Choice { Text = "Come on. Odile has cake.", Deed = Deed.Enlist }, RunStory.Bye("Stay there."));

            for (int i = 0; i < jobs.Count; i++) Errand(i, dice);

            Say(Talk.MaskRight, Impostor < Person.Count ? Impostor : Person.Smith,
                "...Well. You looked. Nobody ever looks. The real one is asleep in the cellar, and will think it was the punch. Take the purse.",
                RunStory.Bye("Out."));
            Say(Talk.MaskWrong, Person.Smith, "That is my FACE. I have had it for years. The prices have just gone up.", RunStory.Bye("...Sorry."));
            Say(Talk.ShutOut, Person.Keeper, "You woke it! Don't bring that thing to my door. Go on, the ship, the ship!", RunStory.Bye("I'm going."));
            Say(Talk.Friend, Person.Keeper, "You did right by me. Take this and don't stop running. We'll keep a light at the quay.",
                new Choice { Text = "Take the bandages.", Give = Ware.Bandage, Count = 2, Bar = Mark.Parting, Set = Mark.Parting },
                new Choice { Text = "Take the smoke pot.", Give = Ware.Smokepot, Count = 1, Bar = Mark.Parting, Set = Mark.Parting }, RunStory.Bye("Thank you."));
        }

        static readonly string[] Skills =
        {
            "I hit things until they stop.", "I see who is waiting for you before they see you.", "I spare your oil, and I can sew.",
        };

        // What the maze is mostly full of this time, in the words of the table
        // the foes themselves are built from.
        string Common()
        {
            var count = new int[(int)FoeKind.Count];
            foreach (var l in lairs) if (l.Bay >= 0) count[(int)l.Kind]++;
            int most = 0, next = 0;
            for (int i = 1; i < count.Length; i++) if (count[i] > count[most]) most = i;
            for (int i = 1; i < count.Length; i++) if (i != most && (next == most || count[i] > count[next])) next = i;
            var a = Foes.Card((FoeKind)most);
            var b = Foes.Card((FoeKind)next);
            return $"This year? Mostly the {a.Name}. {a.Tell} After that the {b.Name}. {b.Tell}";
        }

        void Need(Talk talk, Person who, string line, Choice first, Talk back)
        {
            var list = new List<Choice> { first };
            for (int i = 0; i < jobs.Count; i++)
            {
                if (jobs[i].Card.Giver != who) continue;
                list.Add(RunStory.Go(jobs[i].Card.Ask, Of(Talk.Ask0, i), bar: Of(Mark.Asked0, i), set: Of(Mark.Asked0, i)));
                list.Add(RunStory.Go("About what you asked.", Of(Talk.Wait0, i), need: Of(Mark.Asked0, i), bar: Of(Mark.Ready0, i)));
                list.Add(RunStory.Go("It's done.", Of(Talk.Done0, i), need: Of(Mark.Ready0, i), bar: Of(Mark.Paid0, i)));
            }
            if (Card.Masked && who <= Person.Keeper)
                list.Add(who == Impostor
                    ? new Choice { Text = "Take off the mask.", Next = Talk.MaskRight, Bar = Mark.Unmasked, Set = Mark.Unmasked, Coins = 14 }
                    : new Choice { Text = "Take off the mask.", Next = Talk.MaskWrong, Bar = Mark.Unmasked, Set = Mark.Offended });
            list.Add(RunStory.Go("Back", back));
            book[(int)talk] = new Page(who, line, list.ToArray());
        }

        void Errand(int i, Dice dice)
        {
            var job = jobs[i];
            var card = job.Card;
            void Say(Talk talk, string line, params Choice[] choices) => book[(int)Of(talk, i)] = new Page(card.Giver, line, choices);
            Mark ready = Of(Mark.Ready0, i), paid = Of(Mark.Paid0, i);
            if (card.Kind == QuestKind.Riddle)
            {
                string line = card.Offer;
                var answers = (string[])card.Answers.Clone();
                if (job.Quest == Quest.Spoons)
                {
                    int thief = (int)FalseMate - (int)MateKind.Issa, a = (thief + 1) % 3, b = (thief + 2) % 3;
                    answers = new[] { "It was " + MateNames[thief] + ".", "It was " + MateNames[a] + ".", "It was " + MateNames[b] + "." };
                    var said = new List<string>
                    {
                        MateNames[a] + " says it wasn't " + MateNames[b] + ".", MateNames[b] + " says it wasn't " + MateNames[a] + ".",
                        MateNames[thief] + " says it was " + MateNames[a] + "."
                    };
                    dice.Shuffle(said);
                    line = "One of those three takes them. Only the thief is lying. " + string.Join(" ", said);
                }
                var order = new List<int> { 0, 1, 2 };
                dice.Shuffle(order);
                var list = new Choice[4];
                for (int k = 0; k < 3; k++)
                    list[k] = order[k] == 0 ? RunStory.Go(answers[0], Of(Talk.Done0, i), set: ready)
                                            : new Choice { Text = answers[order[k]], Next = Of(Talk.Fail0, i), Set = paid, Deed = Deed.Wrong };
                list[3] = RunStory.Bye("Let me think.");
                Say(Talk.Ask0, line, list);
                Say(Talk.Wait0, line, list);
                Say(Talk.Fail0, card.Wrong, RunStory.Bye("Ah."));
            }
            else
            {
                bool race = card.Kind == QuestKind.Race;
                Say(Talk.Ask0, card.Offer, new Choice { Text = card.Yes, Deed = race ? Deed.Wager : Deed.None }, RunStory.Bye("Perhaps later."));
                if (race) Say(Talk.Wait0, card.Wait, new Choice { Text = "Count again.", Deed = Deed.Wager }, RunStory.Bye("Not today."));
                else Say(Talk.Wait0, card.Wait, RunStory.Bye("I'm on my way."));
            }
            var thanks = new List<Choice>
            {
                new Choice { Text = "Take the " + Wares.Card(card.Give).Name + ".", Give = card.Give, Count = card.GiveCount, Coins = card.Coins, Set = paid }
            };
            if (card.Or != Ware.None)
                thanks.Add(new Choice { Text = "Take the " + Wares.Card(card.Or).Name + ".", Give = card.Or, Count = card.OrCount, Coins = card.Coins, Set = paid });
            Say(Talk.Done0, card.Done, thanks.ToArray());
        }

        // What each puzzle looks like to somebody who has no idea what it is.
        static readonly string[] Carved =
        {
            "four bowls of fire", "a king on a pair of scales", "a basin with a notch in it", "a floor with a safe way over it", "a shadow on a wall",
            "three kings", "a maze small enough to step over", "a ring of drums", "mirrors", "water in channels", "a row of pipes", "stars", "a clock",
            "stone heads", "somebody shouting", "statues that stare"
        };

        // Things said in the tavern. Whoever swears to it has not seen it.
        void Hearsay(Dice dice)
        {
            var finds = new List<int>();
            foreach (var p in places) finds.Add(p.Key);
            finds.Sort();
            dice.Shuffle(finds);
            var said = new List<string>();
            for (int k = 0; k < 2 && k < finds.Count; k++)
            {
                var spot = spots[finds[k]];
                string name = Places.Card(places[finds[k]]).Name;
                if (k == 0) said.Add($"A woman with mud to her knees says there is a {Wares.Card(spot.A.Ware).Name} at {name}, and that it smelled of wet dog.");
                else
                {
                    Ware lie = Ware.Mail;
                    said.Add($"A man swears on his mother's life that there is a suit of {Wares.Card(lie).Name} at {name}. Nobody near him looks up.");
                }
            }
            if (ambushes.Count > 0)
                said.Add("A carter saw boot prints by the road, coming and not going. Broken twigs, and pipe smoke. Somebody means to wait there.");
            // The slabs by the road are the only clue to the maze in plain sight.
            var slabs = new List<Puzzle>();
            foreach (var p in puzzles) if (p.Told >= 0) slabs.Add(p);
            if (slabs.Count > 0)
            {
                var p = slabs[dice.Below(slabs.Count)];
                string about = Carved[(int)p.Kind];
                said.Add($"A boy sells rubbings of a carved slab by the harbour road. {char.ToUpperInvariant(about[0]) + about.Substring(1)}, he says, and the same thing standing in the maze, waiting to be asked.");
            }
            // Three at a table. The one who swears is always one of them.
            if (said.Count > 3) said.RemoveAt(new[] { 0, 2, 3 }[dice.Below(3)]);
            dice.Shuffle(said);
            for (int i = 0; i < 3; i++)
            {
                string line = i < said.Count ? said[i] : "Nothing else. It has been a slow week for everything but dying.";
                var list = new List<Choice>();
                if (i < 2) list.Add(new Choice { Text = "Another one.", Cost = 1, Set = Of(Mark.Heard0, i + 1), Next = Of(Talk.Heard0, i + 1) });
                list.Add(RunStory.Go("Back", Talk.KeeperRumour));
                book[(int)Of(Talk.Heard0, i)] = new Page(Person.Keeper, line, list.ToArray());
            }
        }
    }
}

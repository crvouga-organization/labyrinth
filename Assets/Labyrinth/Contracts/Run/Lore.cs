using System;

namespace Labyrinth.Contracts
{
    // Who built it, and why. No run holds more than a few of these. What a
    // crew has read stays in their journal, and nothing else does.
    public static class Lore
    {
        public const int Threads = 5, Count = 25;
        public static readonly string[] Titles = { "The wall", "The ferryman", "The glass", "The red thread", "The ledger" };

        // Five threads of five. A thread is read in any order and only makes
        // sense near its end.
        static readonly string[] pieces =
        {
            // The wall
            "PAID TO ISOLDE CORROW, BUILDER: for nine rings of wall about the low town, to keep the sea out. Two rings delivered.",
            "Isolde Corrow counts in nines. When the money ran out she took down her own house and built the third ring of it.",
            "The walls were straight once. The sea learned the way in. So she moved them, every night, a little.",
            "A wall that moves must be told where to stand. Isolde asked for somebody patient.",
            "There is no low town now. Nine rings of wall about nothing, and still they move over at night to let nobody by.",
            // The ferryman
            "ALDOUS LOWE, FERRYMAN. Never lost a passenger. Never learned to swim. Asked to mind the gate for one night.",
            "He was told: hold it until the tide turns. He asked who would come and tell him. They all looked at the floor.",
            "He is not cruel. He has been standing in cold water for ninety years and somebody keeps coming to take his lamp.",
            "Lowe had a daughter, who kept an inn. She laid his place every night. So did her daughter. So does hers.",
            "If ever he is told, properly, by one of his own, that the tide has turned, I think that he would simply sit down.",
            // The glass
            "It is only a tide glass. Turn it and the sea goes out. Isolde bought it from a sailor who seemed glad to be rid of it.",
            "The glass holds one tide. The one that should have taken the low town. It is still in there, and it is still coming in.",
            "Eleven crews have carried it off. It is in the coffer each spring, wet, as if it had walked back.",
            "Do not ask what the curse is. Ask who has it. The glass is patient. It takes after its keeper.",
            "Carry it far enough and the sea forgets. That is all a voyage is. That is why there is always another island.",
            // The red thread
            "Some of them stayed. A thread at the wrist, so that the walls would know them and let them by.",
            "They are not wicked. They were lost, and were found by something, and they are grateful. It is much worse.",
            "Rule of the thread: ask for nothing. Hide the wrist. Swear by your mother, because you will not remember her.",
            "Brother Ansel was a mapmaker. He finished his map. He has not found his way out of having finished it.",
            "Cut the thread and they wake. They always ask the same thing: what year is it? And then: what tide?",
            // The ledger
            "HOME SHIP, HER LEDGER. Every crew signs. The first name is Isolde Corrow. The ink is the same as yours.",
            "The ship has no port written down for her. Under HOME somebody has written: where the bell is.",
            "She takes on whoever is waiting. She has never been seen to be built, or bought, or late.",
            "Isolde did not drown. She went back out for the glass every year until she was very old, and then the ship went for her.",
            "The last page is a promise: when there are no more islands, turn the glass, and somebody go and tell him.",
        };
        public static string Read(int i) => pieces[i];
        public static string Title(int i) => Titles[i / 5];

        static Lore()
        {
            if (pieces.Length != Count) throw new InvalidOperationException("Missing piece of the story");
        }
    }
}

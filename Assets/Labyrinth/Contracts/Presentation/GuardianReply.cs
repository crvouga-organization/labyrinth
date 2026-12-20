namespace Labyrinth.Contracts
{
    // Keep the words readable after the brief sound has left the contact
    // window. Only a local, confirmed offer may expose a speaker's reply.
    public struct GuardianReply
    {
        PlayContact last;

        public string Read(PlaySnapshot view, int source)
        {
            for (int i = view.Contacts.Count - 1; i >= 0; i--)
            {
                var c = view.Contacts[i];
                if (c.Sequence <= last.Sequence) break;
                if (c.Source != source || c.Kind != ContactKind.Voice || c.Tick > view.Tick ||
                    Guardians.MoodOf(c.Loudness) == GuardianMood.Rest) continue;
                last = c;
                break;
            }
            if (last.Source != source || view.Tick < last.Tick || view.Tick - last.Tick > 5 * Rules.Hz)
                return "";
            bool vey = source == Guardians.Vey;
            if (Guardians.MoodOf(last.Loudness) == GuardianMood.Exchange)
                return vey ? "Vey   “A tine for my song. Take these for the long carry.”"
                           : "Orro   “Food for the loom. Let the leaves soften your steps.”";
            return vey ? "Vey   “The pan sighs under one sailor. Stand on it with the sliding stone.”"
                       : "Orro   “Come dusk, the hunter gives chase. Soft feet won’t hide you from its eyes.”";
        }
    }
}

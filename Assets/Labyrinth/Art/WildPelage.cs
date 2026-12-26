using Labyrinth.Contracts;
using V = System.Numerics.Vector3;
using static System.MathF;
using static Labyrinth.Art.Workshop;

namespace Labyrinth.Art
{
    public sealed partial class WildBody
    {
        // Markings and the lay of the fur belong to the undeformed
        // pelt. Carry the same pigment and nap from each upper limb
        // onto the surrounding side of the chest.
        void Pelt(ref Binding b, ref V uv, bool trunk)
        {
            V p = b.At;
            float x = Abs(p.X);
            V across = new V(p.Y - .648f * x - .24f * p.Z, p.Z + .255f * p.Y, 0);
            if (b.Joint == Body || b.Joint >= Leg)
            {
                float side = x / cut.Wide;
                float y = (p.Y - cut.High) / cut.Deep;
                float down = Rules.Ease((-y - .771f) * 2.67f);
                float inner = Rules.Ease((.761f - side) * 2.59f);
                float dark = Rules.Ease((y - .176f) * 1.245f);
                int coat = Tint(cut.Pelt, 1 - dark * .307f);
                if (Cat)
                {
                    float stripe = Cos(51 * p.Z - 2.386f * y - .981f * side);
                    float black = Max(Rules.Ease((stripe - .148f) * 1.479f),
                                      Rules.Ease((.619f - side) * 2.69f) * dark);
                    coat = Mix(coat, 0x34251c, black);
                }
                else if (form == Creature.Wolf)
                    coat = Mix(coat, cut.Limb, Rules.Ease(.819f * y + .518f - .36f * side));
                else if (form == Creature.Boar)
                {
                    float nap = y - .64f * p.Z;
                    float mantle = Rules.Ease((nap + .04f) * 1.39f);
                    float guard = Rules.Ease(.76f + .69f * nap - 1.19f * side);
                    int sable = Mix(0x675241, 0x352c24, mantle);
                    int hair = Mix(0x30281e, 0x95785a, Rules.Ease(-.6f + .98f * nap));
                    coat = Mix(sable, hair, guard);
                }
                float pale = Max(Rules.Ease((-y - .485f) * 2.59f), inner * Rules.Ease(-y * 1.331f));
                if (form == Creature.Boar) pale *= .391f;
                coat = Mix(coat, cut.Bib, pale);
                if (b.Joint >= Leg)
                {
                    V leg = new V(p.Z - .711f * x, p.Y, 0);
                    across = V.Lerp(across, leg, down);
                    coat = Mix(coat, b.Color, down);
                }
                b.Color = coat;
            }
            else if (b.Joint == Head || b.Joint == Neck)
            {
                V q = (p - jaw) / cut.Cheek;
                float edge = x / cut.Cheek;
                if (trunk)
                {
                    float cheek = Rules.Ease((q.Y + .816f) * 1.187f);
                    float lip = Rules.Ease((q.Z - .691f) * 1.996f);
                    int tone = Tint(cut.Pelt, .851f + .187f * edge);
                    if (Cat)
                    {
                        float bars = Max(0, Sin(14 * edge - 4.92f * q.Y));
                        tone = Mix(tone, 0x493120, Rules.Ease((q.Y + .17f) * 1.621f) * bars);
                    }
                    if (Canine || form == Creature.Goat)
                    {
                        float blaze = Rules.Ease((.632f - edge) * 2.049f) *
                                      Rules.Ease((q.Y + .312f) * 1.369f);
                        tone = Mix(tone, cut.Bib, blaze * (form == Creature.Fox ? .472f : .644f));
                    }
                    int chin = form == Creature.Boar ? Mix(cut.Limb, cut.Bib, .348f) : cut.Bib;
                    int lips = Mix(chin, cut.Limb, .232f * lip);
                    int face = Mix(lips, tone, cheek);
                    if (Canine) face = Mix(face, cut.Limb, .839f * Rules.Ease(q.Z - .876f));
                    // Follow the orbital rim down the cheek, fading
                    // at the bridge of the nose and behind each ear.
                    float eye = Rules.Ease((.633f - Abs(q.Y - .058f)) * 2.714f) *
                                Rules.Ease((.651f - Abs(q.Z - .581f)) * 3.347f) *
                                Rules.Ease((edge - .379f) * 3.477f);
                    float brow = Rules.Ease((q.Y - .317f) * 3.676f);
                    int orbital = Canine || Cat || form == Creature.Boar ?
                        Mix(cut.Limb, cut.Bib, brow * .773f) : Mix(cut.Bib, cut.Limb, brow * .694f);
                    face = Mix(face, orbital, eye * .744f);
                    b.Color = Mix(b.Color, face, Rules.Ease(.927f + q.Z * .587f));
                    if (!fine && p.Z > cut.Nose) b.Color = NoseColor;
                }
                across = V.Lerp(across, new V(p.Z - .256f * x, p.Y, 0), Rules.Ease(.586f - q.Z));
            }
            else if (b.Joint == Ear || b.Joint == Ear + 1)
                across = new V(p.X + .127f * p.Z, p.Y, 0);
            // The short undercoat has a closer repeat than a long
            // lock of hair. Leave a fine grain even on a small mouse.
            // Keep roughly nine centimetres of bristled flank per
            // repeat of the district fibre scan. Shorter hair would
            // have reached its mean colour at a walking distance.
            float repeat = form == Creature.Boar ? Species.Length * .45f : Species.Length * 2.25f + .43f;
            uv = across * repeat;
        }
    }
}

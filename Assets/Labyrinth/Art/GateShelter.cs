using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        void Shelter(GateShelter roof)
        {
            if (roof == null) return;
            Portal gate = roof.Gate;
            V u = At(gate.Outward.Right, 0), n = At(-gate.Outward, 0);
            var ground = island.Sample(gate.Center);
            float wet = ground.Moisture;
            int rock = Mix(0xb1996e, 0x70674d, wet), timber = Mix(0x834b28, 0x473624, wet);
            int bronze = Mix(0xab6d32, 0x3a715f, wet), dark = Tint(bronze, .48f);
            foreach (var member in roof.Members)
            {
                Block box = member.Body;
                V p = At(box.Center, (box.Top + member.Bottom) * .5f);
                float half = Abs(box.Half.Dot(gate.Outward.Right)), deep = Abs(box.Half.Dot(gate.Outward));
                float h = box.Top - member.Bottom;
                switch (member.Kind)
                {
                    case GateShelter.Part.Corbel:
                        Slab(p, u * (half * 2), Y * h, n * (deep * 2), rock, Matte);
                        break;
                    case GateShelter.Part.Knee:
                        // A wedged end bears on the last projecting stone.
                        Slab(p, u * (half * 2), Y * h, n * (deep * 2), Tint(timber, .72f));
                        break;
                    case GateShelter.Part.Arm:
                        // Leave the end grain behind a peened iron strap.
                        // The cap and both keys stay inside the arm's stock.
                        Slab(p - n * .04f, u * (half * 2 - .03f), Y * h, n * (deep * 2 - .08f), timber);
                        V end = p + n * deep;
                        Slab(end - n * .127f, u * (half * 2), Y * h, n * .096f, dark, Metal);
                        Slab(end - n * .069f, u * .341f, Y * .267f, n * .021f, bronze, Metal);
                        Spar(end - n * .060f, end, .077f, .057f, dark, Metal, 6);
                        break;
                    case GateShelter.Part.Lintel:
                        Slab(p, u * (half * 2), Y * h, n * (deep * 2), Tint(timber, .77f));
                        break;
                    case GateShelter.Part.Cover:
                        Slab(p, u * (half * 2), Y * h, n * (deep * 2), Mix(0x7a5436, 0x333124, wet));
                        break;
                }
            }
        }
    }
}

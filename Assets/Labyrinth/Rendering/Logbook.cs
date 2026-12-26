using System.Collections.Generic;
using System.Numerics;
using Labyrinth.Art;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class Fittings
    {
        internal readonly struct LogPage
        {
            readonly IReadOnlyList<ulong> ordered;
            readonly int first, end;

            // A room snapshot already hides the current prize. A
            // checkpoint also contains the one in the cradle, if won.
            public LogPage(IReadOnlyList<ulong> ordered, bool includesCurrent)
            {
                this.ordered = ordered;
                first = FirstTrophy(ordered.Count, includesCurrent);
                end = ordered.Count - (includesCurrent ? 1 : 0);
            }

            public ulong? Line(int i) => i < end ? ordered[i] : (ulong?)null;
            public ulong? Mounted(int i) => Line(first + i);
        }

        // Author all six stamps once when fitting out the ship. A mark
        // identifies a maker, not an expedition. Two equal impressions
        // still occupy separate lines in the order supplied by the hold.
        static int Rays(int mark) => 3 + mark;

        void Stroke(Vector3 a, Vector3 b, float width, uint dye)
        {
            var nib = Vector3.Normalize(Vector3.Cross(Y,b-a)) * (.5f * width);
            Face(a-nib,b-nib,b+nib,dye,Weave,a+nib);
        }

        // A working slip on the deck slate, or its settled impression
        // in ink. Read from the forward side of the desk, looking aft.
        public static Fittings Impression(int mark, bool chalk)
        {
            var f = new Fittings();
            uint dye = chalk ? 0xfff0c5u : 0x28313bu, wax = chalk ? 0x99dbc9u : 0xbc4b2bu;
            var seal = X*.044f + Y*.0013f;
            for (int i = 0; i < Rays(mark); ++i)
            {
                float angle = 2 * PI * i / Rays(mark);
                var ray = Z*Cos(angle) - X*Sin(angle);
                var across = Vector3.Cross(Y,ray) * .0021f;
                var root = seal+ray*.0055f;
                f.Face(root-across,seal+ray*.020f,root+across,wax,Weave);
            }
            f.Stroke(seal-Z*.004f,seal+Z*.004f,.008f,wax);
            // Same paired punches as the maker's brass on the shelf.
            for (int i = 0; i < 3; ++i)
            {
                var p = seal - X*(.05f+.014f*i);
                f.Stroke(p-Z*.008f-X*.002f,p+Z*.008f+X*.002f,.005f,i == mark%3 ? wax : dye);
            }
            // Two turns of the glass and its fitted cage.
            var glass = seal-X*.103f;
            foreach (int side in Sides)
            {
                var p = glass+Z*(side*.016f);
                f.Stroke(p-X*.012f,p+X*.012f,.0035f,dye);
                f.Stroke(glass-X*(side*.01f)-Z*.016f,glass-X*(side*.01f)+Z*.016f,.0024f,dye);
                f.Stroke(glass,p-X*.007f,.003f,dye);
                f.Stroke(glass,p+X*.007f,.003f,dye);
            }
            return f;
        }

        // The formal page is sewn at the left. A lipped slate lies
        // nearest the reader for work still to be copied on departure.
        public static Fittings Logbook()
        {
            var f = new Fittings();
            const uint hide = 0x733621, paper = 0xffebbb, gold = 0xe2af61;
            f.Block(Y*.004f,.193f,.008f,.414f,hide,Weave);
            var pages = Y*.017f-Z*.061f;
            f.Block(pages,.18f,.018f,.278f,0xd3b888,Weave,.004f);
            f.Block(pages+Y*.010f,.178f,.002f,.276f,paper,Weave,.003f);
            f.Block(X*.086f-Z*.058f+Y*.021f,.018f,.027f,.293f,hide,Weave);
            foreach (int side in Sides)
            {
                var turn = X*.086f-Z*.058f+Y*.021f+Z*(side*.111f);
                f.Block(turn,.021f,.03f,.012f,gold,Metal,.002f);
                var clasp = X*(side*.079f)+Y*.010f+Z*.091f;
                f.Block(clasp,.024f,.006f,.015f,Bright,Metal,.003f);
            }
            var ruled = Y*(PilotSheet.Paper+.00055f);
            for (int i = 0; i <= PilotSheet.Rows; i++)
            {
                var line = ruled+Z*(PilotSheet.Line(i)-.0255f);
                f.Stroke(line-X*.083f,line+X*.071f,.0016f,0x936748);
            }
            foreach (float x in new[]{ -.034f,.018f })
                f.Stroke(ruled+X*x-Z*.195f,ruled+X*x+Z*.061f,.0018f,0xb45a3e);
            var slate = Z*PilotSheet.Slip;
            f.Block(slate+Y*.020f,.186f,.024f,.097f,Brass,Metal);
            f.Block(slate+Y*.031f,.170f,.010f,.082f,0x263b3e,Matte,.004f);
            foreach (int side in Sides)
            {
                var lip = slate+X*(side*.084f)+Y*.032f;
                f.Block(lip,.013f,.011f,.042f,gold,Metal,.003f);
                var rivet = lip+Y*.0055f;
                f.Rod(rivet,rivet+Y*.002f,.004f,.003f,Copper,Metal,6,false);
            }
            return f;
        }

        // Leave the vacant plate with empty sockets and a retaining
        // ring. The brass seal covers it only when a glass is mounted.
        public static Fittings Socket()
        {
            var f = new Fittings();
            for (int i = 0; i < 12; i++)
            {
                Vector3 Arm(int j) => Y*Cos(PI*j/6) + Z*Sin(PI*j/6);
                var a = Arm(i); var b = Arm(i+1);
                f.Face(a*.051f+X*.003f,a*.063f,b*.063f,Brass,Metal,b*.051f+X*.003f);
            }
            foreach (int side in Sides)
            {
                var rim = Y*(side*.053f);
                f.Block(rim+X*.002f,.004f,.007f,.419f,Brass,Metal,.001f);
                for (int i = 0; i < 3; i++)
                {
                    var p = Z*(side*(.11f+.042f*i));
                    f.Rod(p,p+X*.003f,.012f,.009f,Iron,Metal,6,false);
                }
            }
            return f;
        }
    }
}

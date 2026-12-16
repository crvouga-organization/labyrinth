using System;
using System.Globalization;
using System.IO;
using System.Text;
using Labyrinth.Player;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        // The title's actual drawing commands, without Unity or an island.
        // Optional SVG is an offline study of the inks, not a player capture.
        sealed class PrintChecks : HarborPrint
        {
            readonly StringBuilder svg = new StringBuilder();
            int paths, points;
            static string F(float value) => value.ToString("0.##", CultureInfo.InvariantCulture);

            protected override void Path(uint ink, float stroke, params float[] p)
            {
                Require(ink <= 0xffffff && stroke >= 0 && p.Length % 2 == 0 &&
                    p.Length >= (stroke == 0 ? 6 : 4), "invalid title path");
                ++paths;
                points += p.Length / 2;
                svg.Append(stroke == 0 ? "<polygon fill=\"#" : "<polyline fill=\"none\" stroke=\"#")
                    .Append(ink.ToString("x6")).Append("\" stroke-width=\"").Append(F(stroke)).Append("\" points=\"");
                for (int i = 0; i < p.Length; i += 2)
                {
                    Require(MathF.Abs(p[i]) <= 3200 && MathF.Abs(p[i + 1]) <= 2400, "unbounded ink");
                    svg.Append(F(p[i])).Append(',').Append(F(p[i+1])).Append(' ');
                }
                svg.AppendLine("\"/>");
            }

            protected override void Disc(uint ink, float x, float y, float radius)
            {
                Require(ink <= 0xffffff && radius > 0 && x > 0 && y > 0, "invalid title disc");
                svg.Append("<circle fill=\"#").Append(ink.ToString("x6")).Append("\" cx=\"")
                    .Append(F(x)).Append("\" cy=\"").Append(F(y)).Append("\" r=\"").Append(F(radius))
                    .AppendLine("\"/>");
            }

            public void Check(string[] args)
            {
                Draw();
                Require(paths > 100 && paths < 300 && points < 1200, "title vector budget");
                if (args.Length != 3 || args[1] != "--print") return;
                File.WriteAllText(args[2], "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"1280\" height=\"720\">" +
                    svg + "</svg>");
            }
        }
    }
}

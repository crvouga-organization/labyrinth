using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class DistrictChecks
    {
        // One sloping bank, an offset front door, both crown tiers and a
        // working opening. Controls change one fact without a new survey.
        sealed class Yard : IIsland, IStonework
        {
            public ulong Seed => 18410066248515093445UL;
            public Geography Frame => new Geography(default,new Point(.6f,.8f));
            public Port Port { get; }
            public IReadOnlyList<Plot> Plots { get; }
            public IReadOnlyList<Block> Walls { get; }
            public IReadOnlyList<Block> FinishedWalls { get; }
            public IReadOnlyList<Stem> Trees { get; }
            public IReadOnlyList<Point> Road { get; }
            public Works Works { get; }
            public Farm Farm { get; } = new Farm(0,new Point(28,-5),new Point(28,-2),new Point(28,8),
                new Point(28,18),new Point(20,21),new Point(23,20),new Point(17,20),
                new Point(16.5f,20),new Point(-1,0));
            public Climate Climate { get; }

            readonly float ruinWear, westGrade;
            public Yard(float rain = 215, bool vacant = false, float ruinWear = 0, Block[] walls = null,
                        float westGrade = .76f)
            {
                this.ruinWear = ruinWear;
                this.westGrade = westGrade;
                Climate = new Climate(rain,.55f,13,.82f,24);
                Port = new Port(default,new Point(1.25f,-24),new Point(18,-20),new Point(-16,6),
                    new Point(-5,8),new Point(6,-8),new Point(0,16),
                    new Block(new Point(-10,6),new Point(3,1.7f),-.25f),
                    new Point(6,-9),new Point(7,-8),Supplier.Merchant,2,3,vacant);
                Plots = new[]
                {
                    new Plot(new Block(new Point(-8,-6),new Point(3,2),5),new Point(-7.18f,-8),Trade.Inn),
                    new Plot(new Block(new Point(10,6),new Point(2.5f,3),4),new Point(7.5f,6),Trade.Fish)
                };
                Trees = new[] { new Stem(new Point(21.25f,8.25f),8,13), new Stem(new Point(-125,43),6,37) };
                Road = new[] { Port.Landing,default,Port.Exit };
                Walls = walls ?? new[]
                {
                    new Block(new Point(-8,52),new Point(6,.65f),6),
                    new Block(new Point(8,52),new Point(6,.65f),6)
                };
                FinishedWalls = Stonework.Fit(this);
                var gate = new Portal(new Point(0,52),new Point(0,1),0);
                Works = new Works(gate,default,default,default,default,default,default,
                                  default,default,default,default,default,default);
            }

            public Surface Sample(Point p)
            {
                float grade = .76f+(westGrade-.76f)*Rules.Ease((-20-p.X)*.1f);
                float y = p.Z < -24 ? Harbor.Deck+(p.Z+24)*grade :
                    Min(0,Harbor.Deck+(p.Z+24)*.43f);
                // Curvature between vertices makes a direct height sample
                // observably different from the rendered triangle.
                bool garden = p.X > 14 && p.X < 34 && p.Z > -12 && p.Z < 25;
                if (garden)
                {
                    y += .15f*Sin(1.57f*p.X)*Cos(1.47f*p.Z);
                    // A narrow hump between four ground samples challenges a
                    // nominal root extension even on the fine town lattice.
                    y += .65f*Max(0,1-8*(p-Trees[0].At).Squared);
                }
                if (p.Z > 36) y += .31f*Sin(.47f*p.X)*Cos(.63f*p.Z);
                // A steep exposed bank away from the quay and the gate.
                float bank = Min(17,Max(0,Min(p.X-65,Min(p.Z-24,88-p.Z))));
                y += bank*.94f;
                if (p.X < -7 && p.X > -20 && p.Z > 4 && p.Z < 8) y = Harbor.Sea-1.7f;
                float moisture = garden || p.Z > 36 ? .86f : .16f;
                return new Surface(y,Harbor.Sea,moisture,garden ? .94f : .32f,.17f,
                    garden ? .89f : 0,Abs(p.X) < 1 && p.Z < 17 ? .9f : p.Z > 36 ? ruinWear : 0,new Point(0,.34f));
            }
        }
    }
}

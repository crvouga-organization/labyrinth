using Labyrinth.Contracts;
using Labyrinth.Simulation;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckClearance()
        {
            var center = new Point(6, 4);
            var half = new Point(.3f, .5f);
            // Headers and boards share footprints at different heights.
            var boards = new System.Collections.Generic.HashSet<Block> { new Block(center, half, 1) };
            Require(!boards.Add(new Block(center, half, 1)) && boards.Add(new Block(center, half, 2)) &&
                    boards.Add(new Block(center, half * 2, 1)) && boards.Add(new Block(-center, half, 1)),
                    "clearance lookup lost a floor, size or location");
            var frame = new MotionFrame();
            void Sailor(Point p) => frame.Bodies[3] = new BodyDrive(new Body(p, 1), Mechanics.SailorKg,
                Mechanics.SailorRadius, Mechanics.SailorHeight, default, 0);
            void Cargo(Point p, float y) => frame.Bodies[(int)BodyId.Tideglass] = new BodyDrive(new Body(p, y),
                Harbor.CargoKg, Harbor.CargoRadius, 2 * Harbor.CargoHalfHeight, default, 0);
            bool AtCase(MotionFrame f) => f.Occupied(center, half, 1, 2.3f);
            bool AtPost(MotionFrame f) => f.Occupied(center, .2f, 1, 2.3f);

            Require(!AtCase(frame) && !AtPost(frame), "inactive bodies occupied a new fitting");
            Sailor(center + new Point(.7f, 0));
            Require(!AtCase(frame) && frame.Occupied(center, half, 1, 2.3f, new Point(1, 0)),
                    "ignored the orientation of the fitting");
            Sailor(center + new Point(.46f, 0));
            Require(AtPost(frame) && !frame.Occupied(center, .2f, 1, 1.04f), "sole or shoulder clearance");
            Require(frame.Occupied(center, .2f, 1, 1.04f, flatEnds: true) &&
                    !frame.Occupied(center, .2f, 1, 1, flatEnds: true),
                    "ignored the flat end of a portable cylinder or mistook contact for overlap");
            Sailor(center + new Point(.55f, .75f));
            Require(!AtCase(frame) && frame.Occupied(center, half, 1, 2.3f, squarePad: true),
                    "confused a crew capsule with portable square padding");
            Sailor(center + new Point(1.3f, 0));
            Cargo(center + new Point(.55f, 0), 2.29f);
            Require(AtCase(frame) && !AtPost(frame), "rounded away a cylinder rim");
            Cargo(center, 2.31f);
            Require(!AtCase(frame), "blocked a load above the case");

            var deferred = new DeferredSolids();
            int cases = 0, posts = 0;
            void Bind()
            {
                deferred.Clear();
                deferred.InstallWhenClear(frame, AtCase, () => ++cases);
                deferred.InstallWhenClear(frame, AtPost, () => ++posts);
            }
            Cargo(center, 1.7f);
            Bind();
            for (int i = 0; i < Rules.Hz; ++i) deferred.Retry(frame);
            Bind();
            deferred.Retry(frame);
            Require(cases == 0 && posts == 0, "built into a steady load on bind or reload");
            Cargo(center, 1);
            Sailor(center);
            deferred.Retry(frame);
            Cargo(center + new Point(2, 0), 1);
            deferred.Retry(frame);
            Require(cases == 0 && posts == 0, "built into the loose load or sailor");
            Sailor(center + new Point(.55f, 0));
            deferred.Retry(frame);
            Require(cases == 0 && posts == 1, "coupled independent fittings");
            Sailor(center + new Point(1, 0));
            deferred.Retry(frame);
            deferred.Retry(frame);
            Require(cases == 1 && posts == 1, "missed or repeated a deferred installation");
            Bind();
            Require(cases == 2 && posts == 2, "delayed a clear installation");
        }
    }
}

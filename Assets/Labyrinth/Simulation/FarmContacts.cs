using System;
using Labyrinth.Contracts;

namespace Labyrinth.Simulation
{
    // A saved crew or load can have occupied an old gap in the shore
    // geometry. Admit a whole jointed frame together. The free-standing
    // manger and the hurdle may each clear at a different time.
    internal sealed class FarmContacts
    {
        readonly Farmstead fold;
        bool shelter, tub, hurdle;

        public FarmContacts(IIsland island, MotionFrame start, DeferredSolids deferred,
                            Action<Farmstead> erect = null, Action<Farmstead.Foot> setTub = null,
                            Action<FieldMargin> setGate = null, bool portable = false)
        {
            fold = new Farmstead(island);
            if (fold.Count == 0) return;
            deferred.InstallWhenClear(start, frame => UnderFrame(frame, portable), () =>
            {
                erect?.Invoke(fold);
                shelter = true;
            });
            var rack = fold[4];
            deferred.InstallWhenClear(start, frame =>
                frame.Occupied(rack.At, rack.Radius, rack.Bottom, rack.Top, flatEnds: portable), () =>
            {
                setTub?.Invoke(rack);
                tub = true;
            });
            var gate = fold.Field;
            if (gate.Raised)
                deferred.InstallWhenClear(start, frame =>
                    frame.Occupied(gate.Center, FieldMargin.Half, gate.Bottom, gate.Top, gate.Row, squarePad: portable), () =>
                {
                    setGate?.Invoke(gate);
                    hurdle = true;
                });
        }

        bool UnderFrame(MotionFrame frame, bool portable)
        {
            for (int i = 0; i < 4; i++)
            {
                var foot = fold[i];
                if (frame.Occupied(foot.At, foot.Radius, foot.Bottom, foot.Top, flatEnds: portable))
                    return true;
            }
            for (int i = 0; i <= (int)BodyId.Tideglass; ++i)
            {
                BodyDrive drive = frame[(BodyId)i];
                Body body = drive.Start;
                if (body.Active && fold.Roof(body.Position, body.Y, body.Position, body.Y, drive.Radius, drive.Height))
                    return true;
            }
            return false;
        }

        // A drop from the hands can clear the rim horizontally. Stop
        // the cylinder on the same top before it can sink into the tub
        // or the gate. A tangent slide across that top must remain free.
        public bool Bears(Point p, float y, float pad, out float top)
        {
            top = 0;
            if (hurdle)
            {
                var gate = fold.Field;
                if (y >= gate.Top && gate.Blocks(p, gate.Bottom, p, gate.Bottom, pad, 0))
                {
                    top = gate.Top;
                    return true;
                }
            }
            if (!tub) return false;
            var rack = fold[4];
            if (y < rack.Top || !rack.Blocks(p, rack.Bottom, p, rack.Bottom, pad, 0)) return false;
            top = rack.Top;
            return true;
        }

        public bool Blocks(Point a, float ay, Point b, float by, float pad, float height)
        {
            if (hurdle && fold.Field.Blocks(a, ay, b, by, pad, height)) return true;
            if (!fold.Nearby(a, b, pad)) return false;
            if (tub && fold[4].Blocks(a, ay, b, by, pad, height)) return true;
            if (!shelter) return false;
            for (int i = 0; i < 4; i++)
                if (fold[i].Blocks(a, ay, b, by, pad, height)) return true;
            return fold.Roof(a, ay, b, by, pad, height);
        }
    }
}

using System;
using System.Numerics;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Player;
using Labyrinth.Simulation;

namespace Labyrinth.Simulation
{
    public sealed partial class Expedition
    {
        // A companion behind somebody who's already stepped into the
        // entrance must keep walking past the last bend we came from.
        internal int AlongRoad()
        {
            int checkedLegs = 0;
            var road = Island.Road;
            Point bay = plan.Maze.Bays[plan.Maze.Entry].At;
            float to = OnRoad(Island.Works.Entrance.Center, out _);
            for (int i = 1; i < road.Count; i++)
            {
                Point leg = road[i] - road[i - 1];
                if (leg.Length < 9) continue;
                Point from = road[i - 1] + leg.Unit * 4.25f;
                float station = OnRoad(from, out _, to);
                if (from.Distance(bay) < 30 || station >= to || plan.Maze.Find(from) >= 0 || Track(from, out _) >= 0) continue;
                Point next = Guide(from, bay);
                if (OnRoad(next, out _, to) <= station)
                    throw new InvalidOperationException($"Companion turned back after 4.25 m on {road[i - 1]} to {road[i]}");
                checkedLegs++;
            }
            return checkedLegs;
        }
    }
}

namespace Labyrinth.Checks.Run
{
    internal sealed partial class HuntTrials
    {
        // Use the blow trial's open stretch. A second opponent is closer
        // on the last tick. Save with the guard's arm already drawn back.
        internal void Company()
        {
            using var g = Meet(FoeKind.Hound, out int prey, out Point ahead);
            int roads = g.AlongRoad();
            int hand = prey - 1, second = hand - 1;
            Point here = g[0].Position;
            var card = Mates.Card(MateKind.Issa);
            var r = g.Hunt;
            float Y(Point p) => chart.First.Sample(p).Y;
            Point at = here + ahead * 1.35f;
            var guard = new Foe
            {
                At = at, Y = Y(at), Yaw = ahead.Yaw, Anchor = at, Target = 0, Home = -1,
                Kind = FoeKind.Porter, Health = card.Health, State = FoeState.Chase
            };
            g.Loose(hand, guard);
            r.Party[0] = new Mate { Foe = (short)hand, Kind = MateKind.Issa };
            var other = r.Foes[prey];
            other.At = other.Anchor = at + ahead * 1.97f;
            other.Y = Y(other.At);
            other.State = FoeState.Stunned;
            other.Timer = 120;
            g.Loose(prey, other);

            void Check(bool ok, string detail)
            {
                if (!ok) throw new InvalidOperationException($"Hired guard: {detail}");
            }
            var motion = new BodyMotion(BodyShape.For(Mates.IssaFace));
            float pull = 0, reach = 0, miss = 0;
            void Observe()
            {
                ref var f = ref r.Foes[hand];
                var feet = new FootSupport(f.At, f.Y);
                var input = new BodyInput(f.At, f.Y, f.Yaw, default, feet, feet);
                HuntCompanion.Observe(ref input, r, hand, MateKind.Issa, 1, null);
                var pose = motion.Step(input, Rules.Seconds);
                Check(input.Spear.Drawn && pose.SpearAxis.LengthSquared() > .99f, "lost the shaft between strokes");
                float forward = Vector3.Dot(pose.RightArm.Hand - pose.RightArm.Shoulder, new Vector3(ahead.X, 0, ahead.Z));
                if (f.State == FoeState.Windup && f.Timer == 4) pull = forward;
                if (f.State != FoeState.Recover || f.Timer != card.Recover) return;
                reach = forward;
                var arm = pose.RightArm.Hand;
                var target = new Vector3(other.At.X, other.Y + Foes.Card(other.Kind).AimHeight, other.At.Z);
                float along = Rules.Clamp(Vector3.Dot(target - arm, pose.SpearAxis), 0, Outfitter.SpearLength);
                miss = Vector3.Distance(arm + pose.SpearAxis * along, target);
            }

            Tick(g);
            Check(r.Foes[hand].State == FoeState.Windup && r.Minds[hand].Step == prey, "no intent on open ground");
            Observe();
            for (int i = 0; i < card.Windup - 1; i++) { Tick(g); Observe(); }
            Check(r.Foes[prey].Health == other.Health && r.Foes[hand].Timer == 1, "damage preceded contact");
            var late = other;
            late.At = late.Anchor = at + ahead * 1.20f + ahead.Right * .68f;
            late.Y = Y(late.At);
            g.Loose(second, late);
            byte[] saved = g.Checkpoint();
            Tick(g);
            Observe();
            Check(r.Foes[prey].Health == other.Health - card.Harm && r.Foes[second].Health == late.Health, "switched target on impact");
            Check(miss < .04f && reach > pull + .12f, $"point missed by {miss:F3} m, hand {pull:F3} to {reach:F3} m");
            using (var again = Mount(saved))
            {
                Tick(again);
                Check(again.Checkpoint().AsSpan().SequenceEqual(g.Checkpoint()), "reload changed the blow");
            }

            // Step just beyond measured reach while the guard is
            // committed. Only the clearance radius still overlaps.
            using (var shortOf = Mount(saved))
            {
                var arm = new CrewReach(Mates.IssaFace);
                Point shoulder = arm.StandingShoulder(at, Y(at), ahead, 1, out _);
                var who = other;
                who.At = who.Anchor = shoulder + ahead * (arm.ArmReach + Outfitter.SpearLength + .04f);
                who.Y = Y(who.At);
                Check(at.Distance(who.At) < card.Reach + Foes.Card(who.Kind).Radius, "fixture outside navigation radius");
                shortOf.Loose(prey, who);
                Tick(shortOf);
                var shortRun = shortOf.Hunt;
                Check(shortRun.Foes[prey].Health == who.Health && shortRun.Minds[hand].Phase == Mates.Withheld,
                    "navigation radius extended the point");
                using var restored = Mount(shortOf.Checkpoint());
                var f = restored.Hunt.Foes[hand];
                var feet = new FootSupport(f.At, f.Y);
                var input = new BodyInput(f.At, f.Y, f.Yaw, default, feet, feet);
                HuntCompanion.Observe(ref input, restored.Hunt, hand, MateKind.Issa, 1, null);
                Check(input.Spear.Drive > 0 && input.Spear.Drive < 1, "reload lost the checked hand");
                for (int i = 0; i < card.Recover; i++) { Tick(shortOf); Tick(restored); }
                Check(restored.Hunt.Minds[hand].Blank && shortOf.Checkpoint().AsSpan().SequenceEqual(restored.Checkpoint()),
                    "checked hand did not recover");
            }

            // One intervening sailor, or a foe lost from view. Neither
            // case gives a free hit on the newcomer.
            foreach (var change in new[] { FoeState.Fallen, FoeState.Sunk, FoeState.Stunned })
            {
                using var blocked = Mount(saved);
                var trial = blocked.Hunt;
                if (change == FoeState.Stunned)
                {
                    Point middle = at + ahead * .94f;
                    Check(blocked.Stands(0, middle, Y(middle) + .02f, other.At), "sailor could not step in");
                }
                else trial.Foes[prey].State = change;
                Tick(blocked);
                Check(trial.Foes[prey].Health == other.Health && trial.Foes[second].Health == late.Health,
                    $"blow survived {change} control");
                Check(trial.Foes[hand].Alive && trial.Foes[hand].State == FoeState.Recover, "guard left the encounter");
                if (change == FoeState.Stunned)
                    Check(trial.Minds[hand].Phase == Mates.Withheld && trial.Foes[prey].Alive, "followed through a sailor");
            }
            for (int i = 0; i < card.Recover; i++) { Tick(g); Observe(); }
            Check(r.Minds[hand].Blank, "kept tracking after recovery");
            Console.WriteLine($"Issa: {roads} long road segments, hand {pull:F3} to {reach:F3} m, shaft {miss:F3} m from target, " +
                $"reloaded one tick before contact, no retarget or blow through crew");
        }
    }
}

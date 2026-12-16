using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Labyrinth.Migration.Checkpoints
{
    internal sealed partial class Reader
    {
        // Roles come from the game's explicit handles and user-data tags,
        // not insertion order. A fixed frame lives with its constraint.
        private const ulong Boat = 0x534b494646, Relic = 0x52454c4943, Lid = 0x434f46464552;
        private const ulong Socket = 0x53454154, Pier = 0x50494552;
        private const ulong Shutter = 0x4849474801, Pan = 0x4849474802, Stone = 0x4849474803;
        private const ulong Rail = 0x4849474804, Shortcut = 0x4849474805;
        private const ulong Perimeter = 0x52494d00, Wicket = 0x57494300;
        private static readonly string[] ActorRoles =
            { "seat/0", "seat/1", "seat/2", "seat/3", "barrel", "grazer", "hunter" };

        private Constraint Guide(string role, GuideKind kind, Transform anchor, Body body, JointData c)
        {
            bool hinge = kind == GuideKind.Hinge, rail = kind == GuideKind.Rail;
            int axis = hinge ? 3 : rail ? 2 : 0;
            Check(c.Enabled && c.LimitAxes == 1 << axis && c.LockedAxes == (hinge ? 55 : rail ? 57 : 62) &&
                  c.CoupledAxes == 0 && (c.MotorAxes == 0 || c.MotorAxes == c.LimitAxes), "guide freedom");
            float travel = rail ? body.Pose.Position.Z - anchor.Position.Z : body.Pose.Position.Y - anchor.Position.Y;
            float speed = rail ? body.Velocity.Linear.Z : body.Velocity.Linear.Y;
            if (hinge)
            {
                // Relative twist about the hinge's local X. Both signs of a
                // quaternion denote the same orientation on the same pin.
                static Quaternion Q(Orientation q) => new Quaternion(q.X, q.Y, q.Z, q.W);
                var a = Q(anchor.Rotation) * Q(c.LocalAnchor.Rotation);
                var b = Q(body.Pose.Rotation) * Q(c.LocalBody.Rotation);
                float sine = (Quaternion.Conjugate(a) * b).X;
                travel = 2 * MathF.Asin(Math.Clamp(sine, -1, 1)) * (Quaternion.Dot(a, b) < 0 ? -1 : 1);
                var spin = body.Velocity.Angular;
                speed = Vector3.Dot(Vector3.Transform(Vector3.UnitX, a), new Vector3(spin.X, spin.Y, spin.Z));
            }
            Check(float.IsFinite(travel) && float.IsFinite(speed), "guide motion");
            return new Constraint(role, kind, anchor, c.LocalAnchor, c.LocalBody, travel, speed, c.Limits[axis],
                c.MotorAxes == 0 ? null : c.Motors[axis], c.Contacts, c.Impulses);
        }

        private Mechanisms Resolve(uint version, Dictionary<ulong, Rigid> bodies,
            Dictionary<ulong, Collider> colliders, List<Joint> joints, ulong plate, ulong gate, ulong[] actors)
        {
            var roles = new Dictionary<ulong, string>();
            var names = new HashSet<string>();
            var anchors = new HashSet<ulong>();
            var children = new HashSet<ulong>();
            void Assign(ulong handle, ulong tag, string role)
            {
                Check(bodies.TryGetValue(handle, out var rigid) && rigid.Tag == tag &&
                      roles.TryAdd(handle, role) && names.Add(role), "missing or repeated " + role);
            }
            Assign(gate, 0, "sluice");
            for (int i = 0; i < actors.Length; ++i) Assign(actors[i], 0, ActorRoles[i]);

            foreach (var (handle, rigid) in bodies)
            {
                for (int i = 0; i < rigid.Children.Length; ++i)
                {
                    ulong id = rigid.Children[i];
                    if (!colliders.TryGetValue(id, out var shape) || shape.Parent != handle || !children.Add(id))
                        throw Error("body collider ownership");
                    rigid.Body.Shapes[i] = shape.Shape;
                }
                if (rigid.Tag == Boat) Assign(handle, Boat, "launch");
                else if (rigid.Tag == Relic) Assign(handle, Relic, "tideglass");
                else if (rigid.Tag == Lid) Assign(handle, Lid, "lid");
            }
            Check(children.Count == colliders.Values.Count(x => x.Parent.HasValue), "orphan collider");

            var constraints = new List<Constraint>();
            var guided = new HashSet<ulong>();
            foreach (var j in joints)
            {
                if (!bodies.TryGetValue(j.Fixed, out var frame) || frame.Body.Kind != MotionKind.Fixed ||
                    frame.Tag != 0 || frame.Children.Length != 0 || !anchors.Add(j.Fixed) ||
                    !bodies.TryGetValue(j.Moving, out var body) || body.Body.Kind != MotionKind.Dynamic ||
                    !guided.Add(j.Moving) || j.Tag > ulong.MaxValue)
                    throw Error("guide attachment");
                ulong tag = (ulong)j.Tag;
                bool leaf = tag >= Wicket && tag < Wicket + 6;
                if (tag == 0) Check(j.Moving == gate, "sluice guide");
                else if (tag == Shutter) Assign(j.Moving, Shutter, "shutter");
                else if (tag == Shortcut) Assign(j.Moving, Shortcut, "shortcut");
                else if (tag == Rail) Assign(j.Moving, Stone, "ballast");
                else if (leaf) Assign(j.Moving, 0, $"wicket/{tag - Wicket}");
                else if (tag >= Perimeter && tag < Perimeter + 6)
                    Assign(j.Moving, 0, $"perimeter/{tag - Perimeter}");
                else throw Error("unknown guide");
                GuideKind kind = leaf ? GuideKind.Hinge : tag == Rail ? GuideKind.Rail : GuideKind.Vertical;
                constraints.Add(Guide(roles[j.Moving], kind, frame.Body.Pose, body.Body, j.Data));
            }
            Check(!anchors.Overlaps(roles.Keys) && anchors.Count + roles.Count == bodies.Count,
                "unidentified body");
            Check(guided.Contains(gate) || bodies[gate].Body.Kind is MotionKind.KinematicPosition
                or MotionKind.KinematicVelocity, "missing sluice guide");
            Body[] motion = roles.Select(pair => bodies[pair.Key].Body with { Role = pair.Value })
                .OrderBy(b => b.Role, StringComparer.Ordinal).ToArray();
            foreach (Body b in motion) Check(b.Shapes.Length > 0, "missing body geometry");
            foreach (ulong handle in actors)
            {
                Body b = bodies[handle].Body;
                Check(b.Kind == MotionKind.Dynamic && b.Shapes.Length == 1 &&
                    (roles[handle] == "barrel"
                        ? b.Shapes[0].Kind is ShapeKind.Cylinder or ShapeKind.RoundedCylinder
                        : b.Shapes[0].Kind == ShapeKind.Capsule), "actor geometry");
            }
            ulong? Tagged(ulong tag)
            {
                ulong? result = null;
                foreach (var (id, c) in colliders)
                    if (c.Tag == tag)
                    {
                        Check(!result.HasValue, "duplicate fitting");
                        result = id;
                    }
                return result;
            }

            // Reproduce physics/src/mechanism.rs supported_kg. Ignore side
            // brushes, disabled bodies, and contacts with no upward impulse.
            Support Load(string role, ulong surface)
            {
                if (!colliders.TryGetValue(surface, out var pad) || pad.Parent != null || pad.Shape.Kind != ShapeKind.Box)
                    throw Error(role);
                var ids = new HashSet<ulong>();
                foreach (var (a, b, normal, _) in contacts)
                {
                    if (!(a == surface && normal.Y > 0.85f || b == surface && normal.Y < -0.85f)) continue;
                    if (!colliders.TryGetValue(a == surface ? b : a, out var other))
                        throw Error("support collider");
                    if (other.Parent is ulong id && bodies[id].Body.Enabled) ids.Add(id);
                }
                string[] supported = ids.Select(id => roles[id]).OrderBy(r => r, StringComparer.Ordinal).ToArray();
                float load = ids.Sum(id => bodies[id].Body.MassKg);
                Check(float.IsFinite(load), "supported load");
                return new Support(role, supported, load, pad.Pose, pad.Shape);
            }

            ulong? pan = Tagged(Pan), socket = Tagged(Socket), pier = Tagged(Pier), runner = Tagged(Rail);
            bool hasLock = names.Contains("shutter");
            Check(hasLock == names.Contains("shortcut") && hasLock == names.Contains("ballast") &&
                  hasLock == pan.HasValue && hasLock == runner.HasValue &&
                  (!hasLock || pan != plate && runner != plate), "lock assembly");
            if (version >= 8)
                Check(names.Contains("launch") && names.Contains("tideglass") && socket.HasValue, "voyage assembly");
            if (version >= 13)
                Check(hasLock && names.Contains("lid") && names.Contains("perimeter/0") &&
                      names.Count(n => n.StartsWith("wicket/", StringComparison.Ordinal)) == 6,
                      "ship or district assembly");
            // Untagged early piers used the only fixed, flush deck box
            // ahead of the launch (physics/src/voyage.rs saved_pier).
            if (version >= 8 && pier == null)
            {
                var boat = motion.First(b => b.Role == "launch").Pose.Position;
                foreach (var (id, c) in colliders)
                {
                    var q = c.Pose.Position;
                    if (c.Tag == 0 && c.Parent == null && c.Shape.Kind == ShapeKind.Box &&
                        Math.Abs(q.X - boat.X) < 0.001f && q.Z > boat.Z &&
                        Math.Abs(q.Y + c.Shape.Parameters[1] - Contracts.Harbor.Deck) < 0.001f)
                    {
                        pier = id;
                        break;
                    }
                }
            }
            string Role(ulong id)
            {
                if (id == plate) return "plate";
                if (id == pan) return "pan";
                if (id == socket) return "cradle";
                if (id == pier) return "pier";
                if (id == runner) return "runner";
                if (!colliders.TryGetValue(id, out var c)) throw Error("active contact");
                return c.Parent is ulong parent ? roles[parent] : null;
            }
            // In particular retain a traveller supporting a stopped door,
            // and lateral impulses at a leaf or against the ballast.
            var bearings = new List<Bearing>();
            foreach (var (a, b, normal, impulse) in contacts)
            {
                string first = Role(a), second = Role(b);
                if (first != null && second != null)
                    bearings.Add(new Bearing(first, second, normal, impulse));
            }
            Fitting Fit(ulong? h)
            {
                if (h is not ulong id) return null;
                var c = colliders[id];
                string parent = c.Parent is ulong handle ? roles[handle] : null;
                Check(parent == null || (id == socket && parent == "launch" && version < 13), "fitting parent");
                return new Fitting(parent, c.Pose, c.Shape);
            }
            return new Mechanisms(motion, constraints.OrderBy(c => c.Role, StringComparer.Ordinal).ToArray(),
                Load("plate", plate), pan.HasValue ? Load("pan", pan.Value) : null,
                Fit(socket), Fit(pier), Fit(runner), rocks.ToArray(), bearings.ToArray());
        }
    }
}

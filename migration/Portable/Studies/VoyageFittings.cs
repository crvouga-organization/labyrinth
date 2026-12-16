using System;
using System.IO;
using System.Numerics;
using System.Text;
using Labyrinth.Contracts;
using Labyrinth.Rendering;

namespace Labyrinth.Checks
{
    // The same rigid fittings as DistrictView, in the same order on every tick.
    // No tracking or reach tests happen here. The public view supplies motion.
    internal sealed class VoyageFittings
    {
        readonly IIsland island;
        readonly Works works;
        readonly float floor, plate;
        readonly Point hinge;

        internal VoyageFittings(IIsland island, string path)
        {
            this.island = island;
            works = island.Works;
            floor = island.Sample(works.Chest).Y;
            plate = island.Sample(works.Plate).Y;
            hinge = Chest.Hinge(works);
            var parts = new[]
            {
                Fittings.Leaf(works.Entrance.HalfWidth, 6, true),
                Fittings.Leaf(works.Lock.HalfWidth, 4.4f, false),
                Fittings.Leaf(works.Shortcut.HalfWidth, 4.4f, false),
                Fittings.Leaf(works.Sluice.HalfWidth, 3.6f, true),
                Fittings.Pan(Fittings.PanHalf), Fittings.Pan(Fittings.PlateHalf),
                Fittings.Ballast(), Fittings.Barrel(), Fittings.Coffer(false),
                Fittings.Coffer(true), Fittings.Tideglass()
            };
            using var writer = new BinaryWriter(File.Create(path));
            writer.Write(Encoding.ASCII.GetBytes("LABMESH1"));
            writer.Write(parts.Length);
            foreach (var part in parts)
            {
                writer.Write((byte)0);
                writer.Write(part.Vertices.Count);
                writer.Write(part.Indices.Count);
                foreach (var v in part.Vertices)
                {
                    writer.Write(v.Position.X); writer.Write(v.Position.Y); writer.Write(v.Position.Z);
                    writer.Write(v.Normal.X); writer.Write(v.Normal.Y); writer.Write(v.Normal.Z);
                    writer.Write((v.Color >> 16 & 255) / 255f);
                    writer.Write((v.Color >> 8 & 255) / 255f);
                    writer.Write((v.Color & 255) / 255f);
                    writer.Write((float)v.Material);
                }
                foreach (int index in part.Indices) writer.Write(index);
            }
        }

        internal void Record(BinaryWriter stream, PlaySnapshot frame)
        {
            Program.Require(frame.Island.Seed == island.Seed && frame.EarlierVoyages.Count == 0,
                "Expected the first voyage with an empty display");
            void Pose(Point p, float y, float yaw = 0, float tilt = 0, bool visible = true)
            {
                var m = Matrix4x4.CreateRotationX(tilt) * Matrix4x4.CreateRotationY(yaw);
                stream.Write(visible);
                stream.Write(m.M11); stream.Write(m.M21); stream.Write(m.M31); stream.Write(p.X);
                stream.Write(m.M12); stream.Write(m.M22); stream.Write(m.M32); stream.Write(y);
                stream.Write(m.M13); stream.Write(m.M23); stream.Write(m.M33); stream.Write(p.Z);
            }
            void Leaf(Portal site, float lift) => Pose(site.Center, site.Base + lift, site.Outward.Yaw);
            void Prop(PropPose prop) => Pose(prop.At, prop.Bottom, prop.Yaw, visible: prop.Visible);

            Leaf(works.Entrance, frame.Entrance);
            Leaf(works.Lock, frame.Gate);
            Leaf(works.Shortcut, frame.Shortcut);
            Leaf(works.Sluice, frame.Sluice);
            Pose(works.Pan, works.Lock.Base + Fittings.PanTop - frame.PanDepression);
            Pose(works.Plate, plate + Fittings.PanTop - frame.PlateDepression);
            Prop(frame.Ballast);
            Prop(frame.Barrel);
            Pose(works.Chest, floor, works.Sluice.Outward.Yaw);
            Pose(hinge, floor + Chest.Rim, works.Sluice.Outward.Yaw, Chest.LidAngle(frame.LidTicks));
            Prop(frame.Cargo);
        }
    }
}

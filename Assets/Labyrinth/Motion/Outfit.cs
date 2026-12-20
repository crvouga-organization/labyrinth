using System;
using System.IO;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;

namespace Labyrinth.Motion
{
    // Vertex positions and normals are local to the supporting joint. The four
    // crew outfits ship with the game. Residents are fitted to their own build.
    public sealed class Outfit
    {
        public readonly BodyShape Shape;
        internal readonly int[] Indices;
        internal readonly SleepFit Bedding;
        readonly IngredientModel model;
        readonly Tailor.Sample[] panels;

        public Outfit(BodyShape shape, Wardrobe wardrobe)
        {
            Shape = shape;
            var fitted = new Tailor(shape, wardrobe);
            panels = fitted.Vertices.ToArray();
            Indices = fitted.Indices.ToArray();
            if (shape.Crew.Height == 0) Bedding = new SleepFit(panels, shape.Height);
        }

        public Outfit(int seat, IngredientModel model)
        {
            if ((uint)seat >= Rules.Crew) throw new ArgumentOutOfRangeException(nameof(seat));
            Shape = BodyShape.For((ulong)seat);
            if (model == null || model.Identity != Shape.Identity || model.Geometry.Group != 0 ||
                model.JointCount != (int)Bone.Count || model.Joints.Length != model.Geometry.Vertices.Length ||
                MathF.Abs(model.Height - Shape.Height) > .00001f)
                throw new InvalidDataException("Outfit does not match the crew member's rig.");
            this.model = model;
            Indices = model.Geometry.Indices;
        }

        internal bool IsCrew => model != null;
        internal int Count => model?.Geometry.Vertices.Length ?? panels.Length;

        internal Tailor.Sample this[int i]
        {
            get
            {
                if (model == null) return panels[i];
                var v = model.Geometry.Vertices[i];
                uint dye = (Byte(v.R) << 16) | (Byte(v.G) << 8) | Byte(v.B);
                return new Tailor.Sample(new Vector3(v.X, v.Y, v.Z), new Vector3(v.NX, v.NY, v.NZ),
                    dye, (byte)v.Material, (Bone)model.Joints[i]);
            }
        }

        static uint Byte(float channel) => (uint)(channel * 255f + 0.5f);
    }
}

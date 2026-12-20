using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using V = System.Numerics.Vector3;

namespace Labyrinth.Baking
{
    // Small CPU contact sheets for the offline workshop. These orthographic
    // views have no scene lighting, motion blur, world placement or game mix.
    internal static class Gallery
    {
        internal static Matrix4x4[] Stand(IngredientModel model)
        {
            var ground = new FootSupport(default, 0);
            var input = new BodyInput(default, 0, 0, default, ground, ground) { Life = Condition.Awake };
            var pose = new BodyMotion(BodyShape.For(model.Identity)).Step(input, 1 / 30f);
            var joints = new Matrix4x4[model.JointCount];
            void Place(Bone joint, V at, V up, V forward)
            {
                var y = V.Normalize(up);
                var x = V.Normalize(V.Cross(y, forward));
                var z = V.Cross(x, y);
                joints[(int)joint] = new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0,
                                                   z.X, z.Y, z.Z, 0, at.X, at.Y, at.Z, 1);
            }
            static V Forward(float angle) => new V(MathF.Sin(angle), 0, MathF.Cos(angle));
            var hip = Forward(pose.HipYaw);
            var chest = Forward(pose.ChestYaw);
            var upright = pose.Chest - pose.Pelvis;
            Place(Bone.Pelvis, pose.Pelvis, upright, hip);
            Place(Bone.Chest, pose.Chest, upright, chest);
            Place(Bone.Neck, pose.Neck, upright, chest);
            var head = Matrix4x4.CreateFromYawPitchRoll(pose.HeadYaw, -pose.HeadPitch, 0);
            head.Translation = pose.Head;
            joints[(int)Bone.Head] = head;
            var rig = new FaceRig(model.Identity);
            void Feature(Bone bone, V at) =>
                joints[(int)bone] = Matrix4x4.CreateTranslation(at * (0.001f * model.Height)) * head;
            Feature(Bone.Mouth, FaceRig.Mouth);
            void Side(Bone eye, Bone arm, Bone thigh, int side, ArmPose hand, FootPose foot)
            {
                Feature(eye, rig.Eye(side));
                Feature(eye + 1, rig.Eye(side));
                var wrist = new Forearm(pose, side > 0);
                Place(arm, hand.Shoulder, hand.Shoulder - hand.Elbow, wrist.UpperForward);
                Place(arm + 1, hand.Elbow, wrist.Up, wrist.SleeveForward);
                Place(arm + 2, hand.Hand, wrist.PalmUp, wrist.PalmForward);
                Place(thigh, foot.Hip, foot.Hip - foot.Knee, hip);
                Place(thigh + 1, foot.Knee, foot.Knee - foot.Ankle, hip);
                Place(thigh + 2, foot.Ankle, foot.Normal, foot.Forward);
            }
            Side(Bone.EyeL, Bone.ArmL, Bone.ThighL, -1, pose.LeftArm, pose.LeftFoot);
            Side(Bone.EyeR, Bone.ArmR, Bone.ThighR, 1, pose.RightArm, pose.RightFoot);
            foreach (var joint in joints)
                IngredientLibrary.Check(MathF.Abs(joint.GetDeterminant() - 1) < .001f);
            return joints;
        }

        internal static V Vertex(in BodyShape shape, IngredientModel model, Matrix4x4[] pose,
                                 int index, out V normal)
        {
            var v = model.Geometry.Vertices[index];
            V p = new V(v.X, v.Y, v.Z), n = new V(v.NX, v.NY, v.NZ);
            var joint = (Bone)model.Joints[index];
            var transform = pose[(int)joint];
            var point = V.Transform(p, transform);
            normal = V.TransformNormal(n, transform);
            float share = SkinBinding.Share(shape, joint, p, false, out var other);
            if (share == 0) return point;
            transform = pose[(int)other];
            p += SkinBinding.Origin(shape, joint) - SkinBinding.Origin(shape, other);
            normal = V.Normalize(V.Lerp(normal, V.TransformNormal(n, transform), share));
            return V.Lerp(point, V.Transform(p, transform), share);
        }

        const int Width = 252, Height = 200;
        static byte[] Render(IngredientModel model)
        {
            var mesh = model.Geometry;
            var sun = V.Normalize(new V(-.34f, .85f, .51f));
            var facing = V.Normalize(model.JointCount == 0 ? new V(.88f, .52f, .69f) : new V(.16f, .07f, 1));
            var right = V.Normalize(V.Cross(V.UnitY, facing));
            var up = V.Cross(facing, right);
            var transforms = model.JointCount == 0 ? null : Stand(model);
            var shape = transforms == null ? default : BodyShape.For(model.Identity);
            var pos = new V[mesh.Vertices.Length];
            var color = new V[pos.Length];
            V lo = new V(float.MaxValue), hi = new V(float.MinValue);
            for (int i = 0; i < pos.Length; i++)
            {
                var v = mesh.Vertices[i];
                V point = new V(v.X, v.Y, v.Z), normal = new V(v.NX, v.NY, v.NZ);
                if (transforms != null) point = Vertex(shape, model, transforms, i, out normal);
                pos[i] = new V(V.Dot(right, point), V.Dot(up, point), V.Dot(facing, point));
                color[i] = new V(v.R, v.G, v.B) * (153 + 116 * MathF.Max(0, V.Dot(sun, normal)));
                lo = V.Min(lo, pos[i]); hi = V.Max(hi, pos[i]);
            }
            float scale = MathF.Min((Width - 20) / (hi.X - lo.X), (Height - 20) / (hi.Y - lo.Y));
            for (int i = 0; i < pos.Length; i++)
                pos[i] = (pos[i] - (hi + lo) * .5f) * scale + new V(Width / 2, Height / 2, 0);
            var depth = new float[Width * Height];
            Array.Fill(depth, float.MinValue);
            var pixels = new byte[Width * Height * 4];
            for (int p = 0; p < pixels.Length; p += 4)
            {
                pixels[p] = 225; pixels[p + 1] = 221; pixels[p + 2] = 205;
            }
            static float Edge(V a, V b, V c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
            for (int i = 0; i < mesh.Indices.Length; i += 3)
            {
                int ia = mesh.Indices[i], ib = mesh.Indices[i + 1], ic = mesh.Indices[i + 2];
                V a = pos[ia], b = pos[ib], c = pos[ic];
                float area = Edge(a, b, c);
                if (area <= 1e-6f) continue;
                V min = V.Min(a, V.Min(b, c)), max = V.Max(a, V.Max(b, c));
                for (int y = (int)min.Y; y <= max.Y; y++)
                for (int x = (int)min.X; x <= max.X; x++)
                {
                    var at = new V(x + .5f, y + .5f, 0);
                    float s = Edge(b, c, at) / area, t = Edge(c, a, at) / area, u = 1 - s - t;
                    if (s < 0 || t < 0 || u < 0) continue;
                    int p = x + Width * y;
                    float z = a.Z * s + b.Z * t + c.Z * u;
                    if (depth[p] >= z) continue;
                    depth[p] = z;
                    var value = V.Min(new V(255), color[ia] * s + color[ib] * t + color[ic] * u);
                    pixels[4 * p] = (byte)value.X;
                    pixels[4 * p + 1] = (byte)value.Y;
                    pixels[4 * p + 2] = (byte)value.Z;
                }
            }
            IngredientLibrary.Check(depth.Count(p => p > float.MinValue) > 50);
            return pixels;
        }

        static string Image(int w, int h, byte[] pixels)
        {
            using var data = new MemoryStream();
            using var output = new BinaryWriter(data);
            output.Write((short)0x4d42);
            output.Write(54 + pixels.Length); output.Write(0); output.Write(54);
            output.Write(40); output.Write(w); output.Write(h);
            output.Write((short)1); output.Write((short)32); output.Write(0); output.Write(pixels.Length);
            for (int n = 0; n < 4; n++) output.Write(0);
            for (int p = 0; p < pixels.Length; p += 4)
            {
                output.Write(pixels[p + 2]); output.Write(pixels[p + 1]); output.Write(pixels[p]);
                output.Write((byte)255);
            }
            return "<img alt='' src='data:image/bmp;base64," + Convert.ToBase64String(data.ToArray()) + "'>";
        }

        static string Audio(IngredientSound sound)
        {
            using var data = new MemoryStream();
            using var output = new BinaryWriter(data);
            void Text(string value) => output.Write(Encoding.ASCII.GetBytes(value));
            Text("RIFF"); output.Write(36 + sound.Mono.Length * 2); Text("WAVEfmt ");
            output.Write(16); output.Write((short)1); output.Write((short)1);
            output.Write(sound.Rate); output.Write(sound.Rate * 2);
            output.Write((short)2); output.Write((short)16);
            Text("data"); output.Write(sound.Mono.Length * 2);
            foreach (short sample in sound.Mono) output.Write(sample);
            return "<audio controls preload='none' src='data:audio/wav;base64," +
                   Convert.ToBase64String(data.ToArray()) + "'></audio>";
        }

        internal static void Write(string path, IngredientLibrary library, ulong seed)
        {
            using var html = new StreamWriter(path);
            html.WriteLine("<!doctype html><meta charset=utf-8><title>Labyrinth workshop</title><style>" +
                "body{background:#faf6ed;color:#19333b;font:16px system-ui;margin:4vw}" +
                "section{display:flex;flex-wrap:wrap;gap:16px}figure{margin:0;width:252px}" +
                "img{width:100%;height:200px;object-fit:contain}audio{width:100%}</style>");
            html.WriteLine($"<h1>Workshop · {seed}</h1><p>Offline study. Each part fits its own frame. " +
                           "The crew are standing on level ground. Dry mono strikes play on request.</p>");
            foreach (var info in library.Entries)
            {
                var kit = library.Load(info.Family);
                html.WriteLine($"<h2>{info.Family}</h2><section>");
                void Item(string picture, string caption) =>
                    html.WriteLine($"<figure>{picture}<figcaption>{caption}</figcaption></figure>");
                foreach (var model in kit.Models)
                    Item(Image(Width, Height, Render(model)), $"{model.Name} · {model.Geometry.Indices.Length / 3} triangles");
                foreach (var tile in kit.Tiles)
                    Item(Image(tile.Width, tile.Height, tile.Rgba), $"{tile.Name} · {tile.Width} × {tile.Height}");
                foreach (var clip in kit.Sounds)
                    Item(Audio(clip), $"{clip.Name} · {clip.Mono.Length / (float)clip.Rate:F2} s");
                html.WriteLine("</section>");
            }
        }
    }
}

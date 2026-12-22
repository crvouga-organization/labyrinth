using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;

namespace Labyrinth.Motion
{
    // What a surface is made of. The shader lights each in its own way.
    public enum Stuff : byte { Skin, Hair, Cloth, Leather, Metal, Eye, Wool, Mail, Felt, Straw, Count }

    // What a corner is dyed with. tools/people/pieces.py keeps the same order.
    public enum Dye : byte { Skin, Hair, Coat, Linen, Legs, Leather, Trim, Metal, Eye, Mouth, Sole, Wool, Lash, Tooth, Count }

    public enum Joint : byte
    {
        Pelvis, Waist, Chest, Neck, Head, Jaw, EyeL, EyeR, LidL, LidR, BrowL, BrowR, LipL, LipR,
        ClavL, ArmL, ForeL, TwistL, HandL, ClavR, ArmR, ForeR, TwistR, HandR,
        ThighL, ShinL, FootL, ToeL, ThighR, ShinR, FootR, ToeR, Cape, Tail,
        FingersL, FingersR = FingersL + 15, Count = FingersR + 15
    }

    // The base body with everything it can wear, reduced offline by
    // tools/people. Read once and shared by everybody. Positions are shares
    // of a person's height with the feet on zero, facing +z.
    public sealed class Figure
    {
        public const int Levels = 3, Bones = (int)Joint.Count;
        const float Unit = 1 / 24000f, Woven = 1 / 2048f;
        const int Limit = 4 << 20;

        public sealed class Piece
        {
            public readonly string Name;
            internal readonly Vector3[] At, Detail, Worn;
            internal readonly Vector2[] Weave;
            internal readonly Dye[] Slot;
            internal readonly Stuff[] Kind;
            internal readonly byte[] Shade, Blood, Beard;
            internal readonly uint[] Bones, Weights;
            internal readonly ushort[][] Faces = new ushort[Levels][];
            internal readonly (int Morph, float Unit, sbyte[] Move)[] Morphs;
            public int Count => At.Length;
            public int Triangles(int level) => Faces[level].Length / 3;

            internal Piece(BinaryReader input, int morphs)
            {
                Name = Text(input);
                int n = input.ReadUInt16();
                var faces = new int[Levels];
                for (int i = 0; i < Levels; i++) faces[i] = input.ReadUInt16();
                At = Points(input, n, Unit);
                Detail = Bytes(input, n);
                Worn = Bytes(input, n);
                Weave = new Vector2[n];
                for (int i = 0; i < n; i++) Weave[i] = new Vector2(input.ReadInt16(), input.ReadInt16()) * Woven;
                var slot = Exactly(input, n);
                var kind = Exactly(input, n);
                Slot = Array.ConvertAll(slot, b => b < (byte)Dye.Count ? (Dye)b : throw Bad());
                Kind = Array.ConvertAll(kind, b => b < (byte)Stuff.Count ? (Stuff)b : throw Bad());
                Shade = Exactly(input, n);
                Blood = Exactly(input, n);
                Beard = Exactly(input, n);
                Bones = new uint[n];
                Weights = new uint[n];
                for (int i = 0; i < n; i++)
                {
                    uint four = Bones[i] = input.ReadUInt32();
                    for (int k = 0; k < 4; k++) if (((four >> (8 * k)) & 255) >= Figure.Bones) throw Bad();
                }
                for (int i = 0; i < n; i++)
                {
                    uint w = Weights[i] = input.ReadUInt32();
                    if ((w & 255) + ((w >> 8) & 255) + ((w >> 16) & 255) + (w >> 24) != 255) throw Bad();
                }
                for (int level = 0; level < Levels; level++)
                {
                    var list = Faces[level] = new ushort[faces[level] * 3];
                    for (int i = 0; i < list.Length; i++)
                        if ((list[i] = input.ReadUInt16()) >= n) throw Bad();
                }
                Morphs = new (int, float, sbyte[])[input.ReadByte()];
                for (int i = 0; i < Morphs.Length; i++)
                {
                    int morph = input.ReadByte();
                    float unit = input.ReadSingle();
                    if (morph >= morphs || !(unit > 0 && unit < .01f)) throw Bad();
                    Morphs[i] = (morph, unit, Array.ConvertAll(Exactly(input, 3 * n), b => unchecked((sbyte)b)));
                }
            }
        }

        readonly Dictionary<string, int> marks = new Dictionary<string, int>(StringComparer.Ordinal),
                                         morphs = new Dictionary<string, int>(StringComparer.Ordinal),
                                         pieces = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Vector3[] rest;
        readonly Vector3[][] shifts;
        public readonly Piece[] Pieces;
        public int Morphs => morphs.Count;

        public static Figure Read(byte[] data)
        {
            if (data == null || data.Length < 64 || data.Length > Limit) throw Bad();
            using var input = new BinaryReader(new MemoryStream(data, false), Encoding.ASCII);
            var figure = new Figure(input);
            if (input.BaseStream.Position != data.Length) throw Bad();
            return figure;
        }

        Figure(BinaryReader input)
        {
            if (Encoding.ASCII.GetString(Exactly(input, 8)) != "LABFIG01") throw Bad();
            int bones = input.ReadUInt16(), points = input.ReadUInt16(), shapes = input.ReadUInt16();
            input.ReadUInt16();
            int count = input.ReadUInt16();
            if (bones != Bones || points < bones || shapes > 128 || count > 128) throw Bad();
            for (int i = 0; i < points; i++) marks.Add(Text(input), i);
            for (int i = 0; i < shapes; i++) morphs.Add(Text(input), i);
            rest = Points(input, points, Unit);
            shifts = new Vector3[shapes][];
            for (int i = 0; i < shapes; i++) shifts[i] = Points(input, points, Unit);
            Pieces = new Piece[count];
            for (int i = 0; i < count; i++)
            {
                Pieces[i] = new Piece(input, shapes);
                pieces.Add(Pieces[i].Name, i);
            }
        }

        public int Mark(string name) => marks[name];
        public int Morph(string name) => morphs[name];
        public Piece this[string name] => Pieces[pieces[name]];

        // Where the bones of one build turn.
        internal Vector3[] Marks(float[] build)
        {
            var at = (Vector3[])rest.Clone();
            for (int m = 0; m < shifts.Length; m++)
                if (build[m] != 0)
                    for (int i = 0; i < at.Length; i++) at[i] += shifts[m][i] * build[m];
            return at;
        }

        static InvalidDataException Bad() => new InvalidDataException("Invalid figure.");

        static byte[] Exactly(BinaryReader input, int count)
        {
            var bytes = input.ReadBytes(count);
            return bytes.Length == count ? bytes : throw Bad();
        }

        static string Text(BinaryReader input) => Encoding.ASCII.GetString(Exactly(input, input.ReadByte()));

        static Vector3[] Points(BinaryReader input, int count, float unit)
        {
            var points = new Vector3[count];
            for (int i = 0; i < count; i++)
                points[i] = new Vector3(input.ReadInt16(), input.ReadInt16(), input.ReadInt16()) * unit;
            return points;
        }

        static Vector3[] Bytes(BinaryReader input, int count)
        {
            var points = new Vector3[count];
            for (int i = 0; i < count; i++)
                points[i] = new Vector3(input.ReadSByte(), input.ReadSByte(), input.ReadSByte()) * .01f;
            return points;
        }
    }
}

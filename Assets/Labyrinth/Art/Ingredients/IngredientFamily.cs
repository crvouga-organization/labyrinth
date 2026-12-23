using System;
using System.Collections.Generic;
using System.Numerics;

namespace Labyrinth.Art
{
    public sealed class IngredientModel
    {
        public readonly string Name;
        public readonly ulong Identity;
        public readonly Chunk Geometry;
        // Joint-local metres and one unit weight per vertex for rigged models.
        // Static parts have no joints. Their bounds are in pivot-local metres.
        public readonly byte[] Joints;
        public readonly int JointCount;
        public readonly float Height;
        public readonly Vector3 Min, Max;

        internal IngredientModel(string name, ulong identity, Chunk geometry, byte[] joints = null,
                                 int jointCount = 0, float height = 0)
        {
            Name = name;
            Identity = identity;
            Geometry = geometry;
            Joints = joints ?? Array.Empty<byte>();
            JointCount = jointCount;
            Height = height;
            Min = new Vector3(float.MaxValue);
            Max = new Vector3(float.MinValue);
            foreach (var v in geometry.Vertices)
            {
                var p = new Vector3(v.X, v.Y, v.Z);
                Min = Vector3.Min(Min, p);
                Max = Vector3.Max(Max, p);
            }
        }
    }

    public sealed class IngredientTile
    {
        public readonly string Name;
        public readonly int Width, Height;
        public readonly bool Linear;
        // Bottom row first, four byte channels, suitable for TextureFormat.RGBA32.
        public readonly byte[] Rgba;

        internal IngredientTile(string name, int width, int height, bool linear, byte[] rgba)
        {
            Name = name; Width = width; Height = height; Linear = linear; Rgba = rgba;
        }
    }

    public sealed class IngredientSound
    {
        public readonly string Name;
        public readonly int Rate;
        public readonly short[] Mono;

        internal IngredientSound(string name, int rate, short[] mono)
        {
            Name = name; Rate = rate; Mono = mono;
        }
    }

    public sealed class IngredientFamily
    {
        public readonly IReadOnlyList<IngredientModel> Models;
        public readonly IReadOnlyList<IngredientTile> Tiles;
        public readonly IReadOnlyList<IngredientSound> Sounds;
        public readonly IReadOnlyList<IngredientSurface> Surfaces;
        // The scanned parts travel as one pack in a family of their own.
        public readonly byte[] Scans;
        // What the trees and the foes are made of, for TreeStock and FoesStock.
        public readonly IngredientRuns Runs;

        internal IngredientFamily(IngredientModel[] models = null, IngredientTile[] tiles = null,
                                  IngredientSound[] sounds = null, IngredientSurface[] surfaces = null,
                                  byte[] scans = null, byte[] runs = null)
        {
            Models = Array.AsReadOnly(models ?? Array.Empty<IngredientModel>());
            Tiles = Array.AsReadOnly(tiles ?? Array.Empty<IngredientTile>());
            Sounds = Array.AsReadOnly(sounds ?? Array.Empty<IngredientSound>());
            Surfaces = Array.AsReadOnly(surfaces ?? Array.Empty<IngredientSurface>());
            Scans = scans ?? Array.Empty<byte>();
            Runs = new IngredientRuns(runs ?? Array.Empty<byte>());
        }

        public IngredientModel Model(string name)
        {
            foreach (var item in Models) if (item.Name == name) return item;
            throw new KeyNotFoundException(name);
        }

        public IngredientTile Tile(string name)
        {
            foreach (var item in Tiles) if (item.Name == name) return item;
            throw new KeyNotFoundException(name);
        }

        public IngredientSound Sound(string name)
        {
            foreach (var item in Sounds) if (item.Name == name) return item;
            throw new KeyNotFoundException(name);
        }
    }
}

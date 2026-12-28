using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // The light, the air, the weather and the open water of one mounted
    // island. Every surface reads them as global facts, so this is the only
    // place that sets them. FrameFacts decides the values.
    internal sealed class SeaAndSky : IDisposable
    {
        static readonly int Skins = Shader.PropertyToID("_LabSkinRate");
        static readonly int Glow = Shader.PropertyToID("_LabGlow");
        static readonly int Gather = Shader.PropertyToID("_LabGather");
        static readonly int Stand = Shader.PropertyToID("_LabStand");
        static readonly int DomeMap = Shader.PropertyToID("_LabDome");
        static readonly int AirGrid = Shader.PropertyToID("_LabAirGrid");
        static readonly int Coast = Shader.PropertyToID("_LabCoast");
        static readonly int Ripple = Shader.PropertyToID("_LabRipple");
        static readonly int Bed = Shader.PropertyToID("_LabGround");
        static readonly int Noise = Shader.PropertyToID("_LabNoise");
        static readonly int Shade = Shader.PropertyToID("_LabShelter");
        readonly int[] names = new int[FrameFacts.Rates];
        readonly Vector4[] rates = new Vector4[FrameFacts.Scans];
        readonly Vector4[] stands = new Vector4[ContactShade.Most];
        readonly CommandBuffer paint = new CommandBuffer { name = "Sky" };
        readonly GraphicsBuffer air;
        readonly Material dome;
        Material sea;
        Mesh open;
        readonly RenderTexture[] skies = new RenderTexture[2];
        readonly List<Object> owned = new List<Object>();
        readonly Swell swell;
        readonly Waters waters;
        readonly Climate climate;
        Renderer falling;
        readonly ulong seed;
        Point painted, painting;
        // What the drawing of the sky reads, as it was when the drawing began.
        static readonly int[] Lit = { FrameFacts.Sun, FrameFacts.Key, FrameFacts.Up, FrameFacts.Side, FrameFacts.Down, FrameFacts.Wet, FrameFacts.Deck };
        readonly Vector4[] held = new Vector4[Lit.Length];
        int strip = -1, strips, shown;
        double started;
        float soaked = -1;
        double last;

        public readonly FrameFacts Facts = new FrameFacts();
        static readonly int Awning = Shader.PropertyToID("_LabAwning");
        static readonly int Keel = Shader.PropertyToID("_LabKeel");

        public void Canopy(in BoatPose boat, in TenderRig hull)
        {
            Facts.ShelterLaunch(boat, hull);
            Shader.SetGlobalVector(Awning, Read(Facts.Values[FrameFacts.Awning]));
            Shader.SetGlobalVector(Keel, Read(Facts.Values[FrameFacts.Keel]));
        }
        readonly EyeLight sight;
        readonly WaterSight outlook;
        public Material Sky { get; }
        public Material Ground { get; }
        // What the hills hide from here.
        internal Skyline Land { get; private set; }
        public Vector3 Toward => Read(Facts.Values[FrameFacts.Sun]);

        // Nothing is here before Steps are done. Whoever stops halfway disposes of it.
        public SeaAndSky(IIsland island)
        {
            climate = island.Climate;
            sight = new EyeLight(island);
            outlook = new WaterSight(island);
            seed = island.Seed;
            swell = Swell.For(island);
            waters = Waters.For(island);
            for (int i = 0; i < names.Length; i++) names[i] = Shader.PropertyToID(FrameFacts.Names[i]);
            try
            {
                dome = Own(DistrictView.MakeMaterial("LabyrinthDome"));
                Sky = Own(DistrictView.MakeMaterial("LabyrinthSky"));
                Ground = Own(DistrictView.MakeMaterial("LabyrinthGround"));
                var grid = SkyRefresh.AirGrid();
                air = new GraphicsBuffer(GraphicsBuffer.Target.Index, grid.Length, sizeof(ushort));
                air.SetData(grid);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public IEnumerable<object> Steps(IIsland island, IReadOnlyList<Chunk> prepared, Transform root, IngredientLibrary art,
                                         WaterDrawing water, DistrictMeshes meshes, Woods woods = null)
        {
            Facts.Moor(island.Port.Harbor);
            if (island.Port.Harbor.Davits)
                Shader.SetGlobalTexture("_LabBilge", Map("Cutter planks", TenderWaterline.Stations,
                    GraphicsFormat.R8G8_UNorm, TenderWaterline.Fit(art), TenderWaterline.Rows));
            // The anchored hull stays in one place for this entire island.
            int name = Array.IndexOf(FrameFacts.Names, "_LabHold");
            for (int i = FrameFacts.Hold; i <= FrameFacts.Levels; i++)
                Shader.SetGlobalVector(FrameFacts.Names[name++], Read(Facts.Values[i]));
            var stream = Own(DistrictView.MakeMaterial("LabyrinthStream"));
            var cobble = Own(DistrictView.MakeMaterial("LabyrinthCobble"));

            const GraphicsFormat bytes = GraphicsFormat.R8G8B8A8_UNorm;
            var ripple = Own(new Texture2D(NatureTiles.Ripple, NatureTiles.Ripple, bytes, TextureCreationFlags.MipChain));
            ripple.name = "Ripples";
            ripple.wrapMode = TextureWrapMode.Repeat;
            ripple.filterMode = FilterMode.Trilinear;
            ripple.anisoLevel = 8;
            var weather = art.Load("weather").Surfaces[0];
            var mips = new SurfaceMips(false);
            foreach (bool ready in mips.Run(weather, false))
            {
                if (ready) ripple.SetPixelData(mips.Bytes, mips.Level);
                yield return "ripples";
            }
            ripple.Apply(false, true);
            Shader.SetGlobalTexture(Ripple, ripple);

            const int n = NatureTiles.Billow;
            var noise = Own(new Texture3D(n, n, n, bytes, TextureCreationFlags.MipChain));
            noise.name = "Billows";
            noise.wrapMode = TextureWrapMode.Repeat;
            noise.filterMode = FilterMode.Trilinear;
            foreach (bool _ in mips.Run(weather, true)) yield return "clouds";
            noise.SetPixelData(NatureTiles.Stack(mips.Bytes), 0);
            noise.Apply(true, true);
            dome.SetTexture(Noise, noise);
            yield return "clouds";

            var field = new ushort[Swell.Side * Swell.Side * 4];
            if (swell.Charted)
                for (int i = 0; i < Swell.Side * Swell.Side; i++)
                {
                    swell.Copy(i, out float lag, out float deep, out float share, out float beach);
                    field[4 * i] = Mathf.FloatToHalf(lag);
                    field[4 * i + 1] = Mathf.FloatToHalf(deep);
                    field[4 * i + 2] = Mathf.FloatToHalf(share);
                    field[4 * i + 3] = Mathf.FloatToHalf(beach);
                }
            Shader.SetGlobalTexture(Coast, Map("Coast", Swell.Side, GraphicsFormat.R16G16B16A16_SFloat, field));
            yield return "coast";
            if (island is ILayeredIsland charted)
            {
                float texel = 1f / (SurveyGrid.Step * Swell.Side);
                var origin = charted.Frame.ToGeographic(default);
                Point north = charted.Frame.North, east = north.Right;
                Facts.Values[FrameFacts.Field] = new System.Numerics.Vector4(east.X, east.Z, north.X, north.Z) * texel;
                Facts.Values[FrameFacts.FieldTo] = new System.Numerics.Vector4(origin.X * texel + .5f, origin.Z * texel + .5f, 0, 0);
            }

            GroundHeights heights = null;
            foreach (var grown in GroundHeights.Steps(prepared)) { heights = grown; yield return "land and sea bed"; }
            var halves = new ushort[heights.Metres.Length];
            for (int i = 0; i < halves.Length; i++) halves[i] = Mathf.FloatToHalf(heights.Metres[i]);
            Shader.SetGlobalTexture(Bed, Map("Land and sea bed", GroundHeights.Size, GraphicsFormat.R16_SFloat, halves));
            Facts.Values[FrameFacts.Bed] = new System.Numerics.Vector4(heights.Scale.X, heights.Scale.Z, heights.Offset.X, heights.Offset.Z);

            yield return "land and sea bed";
            Land = new Skyline(heights);
            yield return "hills";
            DistrictShade cover = null;
            foreach (var grown in DistrictShade.Steps(island, prepared, woods)) { cover = grown; yield return "ground shelter"; }
            Shader.SetGlobalTexture(Shade, Map("Ground shelter", DistrictShade.Size, GraphicsFormat.R8_UNorm, cover.Cover));
            Facts.Values[FrameFacts.Shelter] = new System.Numerics.Vector4(cover.Scale.X, cover.Scale.Z, cover.Offset.X, cover.Offset.Z);

            yield return "ground shelter";
            Wide(SceneQuality.At(SceneQuality.Default).Sky);
            for (int i = 0; i < Surfaces.Count; i++) Scan(i, Surfaces.Metres((Skin)i), Surfaces.Relief((Skin)i), i);
            // Scan scale, relief and layer belong to the mounted library.
            for (int i = 0; i < rates.Length; i++) rates[i] = Read(Facts.Values[FrameFacts.Rates + i]);
            Shader.SetGlobalVectorArray(Skins, rates);
            Open(Own(DistrictView.MakeMaterial("LabyrinthSea")));
            yield return "open sea";
            foreach (object _ in WaterMeshes.Open(water, root, stream, cobble, owned, meshes)) yield return "brooks";
            Fall(root, Own(DistrictView.MakeMaterial("LabyrinthFall")));
            yield return "weather";
        }

        // Only update on a change of resolution. The fourth component
        // narrows the filter without moving or resizing the material.
        public void ScanDetail(float recovery)
        {
            if (rates[0].w == recovery) return;
            for (int i = 0; i < rates.Length; ++i) rates[i].w = recovery;
            Shader.SetGlobalVectorArray(Skins, rates);
        }

        // Room for the sky, this many texels round. The next frame draws all of it.
        public void Wide(int texels)
        {
            if (skies[0] && skies[0].width == texels) return;
            for (int i = 0; i < skies.Length; i++)
            {
                if (skies[i]) { owned.Remove(skies[i]); skies[i].Release(); Object.Destroy(skies[i]); }
                var map = skies[i] = Own(new RenderTexture(texels, texels * 3 / 8, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear));
                map.name = "Sky " + i;
                map.useMipMap = true;
                map.autoGenerateMips = false;
                map.wrapModeU = TextureWrapMode.Repeat;
                map.wrapModeV = TextureWrapMode.Clamp;
                map.filterMode = FilterMode.Trilinear;
                if (!map.Create()) throw new InvalidOperationException("The browser cannot draw to half float textures.");
            }
            strip = -1;
        }

        T Own<T>(T made) where T : Object { owned.Add(made); return made; }

        Texture2D Map<T>(string name, int side, GraphicsFormat format, T[] data, int height = 0) where T : struct
        {
            var map = Own(new Texture2D(side, height == 0 ? side : height, format, TextureCreationFlags.None));
            map.name = name;
            map.wrapMode = TextureWrapMode.Clamp;
            map.filterMode = FilterMode.Bilinear;
            map.SetPixelData(data, 0);
            map.Apply(false, true);
            return map;
        }

        // One grid for all open water. The shader keeps it under the eye.
        void Open(Material material)
        {
            sea = material;
            SeaGrid.Build(out var points, out var faces, out var starts);
            var mesh = open = Own(new Mesh { name = "Open sea", indexFormat = IndexFormat.UInt32 });
            mesh.SetVertexBufferParams(points.Length, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3));
            mesh.SetVertexBufferData(points, 0, 0, points.Length);
            mesh.subMeshCount = SeaGrid.Parts;
            for (int i = 0; i < SeaGrid.Parts; i++)
                mesh.SetIndices(faces, starts[i], starts[i + 1] - starts[i], MeshTopology.Triangles, i, false);
            mesh.bounds = Everywhere;
            mesh.UploadMeshData(true);
        }

        // What moves in the water leaves marks on it.
        public WaterTrails Trails { get; private set; }
        public void Follow(IIsland island, WaterDrawing water, Transform root, Transform boat)
        {
            Trails = new WaterTrails(island, water, root, boat, owned);
            water.Release();
        }

        static readonly Bounds Everywhere = new Bounds(new Vector3(0, Harbor.Sea, 0), new Vector3(20000, 60, 20000));

        // Only the water before the camera that no wall hides, for this frame.
        void Float(Camera camera)
        {
            Vector3 at = camera.transform.position;
            int seen = outlook.Open(new System.Numerics.Vector3(at.x, at.y, at.z));
            if (seen == 0) return;
            var eye = camera.transform.eulerAngles;
            float high = Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad), wide = high * camera.aspect;
            var way = new RenderParams(sea)
            {
                camera = camera, worldBounds = Everywhere, receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off,
                lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off
            };
            for (int i = 0; i < SeaGrid.Parts; i++)
                if ((seen & 1 << i) != 0 && SeaGrid.Seen(i, eye.y * Mathf.Deg2Rad, -eye.x * Mathf.Deg2Rad, wide, high))
                    Graphics.RenderMesh(way, open, i, Matrix4x4.identity);
        }

        // One cloud of cards for all that falls. The shader keeps it round the eye.
        void Fall(Transform root, Material material)
        {
            FallGrid.Build(out var points, out var faces);
            var mesh = Own(new Mesh { name = "Falling", indexFormat = IndexFormat.UInt32 });
            mesh.SetVertexBufferParams(points.Length, new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3));
            mesh.SetVertexBufferData(points, 0, 0, points.Length);
            mesh.SetIndices(faces, MeshTopology.Triangles, 0, false);
            mesh.bounds = new Bounds(new Vector3(0, Harbor.Sea, 0), new Vector3(20000, 2000, 20000));
            mesh.UploadMeshData(true);
            var node = new GameObject("Falling");
            node.transform.SetParent(root, false);
            node.AddComponent<MeshFilter>().sharedMesh = mesh;
            falling = node.AddComponent<MeshRenderer>();
            falling.sharedMaterial = material;
            falling.shadowCastingMode = ShadowCastingMode.Off;
            falling.lightProbeUsage = LightProbeUsage.Off;
            falling.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        static Vector4 Read(System.Numerics.Vector4 v) => new Vector4(v.X, v.Y, v.Z, v.W);

        // How a scanned surface is laid: tiles a metre, relief, its layer.
        void Scan(int skin, float metres, float relief, int layer) =>
            Facts.Values[FrameFacts.Rates + skin] = new System.Numerics.Vector4(1 / metres, relief, layer, 0);

        public void Show(in Daylight light, Point wind, double seconds, Camera camera, float metresPerPixel)
        {
            Float(camera);
            // Ground drinks a shower in about a minute and dries in several.
            float past = Mathf.Clamp((float)(seconds - last), 0, 10);
            soaked = soaked < 0 || seconds < last ? light.Rain :
                Mathf.MoveTowards(soaked, light.Rain, past / (light.Rain > soaked ? 45 : 260));
            last = seconds;
            Point drift = CloudDrift.At(seed, seconds);
            float low = FrameFacts.Front(seed, seconds, light.Rain);
            Facts.Pass(light.Rain, low);
            float cover = Facts.Cover(climate, light.Rain, low);
            Facts.Weather(wind, (float)seconds, light.Rain, Mathf.Min(1, soaked * 1.3f), drift, cover);
            Facts.Light(light, climate.Humidity, cover);
            Vector3 eye = camera.transform.position;
            sight.Adapt(new System.Numerics.Vector3(eye.x, eye.y, eye.z), Facts, seconds);
            Facts.Values[FrameFacts.Swell] = new System.Numerics.Vector4(swell.Heading.X, swell.Heading.Z, FrameFacts.Sea(light.Rain),
                Facts.Under(waters, new System.Numerics.Vector3(eye.x, eye.y, eye.z), (float)seconds, light.Rain));
            // Between two drawings of the sky its clouds are slid along.
            Point moved = FrameFacts.Travel(painted, drift);
            Facts.Values[FrameFacts.Slide] = new System.Numerics.Vector4(moved.X, moved.Z, Mathf.Log(2048f / skies[0].width, 2),
                metresPerPixel);
            for (int i = 0; i < names.Length; i++) Shader.SetGlobalVector(names[i], Read(Facts.Values[i]));
            Shader.SetGlobalVector(Glow, Read(Facts.Values[FrameFacts.Glow]));
            var land = Facts.Values[FrameFacts.Land];
            falling.enabled = light.Rain > 0 || land.X * land.Z > 0 || land.Y * land.Z > 0;
            Paint(drift, seconds);
        }

        // After everybody has taken their place for this frame.
        public void Standing(ContactShade contacts)
        {
            Facts.Standing(contacts);
            Shader.SetGlobalVector(Gather, Read(Facts.Values[FrameFacts.Gather]));
            for (int i = 0; i < stands.Length; i++) stands[i] = Read(Facts.Values[FrameFacts.Stand + i]);
            Shader.SetGlobalVectorArray(Stand, stands);
        }

        // The sky costs too much for one frame. Draw it a strip at a time
        // behind the one on show, then change over.
        void Paint(Point drift, double seconds)
        {
            bool first = strip < 0;
            if (first) { strip = 0; strips = 0; }
            if (strip == 0)
            {
                if (!first) strips = SkyRefresh.Strips(strips, seconds - started);
                started = seconds;
                painting = drift;
                for (int i = 0; i < Lit.Length; i++) held[i] = Read(Facts.Values[Lit[i]]);
            }
            var target = skies[1 - shown];
            paint.Clear();
            paint.SetRenderTarget(target);
            int left = 0, right = target.width;
            if (!first)
            {
                left = SkyRefresh.Edge(target.width, strip, strips);
                right = SkyRefresh.Edge(target.width, strip + 1, strips);
                paint.EnableScissorRect(new Rect(left, 0, right - left, target.height));
                // Every strip belongs to the same moment of the clouds and of the
                // light. The last one meets the first again, and a change between
                // the two would stand in the sky as a seam.
                for (int i = 0; i < Lit.Length; i++) paint.SetGlobalVector(names[Lit[i]], held[i]);
            }
            int count = SkyRefresh.AirIndices(target.width, left, right, out int column);
            paint.SetGlobalVector(AirGrid, new Vector4(column, SkyRefresh.AirRows + 1,
                1f / SkyRefresh.AirColumns, 1f / SkyRefresh.AirRows));
            paint.DrawProcedural(air, Matrix4x4.identity, dome, 0, MeshTopology.Triangles, count, 1);
            if (!first)
            {
                paint.DisableScissorRect();
                foreach (int fact in Lit) paint.SetGlobalVector(names[fact], Read(Facts.Values[fact]));
            }
            Graphics.ExecuteCommandBuffer(paint);
            strip = first ? 0 : strip + 1;
            if (!first && strip < strips) return;
            strip = 0;
            target.GenerateMips();
            shown = 1 - shown;
            painted = painting;
            Shader.SetGlobalTexture(DomeMap, target);
        }

        public void Dispose()
        {
            paint.Release();
            air?.Dispose();
            foreach (var item in owned)
            {
                if (!item) continue;
                if (item is RenderTexture map) map.Release();
                Object.Destroy(item);
            }
            owned.Clear();
        }
    }
}

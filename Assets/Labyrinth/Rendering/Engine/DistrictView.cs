using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace Labyrinth.Rendering
{
    // Mount once per admitted chart, then feed interpolated observations. All
    // methods run on the main thread. Player retains camera position and look.
    public sealed class DistrictView : IDisposable
    {
        public const float VerticalFov = 1.17f;
        const float NearShadow = .088f, MiddleShadow = .282f;     // shares of the shadow distance
        static readonly int GlassDimensions = Shader.PropertyToID("_Tideglass");
        static readonly int MillWater = Shader.PropertyToID("_MillWater");
        readonly GameObject root;
        readonly Camera camera;
        readonly UniversalRenderPipelineAsset webPipeline;
        readonly float savedScale;
        readonly int savedSamples;
        readonly int savedShadowMap;
        SceneQuality quality = SceneQuality.At(SceneQuality.Default);
        readonly SceneDepth depth;
        int sceneWidth, sceneHeight, shadowSide, waited;
        readonly float savedFov, savedNear, savedFar;
        readonly CameraClearFlags savedClear;
        readonly Material savedSky;
        readonly SeaAndSky nature;
        readonly CoverView cover;
        readonly PropView props;
        readonly ScanTextures scans;
        readonly ForestView forest;
        readonly ScanMeshes parts;
        readonly Light savedSun, key;
        readonly DistrictTextures textures;
        readonly DistrictMeshes meshes;
        public readonly ContactShade Contacts = new ContactShade();
        readonly float chestFloor;
        readonly Harbor harbor;
        readonly Works works;
        readonly Climate climate;
        readonly Point north;
        readonly Transform boat, wheel, cargo, lid, ballast, barrel, pan, plate, slides, fruit, lever, drawbar;
        readonly Lift[] leaves = new Lift[4];
        readonly Quaternion runnerYaw;
        readonly Transform[] gallery = new Transform[Fittings.Mounts];
        readonly Mesh[] marks = new Mesh[Fittings.Marks];
        readonly MeshFilter[] seals = new MeshFilter[Fittings.Mounts];
        readonly ulong?[] displayed = new ulong?[Fittings.Mounts];
        readonly Vector3 axis;
        readonly Quaternion cofferYaw;
        readonly float plateY;
        PropPose lastFruit;
        LeverMotion handle;
        float leverDegrees = float.NaN, slideLift = float.NaN;
        bool disposed;

        public Material SurfaceMaterial { get; }
        public Mesh SpearMesh { get; }
        public Mesh[] Chattels { get; } = new Mesh[(int)Chattel.Count];
        public WheelMount Wheel { get; }
        public HuntScene Hunt { get; }      // null for a voyage from before runs
        public int MeshCount => meshes.Count;
        public int LampCount => meshes.Lamps;
        // Marks on the water: a foot or a fall, something in it, the launch.
        public void Strike(Point at, float y, float force, double now, float rain) => nature.Trails.Marks.Strike(at, y, force, now, rain);
        public void Dip(int id, Point at, float bottom, float height, float wide, double now, float rain) =>
            nature.Trails.Marks.Body(id, at, bottom, height, wide, now, rain);
        public void Sail(Point middle, Point velocity, double now, float rain)
        {
            nature.Trails.Marks.Hull(middle, velocity, now, rain);
            nature.Trails.Show();
        }
        public Transform Root => root.transform;
        public long Triangles => meshes.Triangles;

        public DistrictView(IIsland island, Camera camera, IngredientLibrary ingredients, IReadOnlyList<Chunk> prepared,
                            RunPlan plan = null, Func<Chunk, IEnumerable<Vector3>> repeat = null, MazeDrawing maze = null,
                            DistrictModels models = null, WaterDrawing water = null)
        {
            if (island == null) throw new ArgumentNullException(nameof(island));
            if (!camera) throw new ArgumentNullException(nameof(camera));
            if (ingredients == null) throw new ArgumentNullException(nameof(ingredients));
            if (prepared == null) throw new ArgumentNullException(nameof(prepared));
            if (prepared.Count == 0) throw new ArgumentException("Missing district geometry", nameof(prepared));
            var tiles = new DistrictTiles(ingredients);
            this.camera = camera;
            savedFov = camera.fieldOfView; savedNear = camera.nearClipPlane;
            savedFar = camera.farClipPlane; savedClear = camera.clearFlags;
            savedSky = RenderSettings.skybox; savedSun = RenderSettings.sun;
            harbor = new Harbor(island.Port.Landing);
            works = island.Works;
            climate = island.Climate;
            north = island.Frame.North;
            root = new GameObject("District " + island.Seed);
            root.SetActive(false);
            try
            {
                SurfaceMaterial = MakeMaterial("LabyrinthDistrict");
                textures = new DistrictTextures(SurfaceMaterial);
                scans = ScanTextures.For(ingredients);
                scans.Need();
                parts = ScanMeshes.For(ingredients);
                water = (water ?? new WaterDrawing(island, plan)).Finish();
                nature = new SeaAndSky(island, prepared, root.transform, ingredients, water, plan?.Woods ?? Woods.Old(island));
                if (plan != null) nature.Facts.Settle(Themes.Card(plan.Theme));
                meshes = new DistrictMeshes(SurfaceMaterial, tiles, new Pennants(harbor), island as ILayeredIsland)
                {
                    Ground = nature.Ground, Models = models
                };
                cover = new CoverView(island, plan, ingredients);
                props = new PropView(island, plan);
                key = Group("Sun and moon").gameObject.AddComponent<Light>();
                key.type = LightType.Directional;
                key.shadows = LightShadows.Soft;
                key.shadowStrength = 0.91f;
                key.shadowBias = 0.035f;
                key.shadowNormalBias = 0.34f;
                key.gameObject.AddComponent<UniversalAdditionalLightData>().softShadowQuality = SoftShadowQuality.Medium;
                if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
                {
                    pipeline.shadowDistance = quality.ShadowMetres;
                    // Sharp at the feet, whole trees across the village.
                    pipeline.shadowCascadeCount = 3;
                    pipeline.cascade3Split = new Vector2(NearShadow, MiddleShadow);
                    if (Application.platform == RuntimePlatform.WebGLPlayer)
                    {
                        webPipeline = pipeline;
                        savedScale = pipeline.renderScale;
                        savedSamples = pipeline.msaaSampleCount;
                        savedShadowMap = pipeline.mainLightShadowmapResolution;
                        FitViewport();
                        depth = new SceneDepth(camera);
                    }
                }

                SurfaceMaterial.SetVector(GlassDimensions, new Vector4(1 / (2 * Harbor.CargoHalfHeight),
                    Fittings.ElbowRadius, Harbor.RailRadius, Harbor.RailThickness));
                Wheel = District.Wheel(island);
                SurfaceMaterial.SetVector(MillWater, new Vector4(Wheel.Axle - Wheel.Radius + Wheel.Immersion,
                    Wheel.Immersion, Wheel.Radius, Wheel.Axle));
                axis = At(Wheel.Axis);
                var axle = At(Wheel.Center, Wheel.Axle);
                wheel = Group("Wheel");
                wheel.localPosition = axle;
                boat = Group("Landing boat");
                nature.Follow(island, water, root.transform, boat);
                for (int i = 0; i < prepared.Count; ++i)
                {
                    var chunk = prepared[i] ?? throw new ArgumentException("Missing district mesh", nameof(prepared));
                    if (chunk.Group == 2) continue; // SeaAndSky draws all water.
                    if (chunk.Group > 3) throw new ArgumentException("Unknown district motion group");
                    Transform parent = chunk.Group == 1 ? boat : chunk.Group == 3 ? wheel : root.transform;
                    // The launch vertices have global Y. The wheel arrives in
                    // absolute coordinates, translated back under its own axle.
                    Vector3 offset = chunk.Group == 3 ? -axle : Vector3.zero;
                    int lamps = meshes.Lamps;
                    var levels = models?.Take(chunk);
                    var pieces = levels == null ? null : meshes.Upload("Land " + i, levels);
                    if (pieces != null) meshes.PlaceLights(chunk, parent, offset);
                    var mesh = pieces == null ? meshes.Upload(chunk, parent, offset) : null;
                    void Place(Vector3 at)
                    {
                        if (pieces != null) meshes.Place(pieces, parent, at, chunk.CastsShadow);
                        else meshes.Place(mesh, parent, at, chunk.CastsShadow);
                    }
                    Place(offset);
                    if (repeat == null) continue;
                    int lit = meshes.Lamps;
                    foreach (var shift in repeat(chunk))
                    {
                        Place(offset + shift);
                        meshes.RepeatLamps(lamps, lit, parent, shift);
                    }
                }

                leaves[0] = new Lift(this, island, "Outer shutter", works.Entrance, GateSize.Outer);
                var transfer = District.HasGuideSockets(island) ?
                    meshes.Upload("Transfer wheels", Fittings.TransferWheel()) : null;
                leaves[1] = new Lift(this, island, "Lock", works.Lock, GateSize.Grille, transfer);
                leaves[2] = new Lift(this, island, "Return grille", works.Shortcut, GateSize.Grille, transfer);
                leaves[3] = new Lift(this, island, "Waterworks", works.Sluice, GateSize.Sluice);
                ballast = Part("Ballast", Fittings.Ballast(island.Sample(works.Ballast).Moisture), default);
                barrel = Part("Cask", Fittings.Barrel(), default);
                fruit = Part("Apple", Fittings.Apple(), default);
                fruit.gameObject.SetActive(false);
                var bed = island.Sample(works.Plate);
                pan = Part("Ballast pan", Fittings.Pan(true, island.Sample(works.Pan).Moisture), default);
                plate = Part("Scale", Fittings.Pan(false, bed.Moisture), default);
                runnerYaw = Yaw((works.Pan - works.Ballast).Yaw);
                pan.localRotation = runnerYaw;
                plate.localRotation = Yaw(works.Sluice.Outward.Yaw);
                slides = meshes.Place(meshes.Upload("Scale draw irons", Fittings.DrawIrons()), plate, default);
                plateY = bed.Y;
                lever = Part("Return lever", Fittings.Lever(),
                             At(works.Latch, island.Sample(works.Latch).Y + District.LeverPivot));
                drawbar = Part("Return lever", Fittings.Drawbar(), lever.localPosition);
                drawbar.localRotation = Yaw(works.Sluice.Outward.Yaw);
                ShowLever(0, Array.Empty<PlayContact>());
                ShowPlates(0, 0);
                ShowBallast(works.Ballast, works.Lock.Base + Fittings.PanTop, 0);
                ShowBarrel(works.Barrel, island.Sample(works.Barrel).Y, 0);

                chestFloor = island.Sample(works.Chest).Y;
                var basePoint = At(works.Chest, chestFloor);
                cofferYaw = Yaw(works.Sluice.Outward.Yaw);
                Part("Coffer", Fittings.Coffer(false), basePoint).localRotation = cofferYaw;
                Point hinge = Chest.Hinge(works);
                lid = Part("Hinged hood", Fittings.Coffer(true), At(hinge, basePoint.y + Chest.Rim));
                ShowChest(0);
                SpearMesh = meshes.Upload("Hired spear", Fittings.Spear());
                for (int i = 0; i < Chattels.Length; i++) Chattels[i] = meshes.Upload("Chattel " + (Chattel)i, Fittings.Daily((Chattel)i));
                var glass = meshes.Upload("Tideglass", Fittings.Tideglass());
                cargo = meshes.Place(glass, root.transform, basePoint + Vector3.up * Chest.Rest);
                for (int i = 0; i < marks.Length; ++i)
                    marks[i] = meshes.Upload("Maker's seal " + i, Fittings.Seal(i));
                for (int i = 0; i < gallery.Length; ++i)
                {
                    Point rack = harbor.Ship + Fittings.Mount(i);
                    gallery[i] = meshes.Place(glass, root.transform, At(rack, Harbor.Deck + Fittings.Shelf));
                    seals[i] = meshes.Place(marks[0], root.transform,
                        At(rack + new Point(0.37f, 0), Harbor.Deck + 0.403f)).GetComponent<MeshFilter>();
                    gallery[i].gameObject.SetActive(false);
                    seals[i].gameObject.SetActive(false);
                }
                forest = new ForestView(island, plan?.Woods ?? Woods.Old(island), ingredients, depth != null);
                MazeStoneMap.Show(plan, island);
                if (plan != null) Hunt = new HuntScene(plan, island, meshes, SurfaceMaterial, root.transform, maze);
                meshes.Finish();

                camera.fieldOfView = VerticalFov * Mathf.Rad2Deg;
                camera.nearClipPlane = 0.052f;
                camera.farClipPlane = Mathf.Max(savedFar, 6000);
                camera.clearFlags = CameraClearFlags.Skybox;
                RenderSettings.skybox = nature.Sky;
                RenderSettings.sun = key;
                Show(0, 0, 0, default, 0);
                root.SetActive(true);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal static Material MakeMaterial(string resource)
        {
            var source = Resources.Load<Material>("Labyrinth/" + resource);
            if (!source || !source.shader || !source.shader.isSupported)
                throw new InvalidOperationException("Missing or unsupported URP shader " + resource);
            return new Material(source) { name = resource };
        }

        Transform Group(string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(root.transform, false);
            return group;
        }

        Transform Part(string name, Fittings part, Vector3 at) =>
            meshes.Place(meshes.Upload(name, part), root.transform, at);

        // The windlass stays on its bearings. The two blocks and the
        // lower ends of all four lines travel with the leaf. No solver,
        // accumulated angle or mesh update is needed between snapshots.
        sealed class Lift
        {
            readonly Hoist hoist;
            readonly Transform leaf, lines, shaft, left, right, roller, transfer;
            readonly Quaternion bearing;
            readonly int side;
            float shown = -1, paid = -1;
            public float Depth => hoist.Depth;

            public Lift(DistrictView view, IIsland island, string name, Portal portal, GateSize size, Mesh wheelPair = null)
            {
                hoist = new Hoist(island, portal, size);
                var mount = view.Part(name, Fittings.Bearings(hoist), At(portal.Center, portal.Base));
                mount.localRotation = Yaw(portal.Outward.Yaw);
                var meshes = view.meshes;
                leaf = meshes.Place(meshes.Upload(name, Fittings.Leaf(hoist)), mount, default);
                shaft = meshes.Place(meshes.Upload(name, Fittings.Windlass(hoist)), mount,
                    new Vector3(0, hoist.Axle, Hoist.Drum));
                var pin = Vector3.up * hoist.Pin;
                lines = meshes.Place(meshes.Upload(name, Fittings.Lines(hoist)), leaf, pin);
                var wheel = meshes.Upload(name, Fittings.Sheave(hoist));
                left = meshes.Place(wheel, leaf, pin - Vector3.right * hoist.Arm);
                right = meshes.Place(wheel, leaf, pin + Vector3.right * hoist.Arm);
                if (hoist.Follower)
                {
                    var spindle = hoist.Spindle;
                    roller = meshes.Place(meshes.Upload(name, Fittings.Follower()), mount,
                        new Vector3(spindle.X, spindle.Y, spindle.Z));
                }
                if (wheelPair != null && District.TransferSeat(island.Works, portal, out side, out int face))
                {
                    bearing = Yaw((portal.Outward * face).Yaw);
                    transfer = meshes.Place(wheelPair, view.root.transform, At(
                        District.TransferPin(portal, side, face), portal.Base + District.TransferHeight));
                }
                Show(0);
            }

            public void Show(float lift, float shortcut = 0)
            {
                if (transfer != null && paid != shortcut)
                {
                    paid = shortcut;
                    transfer.localRotation = bearing * Quaternion.AngleAxis(
                        District.TransferAngle(shortcut, side) * Mathf.Rad2Deg, Vector3.forward);
                }
                if (shown == lift) return;
                shown = lift;
                leaf.localPosition = Vector3.up * lift;
                if (roller != null)
                    roller.localRotation = Quaternion.AngleAxis(lift / Hoist.Roller * Mathf.Rad2Deg, Vector3.right);
                lines.localScale = new Vector3(1, hoist.Free(lift), 1);
                shaft.localRotation = Quaternion.AngleAxis(hoist.Turn(lift) * Mathf.Rad2Deg, Vector3.right);
                left.localRotation = Quaternion.AngleAxis(hoist.Roll(lift, -1) * Mathf.Rad2Deg, Vector3.forward);
                right.localRotation = Quaternion.AngleAxis(hoist.Roll(lift, 1) * Mathf.Rad2Deg, Vector3.forward);
            }
        }

        static Vector3 At(Point at, float y = 0) => new Vector3(at.X, y, at.Z);
        static Quaternion Yaw(float radians) => Quaternion.AngleAxis(radians * Mathf.Rad2Deg, Vector3.up);

        public double WheelAngle(double seconds) => Wheel.Angle(seconds);

        void FitViewport()
        {
            int width = camera.pixelWidth, height = camera.pixelHeight;
            if (sceneWidth == width && sceneHeight == height) return;
            sceneWidth = width;
            sceneHeight = height;
            webPipeline.renderScale = Mathf.Min(savedScale, SceneResolution.Scale(width, height, quality.Pixels));
        }

        public void Quality(int level)
        {
            if (!webPipeline) return;
            quality = SceneQuality.At(level);
            webPipeline.shadowDistance = quality.ShadowMetres;
            webPipeline.msaaSampleCount = quality.Samples;
            scans.Widest = quality.Scan;
            nature.Wide(quality.Sky);
            sceneWidth = 0;
            FitViewport();
        }

        public void Show(int phase, int clock, double seconds, Point wind, float rain) =>
            Show(harbor.Boat(phase), clock, seconds, wind, rain);

        public void Show(Point boat, float clock, double seconds, Point wind, float rain, Ride ride = default)
        {
            if (disposed) throw new ObjectDisposedException(nameof(DistrictView));
            if (webPipeline) FitViewport();
            var light = new Daylight(clock, north, climate, rain);
            if (!forest.Settle(3)) parts.Share(scans, 3);
            nature.Show(light, wind, seconds, camera);
            // The launch keeps its heights in the world, so it turns about its deck.
            var tilt = Quaternion.Euler(-ride.Pitch * Mathf.Rad2Deg, 0, -ride.Roll * Mathf.Rad2Deg);
            var pivot = new Vector3(0, Harbor.Deck, 0);
            this.boat.localPosition = At(boat, ride.Heave) + pivot - tilt * pivot;
            this.boat.localRotation = tilt;
            wheel.localRotation = Quaternion.AngleAxis((float)(WheelAngle(seconds) % (2 * Math.PI)) *
                                                      Mathf.Rad2Deg, axis);
            // The shaders take the colour of the light from the same facts.
            // This light only casts the shadows.
            Vector3 toward = nature.Toward;
            key.transform.rotation = Quaternion.LookRotation(-toward, toward.y > 0.93f ? Vector3.forward : Vector3.up);
            key.intensity = light.KeyIntensity;
            if (webPipeline)
            {
                int side = quality.ShadowSide(toward.y, shadowSide);
                if (side != shadowSide) webPipeline.mainLightShadowmapResolution = shadowSide = side;
            }
            var eye = camera.transform.position;
            Contacts.Begin(new System.Numerics.Vector3(eye.x, eye.y, eye.z));
            Contacts.Load(works.Chest, chestFloor, works.Sluice.Outward.Yaw, Chest.Half.X, Chest.Half.Z, true);
            meshes.ShowMeadow(eye);
            meshes.ShowLand(nature.Land, eye, toward, quality.ShadowMetres);
            meshes.ShowSprigs(eye, nature.Land);
            forest.Show(camera, toward, quality.ShadowMetres, NearShadow, MiddleShadow);
            meshes.ShowLevels(eye, Levels.Focus(camera.fieldOfView * Mathf.Deg2Rad,
                Mathf.RoundToInt(camera.pixelHeight * (webPipeline ? webPipeline.renderScale : 1))));
            if (Levels.Spare(Time.unscaledDeltaTime, ref waited)) meshes.MakeLevels(.001);
            meshes.LightLanterns(1 - light.Day * (1 - 0.28f * light.Rain), camera);
        }

        public float SillDepth(int index) => leaves[index].Depth;

        public void ShowMechanisms(float entrance, float gate, float shortcut, float sluice)
        {
            leaves[0].Show(entrance);
            leaves[1].Show(gate, shortcut);
            leaves[2].Show(shortcut, shortcut);
            leaves[3].Show(sluice);
            if (slideLift == sluice) return;
            slideLift = sluice;
            slides.localPosition = Vector3.forward * Fittings.PlateDraw(sluice);
        }

        public void ShowPlates(float panDepression, float plateDepression)
        {
            pan.localPosition = At(works.Pan, works.Lock.Base + Fittings.PanTop - panDepression);
            plate.localPosition = At(works.Plate, plateY + Fittings.PanTop - plateDepression);
        }

        public void ShowLever(ulong tick, IReadOnlyList<PlayContact> contacts)
        {
            float degrees = handle.Degrees(tick, works.Latch, contacts);
            if (degrees == leverDegrees) return;
            leverDegrees = degrees;
            lever.localRotation = drawbar.localRotation * Quaternion.AngleAxis(-degrees, Vector3.right);
            drawbar.localPosition = lever.localPosition + At(works.Sluice.Outward * Fittings.Throw(degrees));
        }

        public void ShowChest(int lidTicks) => lid.localRotation = cofferYaw *
            Quaternion.AngleAxis(Chest.LidAngle(lidTicks) * Mathf.Rad2Deg, Vector3.right);

        public void ShowContacts()
        {
            textures.ShowContacts(SurfaceMaterial, meshes.Plain, Contacts);
            nature.Standing(Contacts);
            cover.Show(camera, Contacts);
            props.Show(camera, parts);
        }

        public void ShowBallast(Point at, float bottom, float yaw)
        {
            ballast.SetPositionAndRotation(At(at, bottom), runnerYaw * Yaw(yaw));
            Contacts.Load(at, bottom, yaw, Foundations.BallastHalf, Foundations.BallastHalf, true);
        }

        public void ShowBarrel(Point at, float bottom, float yaw)
        {
            barrel.SetPositionAndRotation(At(at, bottom), Yaw(yaw));
            Contacts.Load(at, bottom, yaw, Foundations.CaskRadius, Foundations.CaskRadius, false);
        }

        public void ShowFruit(in PropPose pose)
        {
            if (pose.Visible == lastFruit.Visible && (!pose.Visible || pose.At.Equals(lastFruit.At) &&
                pose.Bottom == lastFruit.Bottom && pose.Yaw == lastFruit.Yaw)) return;
            if (pose.Visible) fruit.SetPositionAndRotation(At(pose.At, pose.Bottom), Yaw(pose.Yaw));
            if (pose.Visible != lastFruit.Visible) fruit.gameObject.SetActive(pose.Visible);
            lastFruit = pose;
        }

        public void ShowCargo(Point at, float bottom, float yaw, bool visible = true)
        {
            cargo.SetPositionAndRotation(At(at, bottom), Yaw(yaw));
            if (cargo.gameObject.activeSelf != visible) cargo.gameObject.SetActive(visible);
        }

        public void ShowTrophies(IReadOnlyList<ulong> earlierVoyages) => ShowTrophies(earlierVoyages, false);

        // For a full ordered hold, withhold its newest entry while that very
        // same item still rests in the jaws of the cradle.
        public void ShowTrophies(IReadOnlyList<ulong> ordered, bool currentInCradle)
        {
            int start = Fittings.FirstTrophy(ordered.Count, currentInCradle);
            int end = ordered.Count - (currentInCradle ? 1 : 0);
            for (int i = 0; i < gallery.Length; ++i)
            {
                ulong? id = start + i < end ? ordered[start + i] : (ulong?)null;
                if (displayed[i] == id) continue;
                displayed[i] = id;
                gallery[i].gameObject.SetActive(id.HasValue);
                seals[i].gameObject.SetActive(id.HasValue);
                if (!id.HasValue) continue;
                gallery[i].localRotation = Yaw(Rules.Unit(id.Value, 94) * Mathf.PI / 3);
                seals[i].sharedMesh = marks[Fittings.Mark(id.Value)];
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (webPipeline)
            {
                webPipeline.renderScale = savedScale;
                webPipeline.msaaSampleCount = savedSamples;
                webPipeline.mainLightShadowmapResolution = savedShadowMap;
            }
            if (camera)
            {
                camera.fieldOfView = savedFov; camera.nearClipPlane = savedNear;
                camera.farClipPlane = savedFar; camera.clearFlags = savedClear;
            }
            if (nature != null && RenderSettings.skybox == nature.Sky) RenderSettings.skybox = savedSky;
            if (key && RenderSettings.sun == key) RenderSettings.sun = savedSun;
            if (root) { root.SetActive(false); Object.Destroy(root); }
            depth?.Dispose();
            meshes?.Dispose();
            forest?.Dispose();
            nature?.Dispose();
            cover?.Dispose();
            props?.Dispose();
            if (SurfaceMaterial) Object.Destroy(SurfaceMaterial);
            textures?.Dispose();
        }
    }
}

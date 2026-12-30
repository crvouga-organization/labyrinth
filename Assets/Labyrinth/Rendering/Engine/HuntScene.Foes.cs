using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using N3 = System.Numerics.Vector3;
using NQ = System.Numerics.Quaternion;
using Bone = Labyrinth.Rendering.Flesh.Bone;

namespace Labyrinth.Rendering
{
    // Draws the foes and what they leave behind. One mesh for each kind,
    // bent by the graphics card. A body is put away when its foe is gone and
    // handed to the next of its kind.
    public sealed partial class HuntScene
    {
        const float FoeRange = 78, BossRange = 120, FoeShade = 34, FoeFar = 20;

        sealed class Puppet
        {
            public FoeKind Kind;
            public GameObject Node;
            public SkinnedMeshRenderer Skin;
            public Transform[] Joints;
            public bool Bent;

            public void Pose(Vector3 at, Quaternion turn, Bone[] bones, bool bend = true)
            {
                Node.transform.SetPositionAndRotation(at, turn);
                if (!bend) return;
                Bent = true;
                for (int i = 0; i < Joints.Length; i++)
                {
                    ref readonly var b = ref bones[i];
                    Joints[i].SetLocalPositionAndRotation(V(b.At), new Quaternion(b.Turn.X, b.Turn.Y, b.Turn.Z, b.Turn.W));
                    var size = V(b.Size);
                    if (Joints[i].localScale != size) Joints[i].localScale = size;
                }
            }
        }

        readonly Mesh[] foeMeshes = new Mesh[(int)FoeKind.Count], foeFar = new Mesh[(int)FoeKind.Count];
        readonly FoeActor[] actors = new FoeActor[RunState.MostFoes];
        readonly Puppet[] puppets = new Puppet[RunState.MostFoes], chains = new Puppet[RunState.MostFoes];
        readonly List<Puppet> idle = new List<Puppet>();
        readonly Bone[] links = new Bone[FoesForms.ChainBones];
        readonly Vector3?[] heads = new Vector3?[Rules.Crew];
        readonly Mesh[] spores = new Mesh[3], heaves = new Mesh[3], spikes = new Mesh[3], ripples = new Mesh[4];
        static readonly float[] RippleAt = { 1.1f, 2.4f, 4.6f, 8 };
        Mesh shadow, gob, splash, web, slime, chain;
        IIsland land;
        Transform foeParent;

        IEnumerable<object> BuildFoes(IIsland island, DistrictMeshes meshes, Transform parent)
        {
            land = island;
            foeParent = parent;
            Mesh Take(string name, Flesh flesh) { var mesh = Cut(name, flesh); meshes.Own(mesh); return mesh; }
            bool Has(FoeKind kind) => foeMeshes[(int)kind] != null;
            foreach (var kind in FoesForms.Cast(plan))
            {
                foeMeshes[(int)kind] = Take(kind.ToString(), FoesForms.Grown(kind));
                foeFar[(int)kind] = Take(kind + " far off", FoesForms.Distant(kind));
                yield return null;
            }
            for (int i = 0; i < actors.Length; i++) actors[i] = new FoeActor();
            if (Has(FoeKind.Moth) || Has(FoeKind.FeverSac) || Has(FoeKind.PaleMother)) for (int i = 0; i < 3; i++) spores[i] = Take("Spores", FoesForms.Spores(i));
            if (Has(FoeKind.Rootmother)) for (int i = 0; i < 3; i++) { heaves[i] = Take("Heaving floor", FoesForms.Heave(i)); spikes[i] = Take("Roots", FoesForms.Uprush(i)); }
            if (Has(FoeKind.Carillon) || Has(FoeKind.BlindKing)) for (int i = 0; i < ripples.Length; i++) ripples[i] = Take("Ripple", FoesForms.Ripple(RippleAt[i]));
            if (Has(FoeKind.PaleMother)) { shadow = Take("Falling shadow", FoesForms.Shadow()); gob = Take("Gob", FoesForms.Gob()); splash = Take("Splash", FoesForms.Splash()); slime = Take("Slime", FoesForms.Slime()); }
            if (Has(FoeKind.Weaver)) web = Take("Web", FoesForms.Web());
            if (Has(FoeKind.Tethered)) chain = Take("Chain", FoesForms.Chain());
            yield return null;
            if (!Has(FoeKind.Lurker)) yield break;
            foreach (var den in plan.Lairs)
            {
                if (den.Kind != FoeKind.Lurker) continue;
                Point at = den.At;
                float y = island.Sample(at).Y;
                foreach (var pool in FoesForms.SumpSteps((x, z) => island.Sample(at + new Point(x, z)).Y - y,
                    plan.Seed + (ulong)Mathf.RoundToInt(at.X * 8)))
                {
                    if (pool != null) meshes.Place(Take("Eel water", pool), parent, At(at, y), shadows: false);
                    yield return null;
                }
            }
        }

        // Vertices as the actors' shader wants them: family in alpha, metres
        // of cloth, and which body's surface it is as a negative number.
        static Mesh Cut(string name, Flesh flesh)
        {
            int count = flesh.Corners.Length;
            var at = new Vector3[count];
            var normals = new Vector3[count];
            var dyes = new Color32[count];
            var cloth = new Vector4[count];
            var weights = new BoneWeight[count];
            for (int i = 0; i < count; i++)
            {
                ref readonly var c = ref flesh.Corners[i];
                int family = (int)c.Hide & 7, body = (int)c.Hide >> 3;
                at[i] = V(c.At);
                normals[i] = V(c.Normal);
                dyes[i] = new Color32((byte)(c.Dye >> 16), (byte)(c.Dye >> 8), (byte)c.Dye, (byte)family);
                // An open flame, which burns by day, is a cut of its own. Boards
                // of a real chest carry the scan that clads them.
                cloth[i] = body == 0 ? c.Hide == Labyrinth.Rendering.Hide.Glow ? new Vector4(0, 0, 0, 52f / 255) : new Vector4(0, Finishes.Of((int)c.Hide, 0, false, (byte)(c.Dye >> 16), (byte)(c.Dye >> 8), (byte)c.Dye) / 255f, 0, 0) : new Vector4(c.Cloth.X, c.Cloth.Y, -body, 0);
                weights[i] = new BoneWeight { boneIndex0 = c.One, weight0 = 1 - c.Share, boneIndex1 = c.Two, weight1 = c.Share };
            }
            var bind = new Matrix4x4[flesh.Joints.Length];
            for (int i = 0; i < bind.Length; i++) bind[i] = Matrix4x4.Translate(-V(flesh.Joints[i]));
            var mesh = new Mesh { name = name, indexFormat = count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = at;
            mesh.normals = normals;
            mesh.colors32 = dyes;
            mesh.SetUVs(0, cloth);
            mesh.triangles = flesh.Indices;
            if (bind.Length > 1) { mesh.bindposes = bind; mesh.boneWeights = weights; }
            mesh.RecalculateBounds();
            return mesh;
        }

        Puppet Dress(FoeKind kind, Mesh mesh, int joints, float reach)
        {
            int found = idle.FindIndex(x => x.Kind == kind);
            if (found >= 0)
            {
                var old = idle[found];
                idle.RemoveAt(found);
                old.Node.SetActive(true);
                return old;
            }
            var node = new GameObject(mesh.name);
            node.transform.SetParent(foeParent, false);
            var puppet = new Puppet { Kind = kind, Node = node, Joints = new Transform[joints], Skin = node.AddComponent<SkinnedMeshRenderer>() };
            for (int i = 0; i < joints; i++)
            {
                puppet.Joints[i] = new GameObject("Joint").transform;
                puppet.Joints[i].SetParent(node.transform, false);
            }
            var skin = puppet.Skin;
            skin.sharedMesh = mesh;
            skin.sharedMaterial = material;
            skin.bones = puppet.Joints;
            skin.rootBone = node.transform;
            skin.quality = SkinQuality.Bone2;
            skin.localBounds = new Bounds(Vector3.up * (reach * .4f), Vector3.one * (reach * 2.6f));
            skin.receiveShadows = true;
            skin.lightProbeUsage = LightProbeUsage.Off;
            skin.reflectionProbeUsage = ReflectionProbeUsage.Off;
            skin.skinnedMotionVectors = false;
            return puppet;
        }

        readonly List<HoundStep> pads = new List<HoundStep>(8);
        public IReadOnlyList<HoundStep> Footfalls => pads;

        public N3? Torso(int index) => index > 0 && index < actors.Length ? actors[index]?.Torso : null;

        void ShowFoes(RunState before, RunState run, float alpha, float time, Vector3 eye, float dt, ContactShade contacts)
        {
            pads.Clear();
            // An older run's Hunter is still one of the island's animals.
            for (int i = plan.Edition < 2 ? 1 : 0; i < actors.Length; i++)
            {
                if (i >= run.FoeCount) { Hide(puppets, i); actors[i].Forget(); continue; }
                ref readonly var foe = ref run.Foes[i];
                var mesh = foeMeshes[(int)foe.Kind];
                float range = Foes.Boss(foe.Kind) ? BossRange : FoeRange;
                float away = (At(foe.At, foe.Y) - eye).sqrMagnitude;
                if (mesh == null || away > range * range) { Hide(puppets, i); actors[i].Forget(); continue; }
                var last = i < before.FoeCount ? before.Foes[i] : foe;
                float ground = foe.Kind is FoeKind.Crawler or FoeKind.Weaver or FoeKind.BlindKing ? land.Sample(foe.At).Y : foe.Y;
                N3? prey = foe.Target >= 0 && heads[foe.Target] is Vector3 head ? new N3(head.x, head.y, head.z) : FoeActor.Heard(foe, run.Minds[i], run);
                var puppet = puppets[i];
                if (puppet != null && puppet.Kind != foe.Kind) { Hide(puppets, i); puppet = null; }
                // In no picture and no shadow of the last frame, nothing needs to
                // bend. In the distance every other frame is plenty.
                bool bend = puppet == null || !puppet.Bent || puppet.Skin.isVisible && (away < FoeFar * FoeFar || (Time.frameCount + i) % 2 == 0);
                // A nearby hound can be heard behind the listener. Its
                // joints matter even if its mesh need not be uploaded.
                bool hear = foe.Kind == FoeKind.Hound && away < 16 * 16 &&
                    (actors[i].MidStride || !foe.At.Equals(last.At) || foe.Yaw != last.Yaw);
                if (!actors[i].Show(i, last, foe, run.Minds[i], ground, alpha, time, dt, prey,
                    bend || hear, land, hear ? pads : null, run.Ticks - before.Ticks)) { Hide(puppets, i); continue; }
                if (puppet == null) puppet = puppets[i] = Dress(foe.Kind, mesh, actors[i].Bones.Length, actors[i].Flesh.Reach);
                bool wasFar = puppet.Skin.sharedMesh == foeFar[(int)foe.Kind], far = away > (wasFar ? FoeFar - 2 : FoeFar) * (wasFar ? FoeFar - 2 : FoeFar);
                if (far != wasFar) puppet.Skin.sharedMesh = far ? foeFar[(int)foe.Kind] : mesh;
                var card = Foes.Card(foe.Kind);
                contacts.Body(actors[i].At, N3.Transform(N3.UnitZ, actors[i].Turn), card.Radius, card.Height);
                puppet.Pose(V(actors[i].At), Q(actors[i].Turn), actors[i].Bones, bend);
                var cast = Foes.Boss(foe.Kind) || away < FoeShade * FoeShade ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (puppet.Skin.shadowCastingMode != cast) puppet.Skin.shadowCastingMode = cast;
            }
            ShowChains(run);
            for (int i = 0; i < run.Perils.Length; i++) if (run.Perils[i].Kind != PerilKind.None) Show(run.Perils[i], i, alpha, time, eye);
        }

        void Hide(Puppet[] row, int i)
        {
            if (row[i] == null) return;
            row[i].Node.SetActive(false);
            row[i].Bent = false;
            idle.Add(row[i]);
            row[i] = null;
        }

        void ShowChains(RunState run)
        {
            for (int i = 0; i < chains.Length; i++)
            {
                int mate = i < run.FoeCount && run.Foes[i].Kind == FoeKind.Tethered && run.Foes[i].Alive ? run.Minds[i].Mate : 0;
                if (mate <= i || mate >= run.FoeCount || puppets[i] == null || puppets[mate] == null || puppets[mate].Kind != FoeKind.Tethered) { Hide(chains, i); continue; }
                N3 a = actors[i].Joint(FoesForms.Leash), b = actors[mate].Joint(FoesForms.Leash), mid = (a + b) * .5f;
                chains[i] ??= Dress(FoeKind.Count, chain, FoesForms.ChainBones, FoeRules.Chain);
                a -= mid; b -= mid;
                FoesForms.Hang(a, b, Mathf.Min(run.Foes[i].Y, run.Foes[mate].Y) - mid.Y, links);
                chains[i].Pose(V(mid), Quaternion.identity, links);
            }
        }

        void Show(in Peril h, int index, float alpha, float time, Vector3 eye)
        {
            Vector3 at = At(h.At, h.Y);
            if ((at - eye).sqrMagnitude > FoeRange * FoeRange) return;
            var card = Perils.Card(h.Kind);
            float age = h.Age - 1 + alpha, left = card.Span - age;
            if (age < 0) return;
            float come = Rules.Ease(Mathf.Clamp01(age / Mathf.Max(1, card.Warn))), size = h.Size > 0 ? h.Size : card.Size;
            void Lay(Mesh mesh, Vector3 where, float turn, Vector3 scale) { if (mesh) Draw(mesh, Matrix4x4.TRS(where, Turn(turn), scale)); }
            switch (h.Kind)
            {
                case PerilKind.Cloud:
                {
                    float thin = Mathf.Clamp01(left / 24);
                    for (int k = 0; k < 3; k++)
                    {
                        float breathe = 1 + .05f * Mathf.Sin(time * 1.3f + k * 2 + index);
                        float wide = size * Mathf.Lerp(.25f, 1, come) * breathe;
                        Lay(spores[k], at + Vector3.up * (.05f * Mathf.Sin(time * .9f + k)), time * (.35f - .3f * k) + k * 2 + index, new Vector3(wide, size * .9f * come * thin, wide));
                    }
                    break;
                }
                case PerilKind.Lane:
                {
                    int metres = Mathf.CeilToInt(size);
                    var way = Point.Forward(h.Yaw);
                    float up = Rules.Ease(Mathf.Clamp01((age - card.Warn) / 2.5f)) * Rules.Ease(Mathf.Clamp01(left / 4));
                    for (int k = 0; k < metres; k++)
                    {
                        // The floor lifts from her outwards, well before anything breaks it.
                        Point p = h.At + way * (k + .5f);
                        float y = land.Sample(p).Y, here = Mathf.Clamp01(age / card.Warn * 2.4f - 1.2f * k / metres);
                        float shake = left < card.Live ? 0 : .012f * Mathf.Sin(time * 47 + k * 2);
                        Lay(heaves[(k + index) % 3], At(p, y - .17f * (1 - here) - .1f * Mathf.Clamp01(1 - left / 4) + shake), h.Yaw, Vector3.one);
                        if (up > 0) Lay(spikes[(k * 2 + index) % 3], At(p, y - 1.5f * (1 - up)), h.Yaw + (k % 2) * Mathf.PI, Vector3.one);
                    }
                    break;
                }
                case PerilKind.Wave:
                {
                    float r = Perils.Front(h, age);
                    int k = 0;
                    while (k + 1 < ripples.Length && r > RippleAt[k] * 1.5f) k++;
                    float scale = r / RippleAt[k], tall = Mathf.Min(1, (size - r) / 1.2f + .15f);
                    Lay(ripples[k], at, index, new Vector3(scale, scale * Mathf.Max(.1f, tall), scale));
                    break;
                }
                case PerilKind.Drop:
                {
                    float fall = card.Warn - age;
                    if (fall > 0)
                    {
                        float wide = size * (.25f + .75f * come);
                        Lay(shadow, at, index, new Vector3(wide, 1, wide));
                        if (fall < 16) Lay(gob, at + Vector3.up * (fall * fall * .035f + fall * .12f), index + time * 3, Vector3.one * (size * .8f));
                    }
                    else { float burst = Rules.Ease(Mathf.Clamp01(-fall / 2.5f)); Lay(splash, at, index, new Vector3(size * (.4f + .6f * burst), size * burst, size * (.4f + .6f * burst))); }
                    break;
                }
                case PerilKind.Web: Lay(web, at, index * 1.3f, Vector3.one * (size * Mathf.Lerp(.15f, 1, come) * Mathf.Clamp01(left / 12))); break;
                case PerilKind.Slime:
                {
                    float wide = size * Mathf.Lerp(.3f, 1, come) * Rules.Ease(Mathf.Clamp01(left / 40));
                    Lay(slime, at, index * 2.1f, new Vector3(wide, Mathf.Min(1, wide), wide));
                    break;
                }
            }
        }

        static Vector3 V(N3 v) => new Vector3(v.X, v.Y, v.Z);
        static Quaternion Q(NQ q) => new Quaternion(q.X, q.Y, q.Z, q.W);
    }
}

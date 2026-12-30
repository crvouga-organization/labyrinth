using System;
using UnityEngine;
using UnityEngine.Rendering;
using N3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace Labyrinth.Motion
{
    // One person in the world. The whole figure keeps casting its shadow
    // while its owner sees only their own hands and sleeves.
    public sealed class BodyView : IDisposable
    {
        // Metres at which a face, and then a garment, stops being worth it.
        const float Near = 8, Middle = 24;
        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;

        readonly Crowd crowd;
        readonly GameObject root, spear, shade;
        readonly MeshFilter shell, held, outline;
        readonly MeshRenderer skin, caster;
        readonly Mesh[] meshes = new Mesh[Figure.Levels];
        readonly int row, sleeveRow;
        readonly GameObject arms;
        readonly MeshFilter armShell;
        readonly float[] reach;
        Outfit cut;
        FigureRig rig;
        CrowdGroup group;
        Mesh sleeves, gripping;
        int level = -1;
        float waterline = -1000, soaked;
        bool disposed, firstPerson, posed, wasGripping;

        public BodyView(Outfit outfit, Crowd crowd, Material tools, Mesh spearMesh = null)
        {
            cut = outfit ?? throw new ArgumentNullException(nameof(outfit));
            if (crowd == null) throw new ArgumentNullException(nameof(crowd));
            rig = new FigureRig(cut.Figure, cut.Body);
            this.crowd = crowd.Take(cut.IsCrew, out row, out sleeveRow);
            root = new GameObject("Islander " + cut.Shape.Identity);
            root.SetActive(false);
            shell = root.AddComponent<MeshFilter>();
            skin = Renderer(root, this.crowd.Material, cut.Shape.DrawSize);
            shade = new GameObject("Shadow");
            shade.transform.SetParent(root.transform, false);
            outline = shade.AddComponent<MeshFilter>();
            caster = Renderer(shade, this.crowd.Material, cut.Shape.DrawSize);
            caster.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            if (spearMesh)
            {
                spear = new GameObject("In hand");
                spear.SetActive(false);
                spear.transform.SetParent(root.transform, false);
                held = spear.AddComponent<MeshFilter>();
                held.sharedMesh = spearMesh;
                spear.AddComponent<MeshRenderer>().sharedMaterial = tools;
            }
            if (cut.IsCrew)
            {
                reach = new float[rig.Bones.Length];
                arms = new GameObject("Own arms");
                arms.transform.SetParent(root.transform, false);
                armShell = arms.AddComponent<MeshFilter>();
                Renderer(arms, this.crowd.Material, cut.Shape.DrawSize).shadowCastingMode = ShadowCastingMode.Off;
                arms.SetActive(false);
            }
        }

        static MeshRenderer Renderer(GameObject owner, Material material, float drawSize)
        {
            var renderer = owner.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.localBounds = new Bounds(Vector3.zero, Vector3.one * drawSize);
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return renderer;
        }

        static Mesh Upload(Outfit.Cut cut, int row, string name, FigureRig grip = null, N3 hand = default, N3 axis = default)
        {
            var corners = (FigureCorner[])cut.Corners.Clone();
            if (grip != null) Dressed.CloseGrip(corners, grip, hand, axis);
            for (int i = 0; i < corners.Length; i++) corners[i].Kind |= (uint)row;
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
            mesh.SetVertexBufferParams(corners.Length, Crowd.Layout);
            mesh.SetVertexBufferData(corners, 0, 0, corners.Length, 0, Quiet);
            mesh.SetIndexBufferParams(cut.Faces.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(cut.Faces, 0, 0, cut.Faces.Length, Quiet);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, cut.Faces.Length), Quiet);
            mesh.UploadMeshData(true);
            return mesh;
        }

        // Other clothes on the same person, such as armour from a stall.
        public void Wear(Outfit outfit)
        {
            if (outfit == null || outfit == cut) return;
            cut = outfit;
            rig = new FigureRig(cut.Figure, cut.Body);
            Drop();
        }

        // Whatever shares the spear's grip can take its place.
        public void Hold(Mesh weapon)
        {
            if (held && weapon && held.sharedMesh != weapon) held.sharedMesh = weapon;
        }

        public void FirstPerson(bool value)
        {
            if (firstPerson == value) return;
            LeaveGroup();
            firstPerson = value;
            Cast();
        }

        public N3 Eyes(in BodyPose pose) => rig.Eyes(pose);

        // A shadow has no nose and no fingers. Three maps a frame of the near mesh cost more than the picture of it does.
        void Cast()
        {
            bool own = level >= 0 && Outfit.Caster(level) == level;
            skin.enabled = own || !firstPerson;
            skin.shadowCastingMode = !own ? ShadowCastingMode.Off : firstPerson ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            if (shade.activeSelf == own) shade.SetActive(!own);
        }

        // Cloth stays dark up to the line the water reached, and dries.
        public void Wet(float line, float amount)
        {
            waterline = line;
            soaked = amount;
        }

        static Vector3 V(N3 n) => new Vector3(n.X, n.Y, n.Z);

        // In the world, but in no picture and no shadow of the last frame.
        public bool Unseen => root.activeSelf && !Drawn;
        bool Drawn => group != null ? group.Drawn : skin.isVisible || caster.isVisible;

        // Stagger the existing half-rate distant rigs by row. The person
        // supplying this pose can use the same decision before solving it.
        public bool BetweenPoses => posed && level == 2 && ((Time.frameCount + row) & 1) != 0;

        // A held pose can still travel. Keep the group's bounds and the
        // origin in the bone texture together on every step of that travel.
        public void PlacePelvis(N3 pelvis)
        {
            if (group == null) { root.transform.position = V(pelvis); return; }
            if (!group.Figures.Move(row, pelvis))
            {
                group.Figures.Remove(row);
                group = crowd.Join(cut, row, pelvis);
            }
            crowd.Origin(row, pelvis);
        }

        public void Show(in BodyPose pose, Vector3 viewer, Camera eye = null)
        {
            if (disposed) throw new ObjectDisposedException(nameof(BodyView));
            var at = V(pose.Pelvis);
            float far = (at - viewer).sqrMagnitude;
            // A little slack on the way back stops two levels from flickering.
            float slack = level >= 0 ? 1.1f : 1;
            int wanted = far < Square(Near * (level == 0 ? slack : 1)) ? 0 : far < Square(Middle * (level <= 1 ? slack : 1)) ? 1 : 2;
            if (wanted != level)
            {
                LeaveGroup();
                level = wanted;
                if (level == Figure.Levels - 1 && cut.IsResident && !spear && !firstPerson)
                {
                    group = crowd.Join(cut, row, pose.Pelvis);
                    skin.enabled = false;
                    shade.SetActive(false);
                }
                else
                {
                    int casts = Outfit.Caster(level);
                    if (!meshes[level]) meshes[level] = Upload(cut.Levels[level], row, "Islander");
                    if (!meshes[casts]) meshes[casts] = Upload(cut.Levels[casts], row, "Islander");
                    shell.sharedMesh = meshes[level];
                    outline.sharedMesh = meshes[casts];
                    Cast();
                }
                posed = false;
            }
            PlacePelvis(pose.Pelvis);
            bool sees = Outfit.OwnArms(firstPerson, pose.Life), armed = pose.SpearAxis.LengthSquared() > .5f;
            if (arms && arms.activeSelf != sees) arms.SetActive(sees);
            if (spear)
            {
                if (spear.activeSelf != armed) spear.SetActive(armed);
                if (armed)
                {
                    var wrist = new Forearm(pose, true);
                    spear.transform.SetPositionAndRotation(V(pose.RightArm.Hand), Quaternion.LookRotation(V(wrist.PalmForward), V(wrist.PalmUp)));
                }
            }
            // Out of sight nothing needs to be solved. In the distance every
            // other frame is plenty.
            bool idle = posed && (!Drawn || BetweenPoses);
            if (!idle || sees)
            {
                posed = true;
                rig.Solve(pose, level == 2);
                if (spear && armed && pose.Tumble != default)
                {
                    // What is in the hand goes over with the body.
                    float turn = pose.Tumble.Length();
                    spear.transform.RotateAround(V(pose.TumbleAbout), V(pose.Tumble / turn), turn * Mathf.Rad2Deg);
                }
                crowd.Write(row, rig.Bones, waterline, soaked, cut.Hide, cut.Shape.Height);
            }
            if (sees)
            {
                // Only the local, shadowless skin uses the camera projection.
                if (rig.ClosedGrip && (!wasGripping || !gripping))
                {
                    if (!gripping) gripping = Upload(cut.Sleeves, sleeveRow, "Own grip", rig, pose.RightArm.Hand, pose.SpearAxis);
                    armShell.sharedMesh = gripping;
                }
                else if (!rig.ClosedGrip && (wasGripping || !sleeves))
                {
                    if (!sleeves) sleeves = Upload(cut.Sleeves, sleeveRow, "Own arms");
                    armShell.sharedMesh = sleeves;
                }
                wasGripping = rig.ClosedGrip;
                N3 lens = default, inward = default;
                if (eye)
                {
                    float half = eye.fieldOfView * (.5f * Mathf.Deg2Rad);
                    var down = eye.transform.up * Mathf.Cos(half) + eye.transform.forward * Mathf.Sin(half);
                    var from = eye.transform.position;
                    lens = new N3(from.x, from.y, from.z);
                    inward = new N3(down.x, down.y, down.z);
                }
                rig.Sleeves(reach, lens, inward, cut.Cap);
                crowd.Write(sleeveRow, reach, waterline, soaked, cut.Hide, cut.Shape.Height);
            }
            if (!root.activeSelf) root.SetActive(true);
        }

        static float Square(float v) => v * v;

        public void Hide()
        {
            LeaveGroup();
            if (root.activeSelf) root.SetActive(false);
            posed = false;
        }

        void LeaveGroup()
        {
            if (group == null) return;
            group.Figures.Remove(row);
            group = null;
            crowd.Origin(row, default);
            level = -1;
        }

        void Drop()
        {
            LeaveGroup();
            for (int i = 0; i < meshes.Length; i++) if (meshes[i]) { Object.Destroy(meshes[i]); meshes[i] = null; }
            if (sleeves) { Object.Destroy(sleeves); sleeves = null; }
            if (gripping) { Object.Destroy(gripping); gripping = null; }
            level = -1;
            posed = false;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (root) { root.SetActive(false); Object.Destroy(root); }
            Drop();
            crowd.Return(row);
            if (sleeveRow >= 0) crowd.Return(sleeveRow);
        }
    }
}

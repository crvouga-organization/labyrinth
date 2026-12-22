using System;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;
using N3 = System.Numerics.Vector3;
using Object = UnityEngine.Object;

namespace Labyrinth.Motion
{
    // One skeleton per actor. The local view draws a subset of its skin while
    // the whole silhouette continues to cast the actor's shadow.
    public sealed class BodyView : IDisposable
    {
        readonly Transform[] joints = new Transform[(int)Bone.Count];
        readonly GameObject root;
        readonly GameObject spear;
        MeshFilter held;
        readonly SkinnedMeshRenderer skin, arms;
        readonly Mesh mesh, sleeves;
        readonly float height;
        readonly FaceRig features;
        readonly Transform leftSeam, rightSeam;
        readonly float capRadius;
        float opening, tension;
        bool holdingSpear;
        bool disposed, firstPerson;
        Condition life;

        public BodyView(Outfit cut, Material material, Mesh spearMesh = null)
        {
            if (!material) throw new ArgumentNullException(nameof(material));
            if (cut == null) throw new ArgumentNullException(nameof(cut));
            var shape = cut.Shape;
            height = shape.Height;
            features = new FaceRig(shape.Identity);
            root = new GameObject("Island traveller " + shape.Identity);
            root.SetActive(false);
            try
            {
                var bind = new Matrix4x4[joints.Length];
                for (int i = 0; i < joints.Length; ++i)
                {
                    joints[i] = Joint(((Bone)i).ToString());
                    bind[i] = Matrix4x4.Translate(-V(SkinBinding.Origin(shape, (Bone)i)));
                }
                mesh = new Mesh { name = "Traveller panels" };
                skin = Bind(root, mesh, cut, material, bind);
                if (spearMesh)
                {
                    spear = new GameObject("Spear");
                    spear.SetActive(false);
                    spear.transform.SetParent(joints[(int)Bone.HandR], false);
                    held = spear.AddComponent<MeshFilter>();
                    held.sharedMesh = spearMesh;
                    spear.AddComponent<MeshRenderer>().sharedMaterial = material;
                }
                if (cut.IsCrew)
                {
                    var child = new GameObject("Crew arms");
                    child.transform.SetParent(root.transform, false);
                    sleeves = new Mesh { name = "Sleeves and hands" };
                    var panels = new ArmPanels(cut);
                    capRadius = panels.CapRadius;
                    leftSeam = Joint("Left sleeve seam");
                    rightSeam = Joint("Right sleeve seam");
                    arms = Bind(child, sleeves, cut, material, bind, panels);
                    arms.shadowCastingMode = ShadowCastingMode.Off;
                    arms.enabled = false;
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        Transform Joint(string name)
        {
            var joint = new GameObject(name).transform;
            joint.SetParent(root.transform, false);
            return joint;
        }

        SkinnedMeshRenderer Bind(GameObject owner, Mesh target, Outfit cut, Material material,
                                 Matrix4x4[] bind, ArmPanels panels = null)
        {
            int count = panels?.Source.Length ?? cut.Count;
            var points = new Vector3[count];
            var normals = new Vector3[count];
            var surface = new Vector3[count];
            var colors = new Color32[count];
            var weights = new BoneWeight[count];
            for (int i = 0; i < count; ++i)
            {
                var p = cut[panels == null ? i : panels.Source[i]];
                Fingers.Relax(p, height, out var rest, out var normal);
                var at = panels == null ? p.At : panels.Local(i, p.At);
                points[i] = V(at + rest + SkinBinding.Origin(cut.Shape, p.Joint));
                normals[i] = V(p.Normal + normal);
                colors[i] = new Color32((byte)(p.Dye >> 16), (byte)(p.Dye >> 8), (byte)p.Dye, p.Family);
                surface[i] = V(p.Texture(cut.Shape));
                float share = SkinBinding.Share(cut.Shape, p.Joint, p.At, panels != null, out var other);
                // Unity expects descending weights even where the cheek
                // carries most of the motion at a corner of the mouth.
                bool reverse = share > 0.5f;
                weights[i] = new BoneWeight
                {
                    boneIndex0 = (int)(reverse ? other : p.Joint), weight0 = reverse ? share : 1 - share,
                    boneIndex1 = (int)(reverse ? p.Joint : other), weight1 = reverse ? 1 - share : share
                };
            }
            target.indexFormat = count > ushort.MaxValue ? IndexFormat.UInt32 : IndexFormat.UInt16;
            target.vertices = points;
            target.normals = normals;
            target.SetUVs(0, surface);
            target.colors32 = colors;
            target.triangles = panels?.Indices ?? cut.Indices;
            target.bindposes = bind;
            target.boneWeights = weights;
            // The ordinary empty-handed crowd has no active blend weights.
            // Convert the bind buffers in place into the grip deltas.
            for (int i = 0; i < count; ++i)
            {
                var p = cut[panels == null ? i : panels.Source[i]];
                points[i] = V(p.At + SkinBinding.Origin(cut.Shape, p.Joint)) - points[i];
                normals[i] = V(p.Normal) - normals[i];
            }
            target.AddBlendShapeFrame("Take hold", 100, points, normals, null);
            if (cut.IsCrew)
            {
                for (int i = 0; i < count; ++i)
                    if (cut[panels == null ? i : panels.Source[i]].Joint == Bone.HandL)
                        points[i] = normals[i] = default;
                target.AddBlendShapeFrame("Hold spear", 100, points, normals, null);
                // Mesh copies each shape. Reuse the temporary bind buffers.
                for (int frame = 1; frame <= 2; ++frame)
                {
                    for (int i = 0; i < count; ++i)
                    {
                        var p = cut[panels == null ? i : panels.Source[i]];
                        Fingers.Uncurl(p, height, frame == 2, out var delta, out var normal);
                        points[i] = V(delta);
                        normals[i] = V(normal);
                    }
                    target.AddBlendShapeFrame("Open fingers", frame * 50f, points, normals, null);
                }
            }
            var renderer = owner.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = target;
            renderer.sharedMaterial = material;
            var bones = joints;
            if (panels != null)
            {
                bones = (Transform[])joints.Clone();
                bones[(int)Bone.ArmL] = leftSeam;
                bones[(int)Bone.ArmR] = rightSeam;
            }
            renderer.bones = bones;
            renderer.rootBone = root.transform;
            renderer.quality = SkinQuality.Bone2;
            renderer.localBounds = new Bounds(Vector3.zero, Vector3.one * (height * 1.7f));
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            return renderer;
        }

        // Whatever shares the spear's grip can take its place.
        public void Hold(Mesh weapon)
        {
            if (held && weapon && held.sharedMesh != weapon) held.sharedMesh = weapon;
        }

        public void FirstPerson(bool value)
        {
            if (firstPerson == value) return;
            firstPerson = value;
            skin.shadowCastingMode = value ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            if (arms) arms.enabled = ArmPanels.Visible(firstPerson, life);
        }

        static Vector3 V(N3 n) => new Vector3(n.X, n.Y, n.Z);
        static Vector3 Forward(float yaw) => new Vector3(Mathf.Sin(yaw), 0, Mathf.Cos(yaw));

        static Quaternion Align(Vector3 up, Vector3 facing)
        {
            var f = Vector3.ProjectOnPlane(facing, up);
            if (f.sqrMagnitude < 0.0001f)
                f = Vector3.ProjectOnPlane(Mathf.Abs(up.normalized.y) < 0.9f ? Vector3.up : Vector3.right, up);
            return Quaternion.LookRotation(f, up);
        }

        void Place(Bone bone, Vector3 world, Quaternion rotation)
            => joints[(int)bone].SetPositionAndRotation(world, rotation);

        public void Show(in BodyPose pose) => Show(pose, null);

        public void Show(in BodyPose pose, Camera eye)
        {
            if (disposed) throw new ObjectDisposedException(nameof(BodyView));
            float grip = Fingers.Tension(pose);
            if (grip != tension)
            {
                tension = grip;
                skin.SetBlendShapeWeight(0, grip * 100);
                if (arms) arms.SetBlendShapeWeight(0, grip * 100);
            }
            bool armed = pose.SpearAxis.LengthSquared() > 0.5f;
            if (arms && armed != holdingSpear)
            {
                holdingSpear = armed;
                skin.SetBlendShapeWeight(1, armed ? 100 : 0);
                arms.SetBlendShapeWeight(1, armed ? 100 : 0);
            }
            else if (!arms && armed != holdingSpear)
            {
                // An islander has the one closed hand shape.
                holdingSpear = armed;
                skin.SetBlendShapeWeight(0, armed ? 100 : grip * 100);
            }
            float spread = Fingers.Opening(pose);
            if (arms && spread != opening)
            {
                opening = spread;
                skin.SetBlendShapeWeight(2, spread * 100);
                arms.SetBlendShapeWeight(2, spread * 100);
            }
            if (life != pose.Life)
            {
                life = pose.Life;
                if (arms) arms.enabled = ArmPanels.Visible(firstPerson, life);
            }
            root.transform.position = V(pose.Pelvis);
            Vector3 chestUp = V(pose.Chest - pose.Pelvis);
            Vector3 hipForward = pose.Life == Condition.Awake ? Forward(pose.HipYaw) : Vector3.up;
            Vector3 chestForward = pose.Life == Condition.Awake ? Forward(pose.ChestYaw) : Vector3.up;
            if (pose.Recline > 0)
            {
                hipForward = Vector3.Lerp(hipForward, Vector3.up, pose.Recline);
                chestForward = Vector3.Lerp(chestForward, Vector3.up, pose.Recline);
            }
            var torso = Align(chestUp, chestForward);
            Place(Bone.Pelvis, V(pose.Pelvis), Align(chestUp, hipForward));
            Place(Bone.Chest, V(pose.Chest), torso);
            Place(Bone.Neck, V(pose.Neck), torso);
            Quaternion head = Quaternion.Euler(-pose.HeadPitch * Mathf.Rad2Deg, pose.HeadYaw * Mathf.Rad2Deg, 0);
            Place(Bone.Head, V(pose.Head), head);
            var jaw = pose.Mouth <= 0 ? head :
                head * Quaternion.AngleAxis(FaceRig.LowerLip(pose.Mouth) * Mathf.Rad2Deg, Vector3.right);
            Place(Bone.Mouth, V(pose.Head) + head * V(FaceRig.Mouth) * (height * 0.001f), jaw);
            Eye(Bone.EyeL, -1, head, pose);
            Eye(Bone.EyeR, 1, head, pose);
            Leg(Bone.ThighL, pose.LeftFoot, hipForward);
            Leg(Bone.ThighR, pose.RightFoot, hipForward);
            var left = new Forearm(pose, false);
            var right = new Forearm(pose, true);
            Arm(Bone.ArmL, pose.LeftArm, left);
            Arm(Bone.ArmR, pose.RightArm, right);
            if (spear && spear.activeSelf != armed) spear.SetActive(armed);
            if (arms && arms.enabled)
            {
                // Only the local, shadowless skin uses the camera projection.
                var lens = eye ? eye.transform : null;
                float half = eye ? eye.fieldOfView * (0.5f * Mathf.Deg2Rad) : 0;
                var bottom = lens ? lens.up * Mathf.Cos(half) + lens.forward * Mathf.Sin(half) : default;
                var at = lens ? lens.position : default;
                Fit(leftSeam, pose.LeftArm, left, at, bottom);
                Fit(rightSeam, pose.RightArm, right, at, bottom);
            }
            if (!root.activeSelf) root.SetActive(true);
        }

        void Fit(Transform seam, in ArmPose arm, in Forearm wrist, Vector3 eye, Vector3 inward)
        {
            var shoulder = inward == default ? arm.Shoulder : ArmPanels.Seam(arm,
                new N3(eye.x, eye.y, eye.z), new N3(inward.x, inward.y, inward.z), capRadius);
            var axis = shoulder - arm.Elbow;
            var forward = Forearm.Transport(wrist.Up, N3.Normalize(axis), wrist.SleeveForward);
            seam.SetPositionAndRotation(V(shoulder), Quaternion.LookRotation(V(forward), V(axis)));
            seam.localScale = new Vector3(1, axis.Length() / N3.Distance(arm.Shoulder, arm.Elbow), 1);
        }

        void Eye(Bone socket, int side, Quaternion head, in BodyPose pose)
        {
            float distance = height * 0.001f;
            var at = V(features.Eye(side));
            float horizontal = Mathf.Sin(pose.EyeYaw - pose.HeadYaw);
            float vertical = Mathf.Sin(pose.EyePitch - pose.HeadPitch);
            float opening = FaceRig.Opening(vertical, pose.Blink);
            at += V(FaceRig.Closure(opening));
            var offset = V(FaceRig.Glance(side, horizontal, vertical, opening));
            Place(socket, V(pose.Head) + head * at * distance, head);
            var tilt = Quaternion.Euler(0, offset.x * FaceRig.IrisTurn, 0);
            Place(socket + 1, V(pose.Head) + head * (at + offset) * distance, head * tilt);
            // The lids pass over the iris. Its diameter stays constant.
            joints[(int)socket].localScale = new Vector3(1, opening, 1);
        }

        void Leg(Bone thigh, in FootPose foot, Vector3 forward)
        {
            Place(thigh, V(foot.Hip), Align(V(foot.Hip - foot.Knee), forward));
            Place(thigh + 1, V(foot.Knee), Align(V(foot.Knee - foot.Ankle), forward));
            Place(thigh + 2, V(foot.Ankle), Align(V(foot.Normal), V(foot.Forward)));
        }

        void Arm(Bone arm, in ArmPose pose, in Forearm wrist)
        {
            Place(arm, V(pose.Shoulder), Quaternion.LookRotation(V(wrist.UpperForward), V(pose.Shoulder - pose.Elbow)));
            var sleeve = Quaternion.LookRotation(V(wrist.SleeveForward), V(wrist.Up));
            Place(arm + 1, V(pose.Elbow), sleeve);
            Place(arm + 2, V(pose.Hand), Quaternion.LookRotation(V(wrist.PalmForward), V(wrist.PalmUp)));
        }

        public void Hide()
        {
            if (root.activeSelf) root.SetActive(false);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (root) { root.SetActive(false); Object.Destroy(root); }
            if (mesh) Object.Destroy(mesh);
            if (sleeves) Object.Destroy(sleeves);
        }
    }
}

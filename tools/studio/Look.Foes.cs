using System; using System.Collections.Generic; using System.Globalization; using System.Linq; using System.Runtime.InteropServices;
using Labyrinth.Contracts; using Labyrinth.Motion; using Labyrinth.Rendering;
using V = System.Numerics.Vector3; using V4 = System.Numerics.Vector4; using M = System.Numerics.Matrix4x4; using Joint = Labyrinth.Motion.Bone; using Bone = Labyrinth.Rendering.Flesh.Bone;
namespace Studio {
internal static partial class Shot {
  // What the game's actor meshes hold, already posed. HuntScene.Foes.cs cuts the same.
  [StructLayout(LayoutKind.Sequential)] struct ActorCorner { public V At, Normal; public uint Dye; public V4 Surface; }
  static uint Dyed(uint rgb, int family) => (rgb >> 16 & 255) | (rgb & 0xff00) | (rgb & 255) << 16 | (uint)family << 24;
  // Stands foes about an anchor, each in any pose, with a person for scale.
  // FOES names a file. Each line gives a camera, where they stand, what they
  // face and who they are, so that one packed scene holds many pictures:
  //   warden @bay6/.05/0 @bay6/-.3/0 Person:-2;Warden:Rest:.5:0;Warden:Slam:.7:4:1:20
  // kind : state : how far through : metres to the right, as they are seen : metres ahead : degrees turned : phase
  static partial void AddFoes(Pack pack) {
    if (Environment.GetEnvironmentVariable("FOES") is not string file || file.Length == 0) return;
    pack.Layout("actor", Marshal.SizeOf<ActorCorner>(), "\"position\":[3,\"FLOAT\",false,0],\"normal\":[3,\"FLOAT\",false,12],\"tint\":[4,\"UNSIGNED_BYTE\",true,24],\"surface\":[4,\"FLOAT\",false,28]");
    foreach (var line in System.IO.File.ReadAllLines(file)) {
      var part = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (part.Length < 4 || part[0][0] == '#') continue;
      int cam = Array.IndexOf(Names, part[0]); if (cam < 0 || !Wanted(cam)) continue;
      var at = Anchor(part[1]); Troupe(pack, cam, at, (Anchor(part[2]) - at).Yaw, part[3]);
    }
  }
  static void Troupe(Pack pack, int cam, Point middle, float facing, string list) {
    int n = 0; long all = 0;
    foreach (var one in list.Split(';', StringSplitOptions.RemoveEmptyEntries)) {
      var f = one.Split(':'); bool person = f[0] == "Person"; float F(int i, float or) => i < f.Length && f[i].Length > 0 ? float.Parse(f[i]) : or;
      float side = F(person ? 1 : 3, 0), ahead = F(person ? 2 : 4, 0), turn = facing + F(person ? 3 : 5, 0) * MathF.PI / 180;
      var way = Point.Forward(facing); var at = middle + way * ahead - way.Right * side; var place = M.CreateRotationY(turn) * M.CreateTranslation(at.X, S.Sample(at).Y, at.Z);
      ActorCorner[] corners; int[] faces;
      if (person) {
        var outfit = new Outfit(BodyShape.For(0x58), new Wardrobe(0xc48a64, 0x452f30, 0x38696d, 0xcb8549, 0xead6a8, Garment.Jacket, 31)); var joints = Standing(outfit.Shape);
        corners = new ActorCorner[outfit.Count]; faces = outfit.Indices;
        for (int i = 0; i < corners.Length; i++) { var p = outfit[i]; var to = joints[(int)p.Joint] * place; corners[i] = new ActorCorner { At = V.Transform(p.At, to), Normal = V.TransformNormal(p.Normal, to), Dye = Dyed(p.Dye, p.Family), Surface = new V4(p.Texture(outfit.Shape), 0) }; }
      } else {
        var kind = Enum.Parse<FoeKind>(f[0], true); var flesh = FoesForms.Grown(kind); var state = Enum.Parse<FoeState>(f[1], true); float progress = F(2, .5f), lift = state is FoeState.Cling ? FoeRules.Perch : state is FoeState.Hover ? 2.4f : 0;
        var stance = new Stance { Kind = kind, State = state, Progress = progress, Ticks = (1 - progress) * 30, Walked = 1.37f + n * .4f, Pace = state == FoeState.Chase ? Foes.Card(kind).Pace : 0, Seconds = 3.3f + n * .7f, Own = n * .618f % 1, Phase = (int)F(6, 1), Lift = lift };
        var bones = flesh.Joints.Select(j => new Bone(j, System.Numerics.Quaternion.Identity)).ToArray(); FoesMotion.Pose(flesh, stance, bones);
        corners = new ActorCorner[flesh.Corners.Length]; faces = flesh.Indices; place *= M.CreateTranslation(0, lift, 0);
        for (int i = 0; i < corners.Length; i++) { ref readonly var c = ref flesh.Corners[i]; int body = (int)c.Hide >> 3;
          corners[i] = new ActorCorner { At = V.Transform(Flesh.Place(c, flesh.Joints, bones), place), Normal = V.Normalize(V.TransformNormal(Flesh.Place(c, flesh.Joints, bones, true), place)), Dye = Dyed(c.Dye, (int)c.Hide & 7), Surface = body == 0 ? new V4(0, 0, 0, 52f / 255) : new V4(c.Cloth.X, c.Cloth.Y, -body, 0) }; }
      }
      V low = corners.Aggregate(new V(1e9f), (a, c) => V.Min(a, c.At)), high = corners.Aggregate(new V(-1e9f), (a, c) => V.Max(a, c.At));
      pack.Mesh("actor " + n++, "actor", corners, faces, low, high, "District.District", "opaque", "District.Shadows", cam: cam); all += faces.Length / 3;
    }
    Console.WriteLine($"  {Names[cam]}: {n} actors at {middle}, {all} triangles");
  }
  // Somebody at rest, as BodyView.cs stands them.
  static M[] Standing(BodyShape shape) {
    var ground = new FootSupport(default, 0); var pose = new BodyMotion(shape).Step(new BodyInput(default, 0, 0, default, ground, ground) { Life = Condition.Awake }, 1 / 30f); var joints = new M[(int)Joint.Count];
    static V Way(float a) => new V(MathF.Sin(a), 0, MathF.Cos(a));
    void Put(Joint joint, V at, V up, V forward) { var y = V.Normalize(up); var x = V.Normalize(V.Cross(y, forward)); var z = V.Cross(x, y); joints[(int)joint] = new M(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, at.X, at.Y, at.Z, 1); }
    V hip = Way(pose.HipYaw), chest = Way(pose.ChestYaw), upright = pose.Chest - pose.Pelvis; Put(Joint.Pelvis, pose.Pelvis, upright, hip); Put(Joint.Chest, pose.Chest, upright, chest); Put(Joint.Neck, pose.Neck, upright, chest);
    var head = M.CreateFromYawPitchRoll(pose.HeadYaw, -pose.HeadPitch, 0); head.Translation = pose.Head; joints[(int)Joint.Head] = head; var rig = new FaceRig(shape.Identity);
    void Feature(Joint joint, V at) => joints[(int)joint] = M.CreateTranslation(at * (.001f * shape.Height)) * head; Feature(Joint.Mouth, FaceRig.Mouth);
    void Half(Joint eye, Joint arm, Joint thigh, int side, ArmPose hand, FootPose foot) {
      Feature(eye, rig.Eye(side)); Feature(eye + 1, rig.Eye(side)); var wrist = new Forearm(pose, side > 0);
      Put(arm, hand.Shoulder, hand.Shoulder - hand.Elbow, wrist.UpperForward); Put(arm + 1, hand.Elbow, wrist.Up, wrist.SleeveForward); Put(arm + 2, hand.Hand, wrist.PalmUp, wrist.PalmForward);
      Put(thigh, foot.Hip, foot.Hip - foot.Knee, hip); Put(thigh + 1, foot.Knee, foot.Knee - foot.Ankle, hip); Put(thigh + 2, foot.Ankle, foot.Normal, foot.Forward); }
    Half(Joint.EyeL, Joint.ArmL, Joint.ThighL, -1, pose.LeftArm, pose.LeftFoot); Half(Joint.EyeR, Joint.ArmR, Joint.ThighR, 1, pose.RightArm, pose.RightFoot);
    return joints;
  }
}}

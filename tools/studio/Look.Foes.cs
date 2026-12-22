using System; using System.Collections.Generic; using System.Globalization; using System.Linq; using System.Runtime.InteropServices;
using Labyrinth.Contracts; using Labyrinth.Rendering;
using V = System.Numerics.Vector3; using V4 = System.Numerics.Vector4; using M = System.Numerics.Matrix4x4; using Bone = Labyrinth.Rendering.Flesh.Bone;
namespace Studio {
internal static partial class Shot {
  // What the game's actor meshes hold, already posed. HuntScene.Foes.cs cuts the same.
  [StructLayout(LayoutKind.Sequential)] struct ActorCorner { public V At, Normal; public uint Dye; public V4 Surface; }
  static uint Dyed(uint rgb, int family) => (rgb >> 16 & 255) | (rgb & 0xff00) | (rgb & 255) << 16 | (uint)family << 24;
  // Stands foes about an anchor, each in any pose (FOLK stands a person beside them):
  //   FOES='Warden:Rest:.5:2.4:0;Warden:Slam:.7:6:1:20' FOEAT=@line0/0
  // kind : state : how far through : metres to the side : metres ahead : degrees turned : phase
  static partial void AddFoes(Pack pack) {
    if (Environment.GetEnvironmentVariable("FOES") is not string list || list.Length == 0) return;
    string where = Environment.GetEnvironmentVariable("FOEAT") ?? "@line0/0"; var middle = Anchor(where); float facing = where.StartsWith("@line") ? Line().Yaw : float.Parse(Environment.GetEnvironmentVariable("FOEYAW") ?? "0") * MathF.PI / 180;
    pack.Layout("actor", Marshal.SizeOf<ActorCorner>(), "\"position\":[3,\"FLOAT\",false,0],\"normal\":[3,\"FLOAT\",false,12],\"tint\":[4,\"UNSIGNED_BYTE\",true,24],\"surface\":[4,\"FLOAT\",false,28]");
    int n = 0; long all = 0;
    foreach (var one in list.Split(';', StringSplitOptions.RemoveEmptyEntries)) {
      var f = one.Split(':'); float F(int i, float or) => i < f.Length && f[i].Length > 0 ? float.Parse(f[i]) : or;
      float side = F(3, 0), ahead = F(4, 0), turn = facing + F(5, 0) * MathF.PI / 180;
      var way = Point.Forward(facing); var at = middle + way * ahead - way.Right * side; var place = M.CreateRotationY(turn) * M.CreateTranslation(at.X, S.Sample(at).Y, at.Z);
      ActorCorner[] corners; int[] faces;
      {
        var kind = Enum.Parse<FoeKind>(f[0], true); var flesh = FoesForms.Grown(kind); var state = Enum.Parse<FoeState>(f[1], true); float progress = F(2, .5f), lift = state is FoeState.Cling ? FoeRules.Perch : state is FoeState.Hover ? 2.4f : 0;
        var stance = new Stance { Kind = kind, State = state, Progress = progress, Ticks = (1 - progress) * 30, Walked = 1.37f + n * .4f, Pace = state == FoeState.Chase ? Foes.Card(kind).Pace : 0, Seconds = 3.3f + n * .7f, Own = n * .618f % 1, Phase = (int)F(6, 1), Lift = lift };
        var bones = flesh.Joints.Select(j => new Bone(j, System.Numerics.Quaternion.Identity)).ToArray(); FoesMotion.Pose(flesh, stance, bones);
        corners = new ActorCorner[flesh.Corners.Length]; faces = flesh.Indices; place *= M.CreateTranslation(0, lift, 0);
        for (int i = 0; i < corners.Length; i++) { ref readonly var c = ref flesh.Corners[i]; int body = (int)c.Hide >> 3;
          corners[i] = new ActorCorner { At = V.Transform(Flesh.Place(c, flesh.Joints, bones), place), Normal = V.Normalize(V.TransformNormal(Flesh.Place(c, flesh.Joints, bones, true), place)), Dye = Dyed(c.Dye, (int)c.Hide & 7), Surface = body == 0 ? new V4(0, 0, 0, 52f / 255) : new V4(c.Cloth.X, c.Cloth.Y, -body, 0) }; }
      }
      V low = corners.Aggregate(new V(1e9f), (a, c) => V.Min(a, c.At)), high = corners.Aggregate(new V(-1e9f), (a, c) => V.Max(a, c.At));
      pack.Mesh("actor " + n++, "actor", corners, faces, low, high, "District.District", "opaque", "District.Shadows"); all += faces.Length / 3;
    }
    Console.WriteLine($"  {n} actors at {middle}, {all} triangles");
  }
}}

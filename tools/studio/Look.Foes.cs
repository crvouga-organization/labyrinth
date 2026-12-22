using System; using System.Collections.Generic; using System.Globalization; using System.Linq; using System.Runtime.InteropServices;
using Labyrinth.Contracts; using Labyrinth.Motion; using Labyrinth.Rendering;
using V = System.Numerics.Vector3; using V4 = System.Numerics.Vector4; using M = System.Numerics.Matrix4x4; using Bone = Labyrinth.Rendering.Flesh.Bone;
namespace Studio {
internal static partial class Shot {
  // What the game's actor meshes hold, already posed. HuntScene.Foes.cs cuts the same.
  [StructLayout(LayoutKind.Sequential)] struct ActorCorner { public V At, Normal; public uint Dye; public V4 Surface; }
  static uint Dyed(uint rgb, int family) => (rgb >> 16 & 255) | (rgb & 0xff00) | (rgb & 255) << 16 | (uint)family << 24;
  // Stands foes about an anchor, each in any pose, with a person for scale.
  // FOES names a file. Each line gives a camera, where they stand, what they
  // face and who they are, so that one packed scene holds many pictures:
  //   warden @bay6/.05/0 @bay6/-.3/0 Person:-2;Warden:Rest:.5:0;Warden:Slam:.7:4:1:20
  // In a clip each lives on from there: its state goes round, and whoever has a pace walks ahead at it.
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
      var f = one.Split(':'); if (f[0] == "Person") continue; float F(int i, float or) => i < f.Length && f[i].Length > 0 ? float.Parse(f[i]) : or;
      float side = F(3, 0), ahead = F(4, 0), turn = facing + F(5, 0) * MathF.PI / 180;
      var way = Point.Forward(facing); var at = middle + way * ahead - way.Right * side; var place = M.CreateRotationY(turn) * M.CreateTranslation(at.X, S.Sample(at).Y, at.Z);
      var (pictures, rate) = Film(cam); var start = at; float pace = Enum.Parse<FoeState>(f[1], true) is FoeState.Chase or FoeState.Prowl or FoeState.Flee ? F(7, Foes.Card(Enum.Parse<FoeKind>(f[0], true)).Pace) : 0;
      for (int k = 0; k < pictures; k++) {
        float past = k / rate; at = start + Point.Forward(turn) * (pace * past); place = M.CreateRotationY(turn) * M.CreateTranslation(at.X, S.Sample(at).Y, at.Z);
        ActorCorner[] corners; int[] faces;
        var kind = Enum.Parse<FoeKind>(f[0], true); var flesh = FoesForms.Grown(kind); var state = Enum.Parse<FoeState>(f[1], true); float progress = F(2, .5f) + (pace > 0 ? 0 : past / 1.6f), lift = state is FoeState.Cling ? FoeRules.Perch : state is FoeState.Hover ? 2.4f : 0;
        if (progress > 1) progress -= MathF.Floor(progress);
        var stance = new Stance { Kind = kind, State = state, Progress = progress, Ticks = (1 - progress) * 30, Walked = 1.37f + n * .4f + pace * past, Pace = state == FoeState.Chase ? pace : 0, Seconds = 3.3f + n * .7f + past, Own = n * .618f % 1, Phase = (int)F(6, 1), Lift = lift };
        var bones = flesh.Joints.Select(j => new Bone(j, System.Numerics.Quaternion.Identity)).ToArray(); FoesMotion.Pose(flesh, stance, bones);
        corners = new ActorCorner[flesh.Corners.Length]; faces = flesh.Indices; place *= M.CreateTranslation(0, lift, 0);
        for (int i = 0; i < corners.Length; i++) { ref readonly var c = ref flesh.Corners[i]; int body = (int)c.Hide >> 3;
          corners[i] = new ActorCorner { At = V.Transform(Flesh.Place(c, flesh.Joints, bones), place), Normal = V.Normalize(V.TransformNormal(Flesh.Place(c, flesh.Joints, bones, true), place)), Dye = Dyed(c.Dye, (int)c.Hide & 7), Surface = body == 0 ? c.Hide == Hide.Glow ? new V4(0, 0, 0, 52f / 255) : new V4(0, Finishes.Of((int)c.Hide, 0, false, (byte)(c.Dye >> 16), (byte)(c.Dye >> 8), (byte)c.Dye) / 255f, 0, 0) : new V4(c.Cloth.X, c.Cloth.Y, -body, 0) }; }
      V low = corners.Aggregate(new V(1e9f), (a, c) => V.Min(a, c.At)), high = corners.Aggregate(new V(-1e9f), (a, c) => V.Max(a, c.At));
      pack.Mesh("actor " + n, "actor", corners, faces, low, high, "District.District", "opaque", "District.Shadows", cam: cam, frame: pictures > 1 ? k : -1); if (k == 0) all += faces.Length / 3;
      }
      n++;
    }
    Console.WriteLine($"  {Names[cam]}: {n} actors at {middle}, {all} triangles");
  }
  // The people of a line, for Look.People.cs to dress and pose.
  static IEnumerable<Being> Beside(int cam) {
    if (Environment.GetEnvironmentVariable("FOES") is not string file || file.Length == 0) yield break;
    foreach (var line in System.IO.File.ReadAllLines(file)) {
      var part = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (part.Length < 4 || part[0] != Names[cam]) continue;
      var middle = Anchor(part[1]); float facing = (Anchor(part[2]) - middle).Yaw; var way = Point.Forward(facing); int seat = 0;
      foreach (var f in part[3].Split(';').Select(one => one.Split(':')).Where(f => f[0] == "Person")) {
        float F(int i) => i < f.Length && f[i].Length > 0 ? float.Parse(f[i]) : 0;
        var b = Dress(Outfit.Crew(Bodies, seat++ % 4, Ware.None), "sailor"); b.At = b.Start = middle + way * F(2) - way.Right * F(1); b.Doing = "stand"; b.Facing = Point.Forward(facing + F(3) * MathF.PI / 180);
        yield return b;
      }
    }
  }
}}

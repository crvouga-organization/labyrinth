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
  // "Fight:Hound" stands a sailor at the first anchor and lets a hound come from the second, moved and
  // timed by the game's own authority from two seconds before it draws back:
  //   hound @bay6/0/-1 @bay6/.55/-.5 Fight:Hound        or Fight:Weaver:Windup:1.3:guard, to wait for her leap, begin 1.3 seconds before it and stand on guard
  // A last word "lamp" lights the sailor's own lantern: Fight:Hunter::1.2:guard:lamp
  // kind : state : how far through : metres to the right, as they are seen : metres ahead : degrees turned : phase
  static partial void AddFoes(Pack pack) {
    if (Environment.GetEnvironmentVariable("FOES") is not string file || file.Length == 0) return;
    pack.Layout("actor", Marshal.SizeOf<ActorCorner>(), "\"position\":[3,\"FLOAT\",false,0],\"normal\":[3,\"FLOAT\",false,12],\"tint\":[4,\"UNSIGNED_BYTE\",true,24],\"surface\":[4,\"FLOAT\",false,28]");
    foreach (var line in System.IO.File.ReadAllLines(file)) {
      var part = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (part.Length < 4 || part[0][0] == '#') continue;
      int cam = Array.IndexOf(Names, part[0]); if (cam < 0 || !Wanted(cam)) continue;
      var at = Anchor(part[1]); if (part[3].StartsWith("Fight:")) { Fight(pack, cam, at, Anchor(part[2]), part[3]); continue; }
      Troupe(pack, cam, at, (Anchor(part[2]) - at).Yaw, part[3]);
    }
  }
  // A meeting as the authority plays it, and where in it the film begins.
  static Labyrinth.Checks.Run.HuntTrials trials; static readonly Dictionary<int, (List<Labyrinth.Checks.Run.HuntTrials.Moment> Reel, int Cue)> fights = new();
  static (List<Labyrinth.Checks.Run.HuntTrials.Moment> Reel, int Cue) Met(int cam, Point sailor, Point from, string what) {
    if (fights.TryGetValue(cam, out var met)) return met;
    var say = what.Split(':'); var kind = Enum.Parse<FoeKind>(say[1], true); trials ??= new Labyrinth.Checks.Run.HuntTrials(Both);
    var reel = trials.Reel(kind, sailor, from, 20 * Rules.Hz); int cue = Labyrinth.Checks.Run.HuntTrials.Cue(reel, (int)((say.Length > 3 && say[3].Length > 0 ? float.Parse(say[3]) : 2) * Rules.Hz), say.Length > 2 && say[2].Length > 0 ? Enum.Parse<FoeState>(say[2], true) : null); if (cue < 0) throw new Exception(kind + " never strikes there");
    Console.WriteLine("  " + Names[cam] + ": " + Labyrinth.Checks.Run.HuntTrials.Judge(kind, reel, cue, Film(cam).Pictures));
    return fights[cam] = (reel, cue);
  }
  // Where the lantern in the sailor's hand is in every picture, and its light, as HuntScene.Lantern holds them.
  static readonly Dictionary<int, (V Hand, V Flame)[]> burning = new();
  static (V Hand, V Flame)[] Burning(int cam) {
    if (burning.TryGetValue(cam, out var row)) return row; row = Array.Empty<(V, V)>();
    if (Environment.GetEnvironmentVariable("FOES") is string file && file.Length > 0) foreach (var line in System.IO.File.ReadAllLines(file)) {
      var part = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (part.Length < 4 || part[0] != Names[cam] || !part[3].StartsWith("Fight:") || !part[3].EndsWith(":lamp")) continue;
      Point middle = Anchor(part[1]), from = Anchor(part[2]), facing = (from - middle).Unit; var (reel, cue) = Met(cam, middle, from, part[3]); row = new (V, V)[Film(cam).Pictures];
      for (int k = 0; k < row.Length; k++) {
        var m = reel[Math.Min(reel.Count - 1, cue + k)]; var here = new Point(m.Sailor.X, m.Sailor.Z); var foe = m.Foe.At - here; if (foe.Length > .5f) facing = (facing + foe.Unit * .12f).Unit;
        var hand = here + facing * .32f - facing.Right * .3f; var held = new V(hand.X, m.Sailor.Y + 1.12f, hand.Z); row[k] = (held, held + new V(facing.X * .25f, -.15f, facing.Z * .25f));
      }
    }
    return burning[cam] = row;
  }
  static void Carry(Pack pack, PigmentRows rows, int cam) {
    var hands = Burning(cam); if (hands.Length == 0) return; var lamp = Fittings.HandLamp(); var ids = lamp.Indices.ToArray();
    for (int k = 0; k < hands.Length; k++) pack.Mesh("lantern", "corner", lamp.Vertices.Select(v => new DistrictCorner(new Fittings.Vertex(v.Position + hands[k].Hand, v.Normal, v.Color, v.Material, v.Detail), rows)).ToArray(), ids, default, default, "District.District", "opaque", "District.Shadows", everywhere: true, cam: cam, frame: hands.Length > 1 ? k : -1);
  }
  static ActorCorner[] Actor(Flesh flesh, Bone[] bones, M place) {
    var corners = new ActorCorner[flesh.Corners.Length];
    for (int i = 0; i < corners.Length; i++) { ref readonly var c = ref flesh.Corners[i]; int body = (int)c.Hide >> 3;
      corners[i] = new ActorCorner { At = V.Transform(Flesh.Place(c, flesh.Joints, bones), place), Normal = V.Normalize(V.TransformNormal(Flesh.Place(c, flesh.Joints, bones, true), place)), Dye = Dyed(c.Dye, (int)c.Hide & 7), Surface = body == 0 ? c.Hide == Hide.Glow ? new V4(0, 0, 0, 52f / 255) : new V4(0, Finishes.Of((int)c.Hide, 0, false, (byte)(c.Dye >> 16), (byte)(c.Dye >> 8), (byte)c.Dye) / 255f, 0, 0) : new V4(c.Cloth.X, c.Cloth.Y, -body, 0) }; }
    return corners;
  }
  static void Fight(Pack pack, int cam, Point sailor, Point from, string what) {
    var (reel, cue) = Met(cam, sailor, from, what); var (pictures, _) = Film(cam); var actor = new FoeActor();
    for (int t = Math.Max(1, cue - 45); t < Math.Min(reel.Count, cue + pictures); t++) {
      var m = reel[t]; if (!actor.Show(1, reel[t - 1].Foe, m.Foe, m.Mind, m.Ground, 1, t / (float)Rules.Hz, 1f / Rules.Hz, m.Sailor + new V(0, 1.6f, 0)) || t < cue) continue;
      { V at = actor.At, ahead = V.Transform(V.UnitZ, actor.Turn); var card = Foes.Card(m.Foe.Kind); Stands(cam, t - cue, c => c.Body(at, ahead, card.Radius, card.Height)); }
      var corners = Actor(actor.Flesh, actor.Bones, M.CreateFromQuaternion(actor.Turn) * M.CreateTranslation(actor.At));
      V low = corners.Aggregate(new V(1e9f), (a, c) => V.Min(a, c.At)), high = corners.Aggregate(new V(-1e9f), (a, c) => V.Max(a, c.At));
      pack.Mesh("actor 0", "actor", corners, actor.Flesh.Indices, low, high, "District.District", "opaque", "District.Shadows", cam: cam, frame: pictures > 1 ? t - cue : -1);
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
        { V feet = new V(at.X, S.Sample(at).Y + lift, at.Z), fore = V.TransformNormal(V.UnitZ, place); var card = Foes.Card(kind); Stands(cam, k, c => c.Body(feet, fore, card.Radius, card.Height)); }
        faces = flesh.Indices; corners = Actor(flesh, bones, place * M.CreateTranslation(0, lift, 0));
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
      if (part[3].StartsWith("Fight:")) {
        var (reel, cue) = Met(cam, middle, Anchor(part[2]), part[3]); var say = part[3].Split(':'); var struck = Dress(Outfit.Crew(Bodies, 0, Ware.None), "sailor"); struck.At = struck.Start = middle; struck.Doing = say.Length > 4 ? say[4] : "stand"; struck.Facing = way;
        struck.Act = (b, t) => { // where the authority has them, turned towards what comes, and reeling from the last blow
          float when = Math.Clamp(cue + (t - 3) * Rules.Hz, 1, reel.Count - 1); int now = (int)when; var was = reel[now - 1].Sailor; var here = V.Lerp(was, reel[now].Sailor, when - now); b.Start = new Point(here.X, here.Z); b.Blow = default;
          var foe = reel[Math.Max(0, now - 6)].Foe.At - b.Start; if (foe.Length > .5f) b.Facing = (b.Facing + foe.Unit * .12f).Unit;
          for (int k = 0; k < 15; k++) if (now - k >= 0 && reel[now - k].Struck) { float past = (k + when - now) / Rules.Hz; b.Blow = (b.Start - reel[now - k].Foe.At).Unit * (.8f * Rules.Ease(MathF.Min(1, past / .05f)) * MathF.Exp(-7 * past)); break; } };
        yield return struck; continue;
      }
      foreach (var f in part[3].Split(';').Select(one => one.Split(':')).Where(f => f[0] == "Person")) {
        float F(int i) => i < f.Length && f[i].Length > 0 ? float.Parse(f[i]) : 0;
        var b = Dress(Outfit.Crew(Bodies, seat++ % 4, Ware.None), "sailor"); b.At = b.Start = middle + way * F(2) - way.Right * F(1); b.Doing = "stand"; b.Facing = Point.Forward(facing + F(3) * MathF.PI / 180);
        yield return b;
      }
    }
  }
}}

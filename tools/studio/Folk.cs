using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Runtime.InteropServices;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Motion; using Labyrinth.Rendering; using Labyrinth.World;
using V = System.Numerics.Vector3;
namespace Studio {
// People for the pictures, posed by the game's own solver. The file FOLK names
// has a line for each person: who at yaw doing [metres a second].
//   who    sailor0 to sailor3, with +jerkin or +mail, or islander and any number
//   yaw    degrees, or an anchor to face
//   doing  stand, walk, talk, carry, work-Fisher and so on, thrust, swing, down
// Each camera sees them FOLKSTEP seconds after the last, so many make a clip.
internal static partial class Shot {
  // STAGE=1 leaves the island out: only the ground round the open line, with
  // the same light. Enough to judge a person, and it takes seconds.
  static readonly bool Bare = Environment.GetEnvironmentVariable("STAGE") == "1";
  static Chunk[] Stage() {
    var line = Line(); var ahead = Point.Forward(line.Yaw); const int n = 61; var ground = new Vertex[n * n]; var faces = new List<int>();
    for (int i = 0; i < n * n; i++) {
      var at = line.At + line.Side * (i % n - 20) + ahead * (i / n - 20); float y = S.Sample(at).Y, x = S.Sample(at + new Point(.5f, 0)).Y - S.Sample(at - new Point(.5f, 0)).Y, z = S.Sample(at + new Point(0, .5f)).Y - S.Sample(at - new Point(0, .5f)).Y;
      ground[i] = new Vertex(new V(at.X, y, at.Z), V.Normalize(new V(-x, 1, -z)), 0x6f7a52, 7);
      if (i % n < n - 1 && i / n < n - 1) faces.AddRange(new[] { i, i + n, i + 1, i + 1, i + n, i + n + 1 });
    }
    return new[] { new Chunk(0, ground, faces.ToArray()) };
  }
  sealed class Actor { public string Who, Doing; public BodyShape Shape; public Point At, Facing; public float Speed; public int Seat = -1; public Ware Armour; public ulong Id; public BodyPose[] Poses; }
  static List<Actor> Cast(string file, int cams) {
    float step = float.Parse(Environment.GetEnvironmentVariable("FOLKSTEP") ?? "0"); var cast = new List<Actor>();
    foreach (var line in File.ReadAllLines(file)) {
      var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (f.Length < 4 || f[0][0] == '#') continue;
      var a = new Actor { Who = f[0], At = Anchor(f[1]), Doing = f[3], Speed = f.Length > 4 ? float.Parse(f[4]) : f[3] == "walk" ? 1.4f : 0 };
      a.Facing = f[2][0] == '@' ? (Anchor(f[2]) - a.At).Unit : Point.Forward(float.Parse(f[2]) * MathF.PI / 180);
      if (a.Who.StartsWith("sailor")) { a.Seat = a.Who[6] - '0'; a.Id = (ulong)a.Seat; a.Armour = a.Who.EndsWith("mail") ? Ware.Mail : a.Who.EndsWith("jerkin") ? Ware.Jerkin : Ware.None; a.Shape = BodyShape.For(a.Id); }
      else { a.Id = ulong.Parse(a.Who.Substring(8)); ulong face = Rules.Stream(a.Id, 77); a.Shape = BodyShape.Resident(face, 1.52f + .36f * Rules.Unit(face, 5)); }
      Act(a, cams, step); cast.Add(a);
    }
    return cast;
  }
  static Wardrobe Clothes(ulong id) { ulong face = Rules.Stream(id, 77); return Wardrobe.For(face, 12345, 18 + (int)(60 * Rules.Unit(face, 6)), Rules.Unit(face, 8), (Trade)(id % 6)); }
  static void Act(Actor a, int cams, float step) {
    var motion = new BodyMotion(a.Shape); a.Poses = new BodyPose[cams]; const float dt = 1 / 60f; const int warm = 180;
    var velocity = a.Facing * a.Speed; var side = a.Facing.Right * (a.Shape.Hips * .5f); BodyPose pose = default; int tick = -warm; float phase = 0;
    for (int c = 0; c < cams; c++) {
      for (int until = (int)MathF.Round(c * step / dt); tick <= until; tick++) {
        var at = a.At + velocity * (tick * dt); float t = (tick + warm) * dt;
        var input = new BodyInput(at, S.Sample(at).Y, a.Facing.Yaw, velocity, FootSupport.Ground(S, at - side), FootSupport.Ground(S, at + side));
        if (a.Speed > 0 && a.Seat >= 0) { phase += dt * a.Speed / (2 * Walking.StepLength(a.Shape.Height, a.Speed, 0, 0, 0, 0)); phase -= MathF.Floor(phase); input.WalkCycle = phase; }
        if (a.Doing == "talk") input.Speaking = .5f + .5f * MathF.Sin(t * 9) * MathF.Sin(t * 2.3f);
        if (a.Doing == "carry") { var hold = at + a.Facing * .52f; input.Handles = Handholds.Tideglass(hold, input.Bottom + .6f, a.Facing.Yaw); input.LoadKg = Harbor.CargoKg; }
        if (a.Doing.StartsWith("work-")) input.Work = new HandWork(Enum.Parse<MarketRole>(a.Doing.Substring(5)), t * .4f % 1, false);
        if (a.Doing == "guard") input.Spear = new SpearMotion(true); if (a.Doing == "thrust") input.Spear = new SpearMotion(true, .9f);
        if (a.Doing == "wind") input.Spear = SpearMotion.Swing(1, 0); if (a.Doing == "swing") input.Spear = SpearMotion.Swing(1, .55f);
        if (a.Doing == "down") input.Life = Condition.Down;
        pose = motion.Step(input, dt);
      }
      a.Poses[c] = pose;
    }
  }
  // What a carrier holds, so that a grip can be judged.
  static void Loads(string file, Action<Fittings, Point, float, float> part) {
    foreach (var a in Cast(file, 1)) if (a.Doing == "carry") part(Fittings.Tideglass(), a.At + a.Facing * .52f, S.Sample(a.At).Y + .6f, a.Facing.Yaw);
  }
  static void Folk(string dir, string file, V[] eyes) {
    var figure = Figure.Read(File.ReadAllBytes("Assets/Labyrinth/Motion/Resources/LabyrinthFigure.bytes")); var cast = Cast(file, eyes.Length);
    const int wide = Figure.Bones * 3 + 1; var bones = new float[eyes.Length * cast.Count * wide * 4]; var corners = new List<FigureCorner>(); var faces = new List<int>();
    for (int i = 0; i < cast.Count; i++) {
      var a = cast[i]; var body = new Dressed(figure, a.Shape, a.Seat >= 0 ? Look.Crew(figure, a.Shape, a.Seat, a.Armour) : Look.Of(figure, a.Shape, Clothes(a.Id))); var rig = new FigureRig(figure, body);
      float near = eyes.Min(e => V.Distance(e, a.Poses[0].Chest)); int level = int.Parse(Environment.GetEnvironmentVariable("FOLKLEVEL") ?? (near < 9 ? "0" : near < 26 ? "1" : "2"));
      foreach (int f in body.Faces[level]) faces.Add(corners.Count + f);
      foreach (var v in body.Corners) { var w = v; w.Kind |= (uint)i; corners.Add(w); }
      for (int c = 0; c < eyes.Length; c++) {
        rig.Solve(a.Poses[c]); int row = (c * cast.Count + i) * wide * 4; Array.Copy(rig.Bones, 0, bones, row, rig.Bones.Length);
        for (int b = 0; b < Figure.Bones; b++) { bones[row + b * 12 + 3] += rig.Origin.X; bones[row + b * 12 + 7] += rig.Origin.Y; bones[row + b * 12 + 11] += rig.Origin.Z; }
        bones[row + Figure.Bones * 12] = -1000;
      }
    }
    using var w_ = new BinaryWriter(File.Create(Path.Combine(dir, "folk.bin")));
    foreach (int n in new[] { eyes.Length, cast.Count, wide, corners.Count, faces.Count }) w_.Write(n);
    w_.Write(MemoryMarshal.AsBytes(bones.AsSpan())); w_.Write(MemoryMarshal.AsBytes(corners.ToArray().AsSpan())); w_.Write(MemoryMarshal.AsBytes(faces.ToArray().AsSpan()));
    Console.WriteLine($"{cast.Count} people, {faces.Count / 3} triangles");
  }
}}

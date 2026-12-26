using System; using System.Collections.Generic; using System.IO; using System.Linq; using System.Runtime.InteropServices;
using Labyrinth.Art; using Labyrinth.Contracts; using Labyrinth.Life; using Labyrinth.Motion; using Labyrinth.Player; using Labyrinth.Rendering; using Labyrinth.Simulation;
using V = System.Numerics.Vector3;
namespace Studio {
// Everybody who is about. The village lives through the day until the hour of
// each picture, so the pictures show what its people were doing then, posed by
// the game's own solver. NOLIFE=1 leaves them out. FOLK names a file that adds
// more, a line for each: who at yaw doing [metres a second].
//   who    sailor0 to sailor3, with +jerkin or +mail, islander or child and any number
//   yaw    degrees, or an anchor or @x,z to face
//   doing  stand, walk, limp, talk, carry, kneel, work-Fisher and so on, thrust,
//          swing, hit, dodge, fall, down, basket, mend, sweep, sit, drink, angle
//          aboard rides from the matching @boat offset in a tender study.
//          A word "lamp" after it lights a lantern in the left hand.
internal static partial class Shot {
  sealed class Being {
    public string Who = "", Doing = "", Mood = ""; public Outfit Wears, Day; public BodyMotion Motion; public FigureRig Rig; public BodyPose Pose; public Point At;
    public Point Start, Facing; public float Speed, Phase; public Action<Being, float> Act; public Point Blow; public ActorPose Before; public BodyInput Last; public Fittings Holds; public bool Lamp;
  }
  static Figure bodies; static Figure Bodies => bodies ??= Figure.Read(File.ReadAllBytes("Assets/Labyrinth/Motion/Resources/LabyrinthFigure.bytes"));
  static Being Dress(Outfit wears, string who = "") => new Being { Who = who, Wears = wears, Day = wears, Motion = new BodyMotion(wears), Rig = new FigureRig(wears.Figure, wears.Body) };

  static List<Being> Extras(string file) {
    var cast = new List<Being>();
    foreach (var line in File.ReadAllLines(file)) {
      var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (f.Length < 4 || f[0][0] == '#') continue;
      Outfit wears;
      if (f[0].StartsWith("sailor")) wears = Outfit.Crew(Bodies, f[0][6] - '0', f[0].EndsWith("mail") ? Ware.Mail : f[0].EndsWith("jerkin") ? Ware.Jerkin : Ware.None);
      else { bool small = f[0].StartsWith("child"); ulong id = ulong.Parse(f[0].Substring(small ? 5 : 8)), face = Rules.Stream(id, 77); int age = small ? 6 + (int)(id % 8) : 18 + (int)(60 * Rules.Unit(face, 6));
        wears = new Outfit(Bodies, BodyShape.Resident(face, (1.52f + .36f * Rules.Unit(face, 5)) * (small ? .985f - .0275f * (17 - age) : 1)), Wardrobe.For(face, 12345, age, Rules.Unit(face, 8), (Trade)(id % 6))); }
      var b = Dress(wears, f[0]); b.At = b.Start = Anchor(f[1]); b.Doing = f[3]; b.Speed = f.Length > 4 && float.TryParse(f[4], out float pace) ? pace : f[3] == "walk" ? 1.4f : f[3] == "limp" ? 1.1f : 0;
      b.Facing = f[2][0] == '@' ? (Anchor(f[2].Length > 1 && (char.IsDigit(f[2][1]) || f[2][1] == '-') ? f[2].Substring(1) : f[2]) - b.At).Unit : Point.Forward(float.Parse(f[2]) * MathF.PI / 180);
      b.Mood = f[^1]; b.Lamp = Array.IndexOf(f, "lamp", 4 < f.Length ? 4 : f.Length) > 0;
      if (b.Doing == "carry") b.Holds = Fittings.Tideglass();
      cast.Add(b);
    }
    return cast;
  }
  // Where the feet find something to stand on, as People.Supports decides it in the game.
  static void Footing(Point at, float bottom, float yaw, out FootSupport left, out FootSupport right) {
    if (MathF.Abs(bottom - Harbor.Deck) < .32f) {
      if (H.OnBoat(at, Phase)) { left = right = FootSupport.Deck(H.Boat(Phase)); return; }
      if (H.OnShip(at) || H.OnPier(at)) { left = right = FootSupport.Deck(H.Ship, 2); return; }
    }
    if (S.Port.Bridge.Contains(at) || MathF.Abs(S.Sample(at).Y - bottom) > .18f) { left = right = new FootSupport(at, bottom); return; }
    var across = Point.Forward(yaw).Right * .105f; left = FootSupport.Ground(S, at - across); right = FootSupport.Ground(S, at + across);
  }
  static float Floor(Point at) => H.OnBoat(at, Phase) ? H.BoatStanding(at,Phase) :
    H.OnShip(at) || H.OnPier(at) ? Harbor.Deck : S.Sample(at).Y;

  static void Passenger(Being b, int cam, float time, float dt, Sailor[] riders, bool atBrake, ref Boatman.Watch keeper) {
    var start = H.Passage(Phase);
    var (craft,ride) = TenderAt(Plans[cam],MathF.Max(0,time));
    if (b.Doing == "pull") {
      var pull = keeper.Attend(H,craft,ride,riders,-1,default,atBrake,dt);
      b.At = pull.Position; b.Last = pull; b.Pose = b.Motion.Step(pull,dt);
      keeper.Eyes(craft,b.Rig.Eyes(b.Pose));
      return;
    }
    var local = start.Local(b.Start);
    b.At = craft.World(local);
    var boots = FootSupport.Boat(craft,ride,b.At);
    var yaw = b.Facing.Yaw+craft.Yaw-start.Yaw;
    var input = new BodyInput(b.At,boots.Y,yaw,default,boots,boots) { Lantern = b.Lamp };
    b.Motion.Bench(ref input,craft,ride,true);
    b.Pose = b.Motion.Step(input,dt); b.Last = input;
  }

  static void Extra(Being b, float t, float dt) {
    b.Act?.Invoke(b, t); var at = b.At = b.Start + b.Facing * (b.Speed * (t - 3)); float y = Floor(at); Footing(at, y, b.Facing.Yaw, out var left, out var right);
    var input = new BodyInput(at, y, b.Facing.Yaw, b.Facing * b.Speed, left, right);
    if (b.Speed > 0) { b.Phase += dt * b.Speed / (2 * Walking.StepLength(b.Wears.Shape.Height, b.Speed, 0, 0, 0, 0)); b.Phase -= MathF.Floor(b.Phase); input.WalkCycle = b.Phase; }
    if (Enum.TryParse<Stint>(b.Doing, true, out var stint)) input.Stint = stint; if (b.Doing == "basket") input.LoadKg = 6;
    if (b.Doing == "talk") input.Speaking = .55f * Labyrinth.Audio.CallShape.At((t + b.Start.X) % 1.4f);
    if (b.Mood == "tired") input.Fatigue = .9f; if (b.Mood == "glad") input.Cheer = 1; if (b.Mood == "wary") input.Alarm = .55f;
    if (b.Doing == "carry") { input.Handles = Handholds.Tideglass(at + b.Facing * .52f, y + .6f, b.Facing.Yaw); input.LoadKg = Harbor.CargoKg; }
    if (b.Doing.StartsWith("work-")) input.Work = new HandWork(Enum.Parse<MarketRole>(b.Doing.Substring(5)), t * .4f % 1, false);
    if (b.Doing == "guard") input.Spear = new SpearMotion(true); if (b.Doing == "thrust") input.Spear = new SpearMotion(true, .9f);
    if (b.Doing == "wind") input.Spear = SpearMotion.Swing(1, 0); if (b.Doing == "swing") input.Spear = SpearMotion.Swing(1, .55f);
    if (b.Doing == "down") input.Life = Condition.Down; if (b.Doing == "limp") input.Hurt = .9f; if (b.Doing == "kneel") input.Kneel = .22f;
    float beat = (t - 3) % 2.4f; if (beat < 0) beat += 2.4f; // acted over and over, from the first picture on
    if (b.Doing == "dodge" && beat < .5f) { input.Dodge = MathF.Max(.001f, beat / .5f); input.Dash = b.Facing; }
    if (b.Doing == "hit" && beat < .5f) input.Blow = b.Facing * (-.8f * Rules.Ease(beat / .05f) * MathF.Exp(-7 * beat));
    if (b.Doing == "fall" && beat < 1.3f && t > 3) input.Life = Condition.Down; if (b.Act != null) input.Blow = b.Blow;
    input.Lantern = b.Lamp; b.Pose = b.Motion.Step(input, dt); b.Last = input;
  }
  static void Wear(Being b) {
    var worn = b.Motion.Clothing(b.Day);
    if (worn != b.Wears) { b.Wears = worn; b.Rig = new FigureRig(worn.Figure, worn.Body); }
  }
  // The same reading of a resident that Player/Engine/People.cs makes.
  static void Living(Being b, in Resident r, float alpha, float dt, Village village) {
    var now = new ActorPose(r.Id, ActorKind.Resident, new PropPose(r.Position, r.Y, r.Yaw), r.Velocity, r.Gaze, r.LoadKg, r.Phase, r.Slope, pose: (byte)r.Posture);
    var before = b.Before.Body.Visible ? b.Before : now; var body = ViewFrame.Interpolate(before.Body, now.Body, alpha);
    Footing(b.At = body.At, body.Bottom, body.Yaw, out var left, out var right);
    var input = new BodyInput(body.At, body.Bottom, body.Yaw, now.Velocity, left, right) { Gaze = now.Attention - body.At, LoadKg = now.LoadKg };
    WorkObservation.Bedroom(S, now, ref input); DayLife.Observe(S, now, ref input, before, alpha, village.Tick * Rules.Seconds, village.Weather.Rain);
    if (now.Velocity.Squared > 0) input.WalkCycle = before.Velocity.Squared > 0 ? Walking.Blend(before.Phase, now.Phase, alpha) : now.Phase % 1;
    else input.Work = WorkObservation.Observe(S, now, before, alpha);
    if (CommonTable.Listening(input))
      foreach (ref readonly var guest in village.Residents)
        CommonTable.Listen(ref input, r.Identity.Height, guest.Position, guest.Y, guest.Identity.Height, (byte)guest.Posture, S);
    b.Pose = b.Motion.Step(input, dt); b.Last = input; if (alpha >= 1) b.Before = now;
    Wear(b);
  }
  // Whoever a run adds waits at a stall or a landing.
  struct Watch {
    internal int Clock, Surge;
    internal HutLife Host;
    internal byte Quill, Quint;
    internal byte State(Peddler cart) => cart.Cart.Arg == (byte)Person.Peddler ? Quill : Quint;
  }

  static void Waiting(Being b, Spot spot, float dt, double seconds, Watch prior, Watch now, float alpha) {
    if (Run.Keeper(spot) is Peddler cart) {
      b.Last = CartWork.Observe(S, b.Motion, cart, prior.State(cart), now.State(cart), 1, alpha, now.Clock, seconds, now.Surge);
      b.At = b.Last.Position;
      b.Pose = b.Motion.Step(b.Last, dt);
      return;
    }
    if (spot.Arg == (byte)Person.Sedge && Run.Hut != null) {
      b.Last = CounterWork.AtHome(Run.Hut, prior.Host, now.Host, 1, alpha, seconds);
      b.At = b.Last.Position;
      b.Pose = b.Motion.Step(b.Last, dt);
      Wear(b);
      return;
    }
    var at = b.At = spot.PersonAt;
    FootSupport left, right;
    if (spot.AtCounter) left = right = new FootSupport(at, spot.Y);
    else Footing(at, spot.Y, spot.Facing.Yaw, out left, out right);
    b.Last = CounterWork.Observe(spot, b.Wears.Shape.Identity, seconds, left, right);
    b.Pose = b.Motion.Step(b.Last, dt);
  }

  static partial void AddPeople(Pack pack, Chunk[] chunks, FrameFacts facts, PigmentRows rows) {
    if (!H.Davits && Environment.GetEnvironmentVariable("NOLIFE") == "1" && Environment.GetEnvironmentVariable("FOLK") == null && Environment.GetEnvironmentVariable("FOES") == null) return;
    const int wide = Figure.Bones * 3 + 1, warm = 90; const float dt = .5f / Rules.Hz;
    pack.Layout("person", Marshal.SizeOf<FigureCorner>(), "\"position\":[3,\"FLOAT\",false,0],\"normal\":[4,\"BYTE\",true,12],\"colour\":[4,\"UNSIGNED_BYTE\",true,16],\"weave\":[2,\"FLOAT\",false,20],\"bones\":[4,\"UNSIGNED_BYTE\",true,28],\"weights\":[4,\"UNSIGNED_BYTE\",true,32],\"kind\":[4,\"UNSIGNED_BYTE\",true,36]");
    var extras = Environment.GetEnvironmentVariable("FOLK"); var clock = System.Diagnostics.Stopwatch.StartNew();
    Village dayStart = null; Being[] residents = Array.Empty<Being>(); var stalls = new List<(Being Who, Spot At)>(); var crew = new Sailor[Rules.Crew];
    if (Environment.GetEnvironmentVariable("NOLIFE") != "1") {
      dayStart = new Village(S, families: Environment.GetEnvironmentVariable("FAMILIES") != "0");
      residents = dayStart.Residents.ToArray().Select(r => Dress(Outfit.Resident(Bodies, BodyShape.Resident(r.Identity.Face, r.Identity.Height), Wardrobe.For(r.Identity.Face, r.Identity.People, r.Identity.Age, r.Identity.Complexion, r.Occupation)), r.Occupation.ToString())).ToArray();
      var plan = Run ??= ThisRun(); var cast = new HuntCast(plan, Bodies); while (cast.Step()) { }
      foreach (var spot in plan.Spots) if (spot.Kind == SpotKind.Person && cast.People[spot.Arg] != null) stalls.Add((Dress(cast.People[spot.Arg], ((Person)spot.Arg).ToString()), spot));
    }
    // All views of one instant branch from the same day. A preceding
    // clip or a second camera's warm-up cannot advance the village.
    int atClock = 0, elapsed = 0;
    // As with the village, branch from an undisturbed authority clock.
    // A long shot may run past the start of the next shot.
    var house = new List<Watch> { default };
    var round = stalls.Count > 0 ? new RunState(Run) : null;
    Watch Household(int tick) {
      if (round == null || tick <= 0) return default;
      while (house.Count <= tick) {
        var prior = house[house.Count - 1];
        round.Ticks = house.Count;
        var now = new Watch { Clock = Crew.NextClock(prior.Clock, (ulong)house.Count, S.Climate.DaylightHours),
                              Surge = round.Surge };
        if (Run.Hut != null) now.Host = new HutLife(prior.Host.Next(Run, now.Clock, false));
        foreach (var cart in Run.Carts) {
          byte value = cart.Next(prior.State(cart), cart.Cold(round, now.Clock), false);
          if (cart.Cart.Arg == (byte)Person.Peddler) now.Quill = value;
          else now.Quint = value;
        }
        house.Add(now);
      }
      return house[tick];
    }
    void Advance(Village v) => NextWatch(v, crew);
    foreach (var (cam, day) in Plans.Select((c, i) => (Cam: i, Day: c.Length > 5 ? float.Parse(c[5]) : .25f)).OrderBy(c => c.Day)) {
      if (!Wanted(cam)) continue;
      string clip = Plans[cam].Skip(5).FirstOrDefault(x => x.StartsWith("clip=")); float rate = clip == null ? 30 : float.Parse(clip.Split('@')[1]);
      int pictures = clip == null ? 1 : Math.Max(1, (int)(float.Parse(clip.Substring(5).Split('@')[0]) * rate)); var added = extras == null ? new List<Being>() : Extras(extras); added.AddRange(Beside(cam));
      var watch = new ShipWatch(H); var lookout = new Boatman.Watch();
      var riders = new Sailor[Rules.Crew];
      int from = Math.Clamp((int)(day * Rules.Day), 0, Rules.Day - 1);
      // Night can run faster or slower than the wall clock. Warm the
      // motion in actual ticks, stopping at the first tick at this time.
      while (atClock < from) atClock = Crew.NextClock(atClock, (ulong)++elapsed, S.Climate.DaylightHours);
      int lead = Math.Min(elapsed, warm);
      Village village = null;
      if (dayStart != null) {
        // The flock needs a longer look back than the body solver.
        // Both observations branch from the very same village.
        while (dayStart.Tick < (ulong)Math.Max(0, elapsed - LookBack)) Advance(dayStart);
        var prior = dayStart.Save();
        watches[cam] = (elapsed, prior);
        village = Village.Restore(S, prior);
        while (village.Tick < (ulong)(elapsed - lead)) Advance(village);
      }
      if (H.Davits) {
        var (first, _) = TenderAt(Plans[cam],0);
        int id = 0;
        foreach (var b in added) if (b.Doing == "aboard" && id < riders.Length)
          riders[id++] = new Sailor { Online = true, Position = b.Start, Y = first.Floor(b.Start) };
        // A still observes work already in progress. Advance the same
        // watch from dawn without telling it where anybody is looking.
        for (int i = 0; i < from-warm; i++)
          watch.Attend(first,riders,securedGlass,i,Rules.Seconds,securedGlass.Visible);
        var hand = Dress(ShipWatch.Dress(Bodies),"watch"); hand.Doing = "watch"; added.Add(hand);
        var keeper = Dress(Boatman.Dress(Bodies),"boatman"); keeper.Doing = "pull"; added.Add(keeper);
      }
      foreach (var b in residents) { b.Motion = new BodyMotion(b.Day); b.Before = default; }
      foreach (var (b, _) in stalls) b.Motion = new BodyMotion(b.Day);
      var (eye, look) = Views[cam]; if (H.Davits) DeckCamera(Plans[cam],0,null,ref eye,ref look);
      var table = new CommonTable(S);
      var lit = new List<(FigureCorner[] Corners, int[] Faces, System.Numerics.Vector4[] Bounds)>();
      List<Being> seen = null; float[] reel = null; var sheets = new List<float>(); int stepped = 0; long triangles = 0, casting = 0;
      for (int k = 0; k < pictures; k++) {
        for (int until = warm + (int)MathF.Round(k * Rules.Hz / rate); stepped < until; stepped++) {
          if (village != null && stepped >= warm - lead) Advance(village);
          for (int half = 1; half <= 2; half++) {
            for (int i = 0; i < residents.Length; i++) Living(residents[i], village.Residents[i], half * .5f, dt, village);
            int dayTick = elapsed - warm + stepped;
            Watch prior = Household(dayTick), now = Household(dayTick + 1);
            foreach (var (b, spot) in stalls) Waiting(b, spot, dt, (dayTick + half * .5) / Rules.Hz, prior, now, half * .5f);
            foreach (var b in added) {
              if (H.Davits && (b.Doing == "aboard" || b.Doing == "pull")) Passenger(b, cam, (stepped + half*.5f - warm)/Rules.Hz, dt, riders, watch.AtBrake, ref lookout);
              else if (H.Davits && b.Doing == "watch") {
                float time = (stepped + half*.5f - warm)/Rules.Hz;
                var (craft, _) = TenderAt(Plans[cam],MathF.Max(0,time));
                int id = 0;
                foreach (var actor in added) if (actor.Doing == "aboard" && id < riders.Length)
                  riders[id++] = new Sailor { Online = true, Position = actor.At, Y = actor.Last.Bottom };
                var input = watch.Attend(craft,riders,securedGlass,(from + time*Rules.Hz + Rules.Day) % Rules.Day,dt,securedGlass.Visible);
                b.At = input.Position; b.Last = input; b.Pose = b.Motion.Step(input,dt);
                watch.Eyes(b.Rig.Eyes(b.Pose));
              }
              else Extra(b, (stepped + half * .5f) / Rules.Hz, dt);
            }
          }
        }
        if (watch.Recorded) {
          var desk = new PilotSheet(H);
          DisplayGlass(pack,rows,Fittings.Impression(Fittings.Mark(S.Seed),true),desk.Receipt,desk.Y+PilotSheet.Slate,cam:cam,picture:k);
        }
        if (village != null) {
          if (k == 0 && village.Clock != atClock) throw new InvalidDataException($"Camera {cam} advanced the village");
          Stock(cam, k, village);
        }
        if (seen == null) {
          var front = InFront(eye, look); bool Near(Being b) => V.Distance(b.Pose.Chest, eye) < 130 && (pictures > 1 || front(b.Pose.Chest - new V(2), b.Pose.Chest + new V(2)));
          seen = residents.Concat(stalls.Select(s => s.Who)).Concat(added).Where(Near).OrderBy(b => V.Distance(b.Pose.Chest, eye)).Take(Math.Min(250, 8000 / pictures)).ToList(); if (seen.Count == 0) break;
          reel = new[] { seen.Count, float.Parse(Environment.GetEnvironmentVariable("SECONDS_AT") ?? "43.1"), rate, pictures - 1 };
          // The picture, then the shadows, which come from the next coarser mesh. CASTER=0 lets the near one cast, as it used to.
          for (int cast = 0; cast < 2; cast++) {
            var corners = new List<FigureCorner>(); var faces = new List<int>();
            for (int i = 0; i < seen.Count; i++) {
              float far = V.Distance(seen[i].Pose.Chest, eye) - (pictures > 1 ? 6 : 0); int level = int.Parse(Environment.GetEnvironmentVariable("FOLKLEVEL") ?? (far < 8 ? "0" : far < 24 ? "1" : "2"));
              var cut = seen[i].Wears.Levels[cast == 1 && Environment.GetEnvironmentVariable("CASTER") != "0" ? Outfit.Caster(level) : level];
              foreach (ushort f in cut.Faces) faces.Add(corners.Count + f); foreach (var c in cut.Corners) { var v = c; v.Kind |= (uint)i; corners.Add(v); }
              // As in BodyView, each person gets the lamps at their own position.
              // Only the unlit shadow pass can share one draw across the island.
              if (cast == 0) {
                triangles += faces.Count / 3;
                lit.Add((corners.ToArray(), faces.ToArray(), new System.Numerics.Vector4[pictures]));
                corners.Clear(); faces.Clear();
              }
            }
            if (cast == 0) continue;
            casting = faces.Count / 3;
            pack.Mesh("people", "person", corners.ToArray(), faces.ToArray(), default, default, "People.People", "shade", "People.Shadows", twosided: true, everywhere: true, cam: cam,
              extra: reel);
          }
        }
        foreach (var b in seen) foreach (var foot in new[] { b.Pose.LeftFoot, b.Pose.RightFoot }) Stands(cam, k, c => c.Foot(foot.Sole, foot.Forward, foot.Normal, foot.Pressure));
        for (int i = 0; i < seen.Count; ++i) {
          var b = seen[i];
          lit[i].Bounds[k] = new System.Numerics.Vector4(b.Pose.Pelvis, b.Wears.Shape.DrawSize * .5f);
          b.Rig.Solve(b.Pose); int at = sheets.Count; sheets.AddRange(b.Rig.Bones); sheets.AddRange(new float[] { -1000, 0, b.Wears.Hide, b.Wears.Shape.Height });
          for (int bone = 0; bone < Figure.Bones; bone++) { sheets[at + bone * 12 + 3] += b.Rig.Origin.X; sheets[at + bone * 12 + 7] += b.Rig.Origin.Y; sheets[at + bone * 12 + 11] += b.Rig.Origin.Z; }
        }
        Held(pack, rows, seen, cam, pictures > 1 ? k : -1, table); Burn(cam, k, seen);
      }
      if (seen.Count == 0) continue;
      foreach (var suit in lit)
        pack.Mesh("people", "person", suit.Corners, suit.Faces, default, default, "People.People", "opaque", twosided: true, everywhere: true, cam: cam,
          at: $"\"lampBox\":{pack.Put(suit.Bounds)}", extra: reel);
      pack.Texture("_Bones", "2d", "rgba32f", wide, seen.Count * pictures, 1, Bytes(sheets.ToArray()), "clamp", generate: false, cam: cam);
      Console.WriteLine($"  people for camera {cam}: {seen.Count}, {triangles} triangles, {casting} casting, {clock.ElapsedMilliseconds} ms: " + string.Join(", ", seen.Take(24).Select(b => $"{b.Who}{(b.Before.Body.Visible ? " " + (Job)b.Before.Pose : "")} {V.Distance(b.Pose.Chest, eye):F0} m at {b.At.X:F1},{b.At.Z:F1}")));
      clock.Restart();
    }
  }
  // What is in somebody's hands, so that a grip can be judged.
  static void Held(Pack pack, PigmentRows rows, List<Being> seen, int cam, int picture, CommonTable table) {
    var points = new List<DistrictCorner>(); var ids = new List<int>();
    void Part(Fittings shape, System.Numerics.Matrix4x4 m) {
      int first = points.Count; foreach (var v in shape.Vertices) points.Add(new DistrictCorner(new Fittings.Vertex(V.Transform(v.Position, m), V.TransformNormal(v.Normal, m), v.Color, v.Material, v.Detail), rows));
      foreach (int i in shape.Indices) ids.Add(i + first);
    }
    foreach (var b in seen) if (b.Holds != null) DisplayGlass(pack, rows, b.Holds, b.At + b.Facing * .52f, Floor(b.At) + .6f, b.Facing.Yaw, cam, picture);
    foreach (var b in seen) if (b.Pose.Lantern.Carried) Part(lamp ??= Fittings.HandLamp(), b.Pose.Lantern.Place);
    table.Set();
    foreach (var b in seen) table.Observe(b.Pose, b.Last);
    foreach (var cup in table.Cups) Part(Fittings.Daily(cup.What), cup.At);
    var have = new DayLife.Held[DayLife.Most];
    foreach (var b in seen) for (int i = 0, n = DayLife.Have(b.Pose, b.Last, b.Wears.Shape.Height, have); i < n; i++) Part(Fittings.Daily(have[i].What), have[i].At);
    if (ids.Count > 0) pack.Mesh("held", "corner", points.ToArray(), ids.ToArray(), default, default, "District.District", "opaque", "District.Shadows", everywhere: true, cam: cam, frame: picture);
  }
  static string[][] Plans;
}}

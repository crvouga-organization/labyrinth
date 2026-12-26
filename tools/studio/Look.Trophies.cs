using System;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.Session;
using Labyrinth.Simulation;

namespace Studio {
internal static partial class Shot {
  // Bulb refraction traces a ray through the local radii of the
  // cage. Preserve its coordinates, even on a distant second island.
  static void DisplayGlass(Pack pack, PigmentRows rows, Fittings shape, Point at, float y, float yaw = 0, int cam = -1, int picture = -1) {
    var where = new[] { at.X,y,at.Z,1,MathF.Sin(yaw),MathF.Cos(yaw),0,0 };
    pack.Mesh("relic","corner",shape.Vertices.Select(v => new DistrictCorner(v,rows)).ToArray(),shape.Indices.ToArray(),
      default,default,"District.District","opaque","District.Shadows",placed:where,everywhere:true,cam:cam,frame:picture);
  }

  static PropPose securedGlass;

  // A display study reads the actual hold from a matching checkpoint.
  // The rest of the scene is the usual Studio survey. The watch still
  // has to see a secured glass before entering it on the slate.
  static void AddTrophies(Pack pack, PigmentRows rows) {
    var desk = new PilotSheet(H);
    DisplayGlass(pack,rows,Fittings.Logbook(),desk.Journal,desk.Y);
    var glass = Fittings.Tideglass();
    securedGlass = default;
    ulong[] ordered = Array.Empty<ulong>();
    if (Environment.GetEnvironmentVariable("TROPHY_HOLD") is string file) {
      using var game = Expedition.Restore(File.ReadAllBytes(file),Both.First,Both.Second,
        new Labyrinth.Checks.Journey.SurveyContacts(yielding:true),new VillageLife(),chartDigest: SHA256.HashData(Both.Encode()));
      if (game.Island.Seed != S.Seed) throw new InvalidDataException("Trophy checkpoint is on a different landfall");
      ordered = new ulong[game.Hold.Visible];
      for (int i = 0; i < ordered.Length; i++) ordered[i] = game.Hold[i];
      if (game.Won) {
        var cargo = game[BodyId.Tideglass];
        securedGlass = new PropPose(cargo.Position,cargo.Y,cargo.Yaw);
        DisplayGlass(pack,rows,glass,cargo.Position,cargo.Y,cargo.Yaw);
      }
    }
    var page = new Fittings.LogPage(ordered,securedGlass.Visible);
    int displayed = 0;
    for (int slot = 0; slot < Fittings.Mounts; slot++) {
      ulong? id = page.Mounted(slot);
      if (id.HasValue) {
        DisplayGlass(pack,rows,glass,H.Ship+Fittings.Mount(slot),Harbor.Deck+Fittings.Shelf,Fittings.TrophyYaw(id.Value));
        displayed++;
      }
      var plate = id.HasValue ? Fittings.Seal(Fittings.Mark(id.Value)) : Fittings.Socket();
      DisplayGlass(pack,rows,plate,H.Ship+Fittings.Escutcheon(slot),Harbor.Deck+Fittings.SealHeight);
    }
    for (int i = 0; i < PilotSheet.Rows; i++)
      if (page.Line(i) is ulong id)
        DisplayGlass(pack,rows,Fittings.Impression(Fittings.Mark(id),false),
          desk.Journal+new Point(0,PilotSheet.Line(i)),desk.Y+PilotSheet.Paper);
    Console.WriteLine($"  actual hold on {S.Seed}, displayed {displayed}, current secured {securedGlass.Visible}");
  }
}}

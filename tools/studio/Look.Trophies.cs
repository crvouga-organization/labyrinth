using System;
using System.Linq;
using System.IO;
using System.Security.Cryptography;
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

  // A display study reads the actual hold from a matching checkpoint.
  // The rest of the scene is the usual Studio survey. No action is run
  // or inferred from which page or camera the operator chose.
  static void AddTrophies(Pack pack, PigmentRows rows) {
    if (!(Environment.GetEnvironmentVariable("TROPHY_HOLD") is string file)) return;
    var game = Expedition.Restore(File.ReadAllBytes(file),Both.First,Both.Second,
      new Labyrinth.Checks.Journey.SurveyContacts(yielding:true),new VillageLife(),chartDigest: SHA256.HashData(Both.Encode()));
    if (game.Island.Seed != S.Seed) throw new InvalidDataException("Trophy checkpoint is on a different landfall");
    var glass = Fittings.Tideglass();
    int start = Fittings.FirstTrophy(game.Hold.Visible,game.Won);
    int earlier = game.Hold.Visible-(game.Won ? 1 : 0);
    for (int slot = 0; slot < earlier-start; slot++) {
      var id = game.Hold[start+slot];
      DisplayGlass(pack,rows,glass,H.Ship+Fittings.Mount(slot),Harbor.Deck+Fittings.Shelf,Fittings.TrophyYaw(id));
      DisplayGlass(pack,rows,Fittings.Seal(Fittings.Mark(id)),H.Ship+Fittings.Escutcheon(slot),Harbor.Deck+Fittings.SealHeight);
    }
    if (game.Won) {
      var cargo = game[BodyId.Tideglass];
      DisplayGlass(pack,rows,glass,cargo.Position,cargo.Y,cargo.Yaw);
    }
    Console.WriteLine($"  actual hold on {S.Seed}, displayed {earlier-start}, current secured {game.Won}");
  }
}}

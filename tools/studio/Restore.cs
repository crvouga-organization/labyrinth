using System; using System.IO; using System.Linq; using Labyrinth.Contracts; using Labyrinth.Session; using Labyrinth.Simulation; using Labyrinth.World;
namespace Studio { internal static partial class Shot {
  // Open saves left by `./lab check hunt --keep`, from this build or an older one, and play on for a second.
  static void RestoreSaves(string chartFile, ulong seed, string dir) {
    var bytes = File.ReadAllBytes(chartFile); var pair = Surveyor.Read(bytes, seed);
    var digest = System.Security.Cryptography.SHA256.HashData(bytes); int good = 0;
    foreach (var file in Directory.GetFiles(dir, "*.voyage").OrderBy(f => f)) {
      var life = new VillageLife(); Expedition game = null; string tried = "";
      foreach (var d in new[] { digest, null }) try { game = Expedition.Restore(File.ReadAllBytes(file), pair.First, pair.Second, new Labyrinth.Checks.Journey.SurveyContacts(yielding: true), life, chartDigest: d); break; } catch (Exception e) { tried += e.Message + " "; }
      if (game == null) { Console.WriteLine($"FAILED {Path.GetFileName(file)}: {tried}"); continue; }
      var hands = new Command[Rules.Crew]; for (int t = 0; t < 30; t++) game.Step(hands);
      good++; Console.WriteLine($"{Path.GetFileName(file)}: edition {game.HuntPlan?.Edition}, day {game.Hunt?.Day}, threat {game.Hunt?.Threat}, {game.Checkpoint().Length} bytes");
    }
    Console.WriteLine($"{good} opened");
  }
}}

using System; using System.Collections.Generic; using System.Linq;
using Labyrinth.Contracts; using Labyrinth.Rendering;
namespace Studio {
internal static partial class Shot {
  // Studio.dll OUT SEED PAGE visits: when a butterfly or moth sits on which
  // flower, as camera lines from two metres away in the light of that hour.
  static void Visits() {
    if (S is not ILayeredIsland { Atlas: { } atlas }) return;
    var rests = new List<(Point At, float Y, string Name)>();
    foreach (var home in atlas.Wildlife.Homes)
      if (FieldGuide.Animal(home.Species).Activity == Behaviour.Pollinate && PlantSupport.VisibleFlower(S, atlas, home.Food, out var flower)) {
        PlantSupport.Bloom(flower, out var tip, out float y); rests.Add((S.Frame.ToWorld(tip), y, FieldGuide.Plant(flower.Subtype).Name)); }
    var routes = WildlifeRoutes.For(S, default); var told = new HashSet<Point>();
    foreach (var range in routes.Ranges.Where(r => r.HomeStatus == TrailEnd.Resource && AnimalWild.Knows(r.Species, out _) && r.Species.Activity == Behaviour.Pollinate))
      for (int step = 0; step < 4000; step++) {
        float day = .24f + .5f * step / 4000;
        for (int slot = 0; slot < range.Slots; slot++) {
          if (!range.ObserveSlot(day * Rules.Day, slot, out _, out var pose) || pose.Action != WildAction.Feed) continue;
          foreach (var rest in rests.Where(r => r.At.Distance(pose.At) < .06f && MathF.Abs(r.Y - pose.Y) < .08f && !told.Contains(r.At))) {
            told.Add(rest.At); float ground = S.Sample(rest.At).Y; Point eye = rest.At + Point.Forward(2.4f) * 1.7f;
            Console.WriteLine(FormattableString.Invariant($"bloom{told.Count} {eye.X:F2},{eye.Z:F2} {rest.Y - S.Sample(eye).Y + .8f:F2} {rest.At.X:F3},{rest.At.Z:F3} {rest.Y - ground:F3} {day:F5}   # {range.Species.Name} on a {rest.Name}")); }
        }
      }
    Console.WriteLine($"{told.Count} of {rests.Count} flowers have a visitor by day");
  }
}}

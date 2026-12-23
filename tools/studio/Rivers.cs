using System; using System.Linq; using Labyrinth.Contracts; using Labyrinth.World;
namespace Studio { internal static partial class Shot {
  static void Rivers() { var s=(SurveyedIsland)S; var land=s.Atlas.Land; int ch=0, lake=0, pond=0, dry=0; var hist=new int[8];
    for(int i=0;i<SurveyGrid.Count;i++){ var c=land[i]; if((c.Form&Landform.Channel)!=0)ch++; if((c.Form&Landform.Lake)!=0)lake++; if((c.Form&Landform.Pond)!=0)pond++; if(c.Depth<=0&&c.Height>Harbor.Sea+.3f){dry++; hist[Math.Min(7,(int)(c.Slope*10))]++;} }
    Console.WriteLine($"seed {s.Seed} scale {s.Scale} channel {ch} lake {lake} pond {pond} dry {dry} slope {string.Join(",",hist)} tiles {s.Ground.Tiles.Count} heat {s.Climate.HeatC} rain {s.Climate.RainMm} gap {s.CountryMetres}");
    int n=0; foreach (var i in Enumerable.Range(0,SurveyGrid.Count).Where(i=>(land[i].Form&Landform.Channel)!=0).Where((x,k)=>k%Math.Max(1,ch/6)==0)) { var p=s.Frame.ToWorld(SurveyGrid.At(i)); var d=land[i].Current; Point w=s.Frame.North.Right*d.X+s.Frame.North*d.Z; float wet=0; for(float t=-12;t<12;t+=.25f) if(s.Sample(p+w.Unit.Right*t).Depth>0) wet+=.25f; Console.WriteLine($"river{n++} {p.X:F0},{p.Z:F0} flow {w.X:F2} {w.Z:F2} wet {wet} depth {s.Sample(p).Depth:F2} y {s.Sample(p).Y:F1}"); }
  }
}}

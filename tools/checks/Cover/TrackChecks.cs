using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using Labyrinth.Simulation;
using static System.MathF;

namespace Labyrinth.Checks
{
    internal static partial class Program
    {
        static void CheckGroundTracks(CoverBeds beds, in Surface soil)
        {
            var fell = beds.Read(beds.Fell,soil);
            var crown = beds.Read(beds.Crown,soil);
            var path = beds.Read(beds.Path,soil);
            var crops = beds.Read(beds.Crops,soil);
            Require(fell.Tall > 1.45f * path.Tall && crops.Tall == path.Tall &&
                    fell.Bed.Cleared == path.Bed.Cleared && fell.Bed.SoilCm == path.Bed.SoilCm &&
                    fell.Litter == path.Litter && fell.Moisture == path.Moisture &&
                    CoverScatter.HeadHeight(.48f,fell) > CoverScatter.HeadHeight(.48f,path) &&
                    beds.Read(beds.Fell,new Surface(0,Harbor.Sea,.8f,.68f,0,0,0,default)).Regrowth == 0 &&
                    crown.Regrowth == 0 && crown.Tall < path.Tall &&
                    beds.Read(beds.Fell,soil,true).Regrowth == 0 &&
                    beds.Read(beds.Thin,soil).Regrowth < .1f * fell.Regrowth &&
                    beds.Read(beds.Dust,soil).Regrowth < .1f * fell.Regrowth,
                    "Felling mowed an idle verge or released a maintained or spent bed");

            var deer = GuideForm(Creature.Deer);
            var north = new Point(0,1);
            Point Along(float m) => new Point(-8,m-12);
            WildRange Range(int count, float metres, WildSupport contact = WildSupport.Ground)
            {
                var home = new Colony { Home = Refuge.Lair, Species = deer.Id, Population = (ushort)count };
                var at = new TrailPoint(Along(0),0,contact);
                var stay = new WildTrail(new List<TrailPoint> { at },TrailEnd.Resource);
                if (metres == 0)
                    return new WildRange(0,home,default,deer,north,stay,stay,TrailEnd.Resource);
                var end = new TrailPoint(Along(metres),0,contact,metres);
                var away = new Point(-6,metres * .5f-12);
                float leg = away.Distance(at.At);
                var back = new WildTrail(new List<TrailPoint> {
                    at,new TrailPoint(away,0,contact,leg),new TrailPoint(end.At,0,contact,2*leg)
                },TrailEnd.Resource);
                var trail = new WildTrail(new List<TrailPoint> { at,end },TrailEnd.Resource,inbound: back);
                return new WildRange(0,home,default,deer,north,trail,stay,TrailEnd.Resource);
            }

            int Visits(WildRange range, out float far)
            {
                int visits = 0;
                far = 0;
                for (int slot = 0; slot < range.Slots; ++slot)
                {
                    bool stopped = false;
                    for (int tick = 0; tick < Rules.Day; tick += Rules.Hz)
                    {
                        bool stop = range.ObserveSlot(tick,slot,out _,out var pose) && pose.Travel > 0 &&
                                    (pose.Action == WildAction.Feed || pose.Action == WildAction.Search);
                        if (stop && !stopped) ++visits;
                        if (stop) far = Max(far,pose.Travel);
                        stopped = stop;
                    }
                }
                return visits;
            }

            var steady = Range(7,16);
            var trips = steady.DailyPassages(false);
            float radius = new WildSpace(deer,new WildPose(default,0,north,0,1,0,
                WildAction.Return,WildSupport.Ground,0)).Radius;
            Require(trips.Visits == Visits(steady,out float far) && trips.Reach == far && far == 16 &&
                    !trips.Retraces && steady.DailyPassages(true).Visits == 0 &&
                    radius == .31f * deer.Length + .02f && steady.Tread < radius,
                    "Daily visits or underfoot width drifted from walking contacts");
            var road = new CoverSurvey.FootTracks(new[] { steady });
            var light = new CoverSurvey.FootTracks(new[] { Range(1,16) });
            float worn = road.At(Along(8));
            Require(worn > light.At(Along(8)) && light.At(Along(8)) > 0 &&
                    worn == road.At(new Point(-6,-4)) && road.At(new Point(-7,-4)) == 0 &&
                    road.At(new Point(-8.125f,-4)) == road.At(new Point(-7.875f,-4)),
                    "A missed return, a wide tread or a tile seam displaced a run");

            var laid = fell;
            RegionalCover.Grow(ref laid,default,soil,false,false,worn);
            var passing = fell;
            RegionalCover.Grow(ref passing,default,soil,false,false,.02f);
            var pigment = new LandMottle(default);
            Require(laid.Tall < .6f*fell.Tall && laid.Wear == fell.Wear && laid.Pressed > .45f &&
                    passing.Pressed == 0 && passing.Tall > laid.Tall && passing.Room == laid.Room &&
                    pigment.Turf(laid,.1f,.3f) == pigment.Turf(fell,.1f,.3f),
                    "A run failed to lay the grass or stripped the soil like a cart");
            var still = Range(7,0);
            var noTrack = new CoverSurvey.FootTracks(new[] { still, Range(7,16,WildSupport.Water) });
            Require(still.DailyPassages(false).Visits == 0 && noTrack.At(Along(0)) == 0 &&
                    noTrack.At(Along(8)) == 0,"An idle or swimming animal wore down the turf");
            var search = Range(7,1800);
            var turn = search.DailyPassages(false);
            var line = new CoverSurvey.FootTracks(new[] { search });
            Require(turn.Visits == 1 && Visits(search,out float reach) == 1 && turn.Retraces &&
                    reach == turn.Reach && reach > 2 && reach < 1800 &&
                    line.At(Along(reach-1)) > 0 && line.At(Along(reach+1)) == 0 &&
                    line.At(new Point(-6,888)) == 0,
                    "A partial journey used the far end or the separate homeward track");
        }
    }
}

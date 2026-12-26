using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;

namespace Labyrinth.Rendering
{
    internal sealed partial class CoverSurvey
    {
        readonly FootTracks tracks;

        internal sealed class FootTracks
        {
            // The atlas records grazing and traffic on a four-metre grid. Within
            // it, depress soft growth along the narrow line actually underfoot
            // in an undisturbed day. Never write this into a cart or building pad.
            readonly Dictionary<long, List<Track>> tiles = new Dictionary<long, List<Track>>();

            readonly struct Track
            {
                internal readonly Point A, Leg;
                internal readonly float Inverse, Radius, Pressure;

                internal Track(Point a, Point leg, float radius, float pressure)
                {
                    A = a;
                    Leg = leg;
                    Inverse = 1 / leg.Squared;
                    Radius = radius;
                    Pressure = pressure;
                }

                internal float At(Point p, float inset = 0)
                {
                    Point q = p - A;
                    float d2 = (q - Leg * Rules.Clamp(q.Dot(Leg) * Inverse,0,1)).Squared;
                    float radius = Radius - inset;
                    if (d2 >= radius * radius) return 0;
                    return Pressure * Rules.Ease((radius - Sqrt(d2)) / CoverMap.Texel);
                }
            }

            internal FootTracks(IReadOnlyList<WildRange> ranges)
            {
                foreach (var range in ranges)
                {
                    if (!range.Walking) continue;
                    ReadTrack(range,false);
                    ReadTrack(range,true);
                }
            }

            void ReadTrack(WildRange range, bool water)
            {
                var (visits, reach, retraces) = range.DailyPassages(water);
                if (visits == 0) return;
                WildTrail way = water ? range.Water : range.Food;
                bool shared = retraces || way == way.Inbound;
                float length = range.Species.Length;
                // Daily swept area scales with squared body length, as in the
                // atlas. Light traffic bruises blades. Repeated trips still
                // leave some green through the centre of a run.
                float swept = visits * length * length;
                float radius = range.Tread + CoverMap.Texel * .5f;
                MarkTrack(way,reach,radius,shared ? 2 * swept : swept);
                if (!shared) MarkTrack(way.Inbound,way.Inbound.Length,radius,swept);
            }

            void MarkTrack(WildTrail way, float reach, float radius, float swept)
            {
                float pressure = .35f * swept / (swept + 18);
                if (pressure < .01f) return;
                for (int i = 1; i < way.Count; ++i)
                {
                    var a = way[i-1];
                    if (a.Along >= reach) break;
                    var b = way[i];
                    if (a.Support != WildSupport.Ground || b.Support != WildSupport.Ground ||
                        b.Along <= a.Along) continue;
                    Point leg = (b.At - a.At) * Min(1,(reach - a.Along) / (b.Along - a.Along));
                    if (leg.Squared < .000001f) continue;
                    // A single straight crossing can have dozens of stations
                    // for changes in grade. Join only complete runs on solid
                    // ground, inside one millimetre of the initial bearing.
                    while (i+1 < way.Count)
                    {
                        var next = way[i+1];
                        if (next.Support != WildSupport.Ground || next.Along > reach) break;
                        Point span = next.At-a.At;
                        float off = span.Dot(leg.Right);
                        if (span.Squared > Tile*Tile || span.Dot(leg) <= (b.At-a.At).Dot(leg) ||
                            off*off > .000001f*leg.Squared) break;
                        b = next;
                        ++i;
                    }
                    if (b.Along <= reach) leg = b.At-a.At;
                    Add(a.At, leg, radius, pressure);
                }
            }

            internal FootTracks() { }

            internal void Add(Point fromPoint, Point leg, float radius, float pressure)
            {
                if (leg.Squared < .000001f) return;
                var track = new Track(fromPoint,leg,radius,pressure);
                Point end = fromPoint + leg;
                int x0 = (int)Floor((Min(fromPoint.X,end.X)-radius) / Tile);
                int x1 = (int)Floor((Max(fromPoint.X,end.X)+radius) / Tile);
                int z0 = (int)Floor((Min(fromPoint.Z,end.Z)-radius) / Tile);
                int z1 = (int)Floor((Max(fromPoint.Z,end.Z)+radius) / Tile);
                for (int x = x0; x <= x1; ++x)
                for (int z = z0; z <= z1; ++z)
                    Listed(tiles,Key(x,z)).Add(track);
            }

            internal float At(Point p, float inset = 0)
            {
                if (!tiles.TryGetValue(Key(p),out var near)) return 0;
                // A bend or several shorter pieces do not make more journeys.
                float peak = 0;
                foreach (var track in near) peak = Max(peak,track.At(p, inset));
                return peak;
            }
        }
    }
}

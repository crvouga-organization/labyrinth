using System.Collections.Generic;
using Labyrinth.Contracts;
using static System.MathF;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // A colony keeps an opening even while its residents are away.
        // Fit that opening once from the actual trail. Later movement,
        // the view and the loading order cannot prune any more branches.
        List<Flight> Departures(Point root)
        {
            var list = new List<Flight>();
            foreach (var resident in refuges[SurveyGrid.Owner(root)].Homes)
            {
                if (!resident.Colony.Root.Equals(root) || resident.Food[0].Support != WildSupport.Perch ||
                    !WildRange.HasWingBones(resident.Species.Form)) continue;
                float length = resident.Species.Length;
                float growth = WildTrail.FlightRadius(resident.Species)-.69f;
                bool bat = resident.Species.Form == Creature.Bat;
                Trace(resident.Food);
                Trace(resident.Water);
                void Trace(WildTrail trail)
                {
                    float reach = WildTrail.Release*length;
                    V start = At(trail[0].At,trail[0].Y);
                    for (int i = 1; i < trail.Count; ++i)
                    {
                        var p = trail[i];
                        float since = trail[i-1].Along;
                        float stop = Min(reach,p.Along);
                        V end = At(p.At,p.Y);
                        // Follow the opening wings through the first stroke.
                        // One envelope over the whole step would extend the
                        // full wingspan through the folded feet on short palms.
                        V a = Middle(start,since);
                        while (since < stop)
                        {
                            float next = since < length*1.15f ? Min(stop,since+length*.24f) : stop;
                            V b = Middle(V.Lerp(start,end,(next-trail[i-1].Along)/(p.Along-trail[i-1].Along)),next);
                            if (V.DistanceSquared(a,b) > .000001f)
                                list.Add(new Flight(a,b,length*(.69f+growth*WildTrail.WingRoom(next/length))));
                            a = b;
                            since = next;
                        }
                        if (stop >= reach) break;
                        start = end;
                    }
                    V Middle(V foot, float along) =>
                        foot+(bat ? -.2f+.4f*WildTrail.WingRoom(along/length) : .27f)*length*Y;
                }
            }
            return list;
        }

        readonly struct Flight
        {
            readonly V start, step;
            readonly float radius;
            public Flight(V start, V end, float radius)
            {
                this.start = start;
                step = end-start;
                this.radius = radius;
            }

            // Closest pair on two finite segments. Once the flight meets
            // an end of the twig, project that end back onto the flight.
            public bool Meets(V from, V to, float width)
            {
                V arm = to-from, offset = start-from;
                float a = step.LengthSquared(), e = arm.LengthSquared();
                float b = V.Dot(step,arm), c = V.Dot(step,offset), f = V.Dot(arm,offset);
                float det = a*e-b*b;
                float s = det > 0 ? Rules.Clamp((b*f-c*e)/det,0,1) : 0;
                float t = Rules.Clamp((b*s+f)/Max(.0000001f,e),0,1);
                s = Rules.Clamp((b*t-c)/a,0,1);
                return (offset+step*s-arm*t).LengthSquared() < (width+radius)*(width+radius);
            }
        }
    }
}

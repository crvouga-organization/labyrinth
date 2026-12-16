using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using UnityEngine;

namespace Labyrinth.Player
{
    internal sealed class People : IDisposable
    {
        sealed class Person
        {
            public readonly BodyMotion Motion;
            public readonly BodyView View;
            public bool Seen;

            public Person(ulong identity, Material surface, ResidentAppearance? resident = null)
            {
                BodyShape shape;
                Wardrobe clothes;
                if (resident is ResidentAppearance who)
                {
                    shape = BodyShape.Resident(who.Face, who.Height);
                    clothes = Wardrobe.For(who.Face, who.People, who.Age, who.Complexion, who.Occupation);
                }
                else
                {
                    shape = BodyShape.For(identity);
                    clothes = Wardrobe.For(identity);
                }
                Motion = new BodyMotion(shape);
                View = new BodyView(shape, surface, clothes);
            }

            public void Show(BodyInput input, bool firstPerson, bool carrying, in ViewFrame frame, float dt)
            {
                if (carrying && frame.Cargo.Visible)
                {
                    input.LoadKg = Harbor.CargoKg;
                    input.Handles = Handholds.Tideglass(frame.Cargo.At, frame.Cargo.Bottom, input.Yaw);
                }
                input.Wind = frame.Wind;
                input.Rain = frame.Rain;
                View.FirstPerson(firstPerson);
                BodyPose pose = Motion.Step(input, dt);
                View.Show(pose);
                Seen = true;
            }
        }

        readonly Material surface;
        readonly Harbor harbor;
        readonly Person[] crew = new Person[Rules.Crew];
        readonly Dictionary<int, Person> residents = new Dictionary<int, Person>();
        readonly List<int> absent = new List<int>();

        public People(IIsland island, Material surface)
        {
            harbor = new Harbor(island.Port.Landing);
            this.surface = surface;
        }

        public void Show(in ViewFrame frame, float dt)
        {
            var current = frame.Current;
            for (int i = 0; i < crew.Length; i++)
            {
                Sailor sailor = frame.SailorAt(i, out Point velocity);
                if (!sailor.Online || sailor.Life == Condition.Dead)
                {
                    crew[i]?.View.Dispose();
                    crew[i] = null;
                    continue;
                }
                // Crew appearance stays with the same seat across landfalls.
                var person = crew[i] ??= new Person((ulong)i, surface);
                Supports(frame, sailor.Position, sailor.Y, sailor.Yaw, out var left, out var right);
                var input = BodyInput.Crew(sailor, velocity, left, right);
                person.Show(input, i == frame.EyeSeat, current.Grip == Grip.Player && current.Holder == i, frame, dt);
            }

            // Merge two already ID-ordered lists without allocating a per-frame map.
            var before = frame.Previous.Actors;
            int prior = 0;
            for (int i = 0; i < current.Actors.Count; i++)
            {
                ActorPose actor = current.Actors[i];
                if (actor.Kind != ActorKind.Resident || !actor.Body.Visible) continue;
                while (prior < before.Count && before[prior].Id < actor.Id) ++prior;
                var pose = prior < before.Count && before[prior].Id == actor.Id
                    ? ViewFrame.Interpolate(before[prior].Body, actor.Body, frame.Alpha) : actor.Body;
                if (!residents.TryGetValue(actor.Id, out var person))
                {
                    person = new Person(Rules.Stream(current.Island.Seed, (ulong)actor.Id), surface, actor.Appearance);
                    residents.Add(actor.Id, person);
                }
                Supports(frame, pose.At, pose.Bottom, pose.Yaw, out var left, out var right);
                var input = new BodyInput(pose.At, pose.Bottom, pose.Yaw, actor.Velocity, left, right)
                {
                    Gaze = actor.Attention - pose.At, LoadKg = actor.LoadKg
                };
                person.Show(input, false, current.Grip == Grip.Resident && current.Holder == actor.Id, frame, dt);
            }
            foreach (var pair in residents)
            {
                if (!pair.Value.Seen) { pair.Value.View.Dispose(); absent.Add(pair.Key); }
                pair.Value.Seen = false;
            }
            foreach (int id in absent) residents.Remove(id);
            absent.Clear();
        }

        void Supports(in ViewFrame frame, Point at, float bottom, float yaw,
                      out FootSupport left, out FootSupport right)
        {
            var island = frame.Current.Island;
            if (MathF.Abs(bottom - Harbor.Deck) < 0.32f)
            {
                int phase = frame.Current.Phase;
                if (harbor.OnBoat(at - frame.Boat + harbor.Boat(phase), phase))
                {
                    left = right = FootSupport.Deck(frame.Boat);
                    return;
                }
                if (harbor.OnShip(at) || harbor.OnPier(at))
                {
                    left = right = FootSupport.Deck(harbor.Ship, 2);
                    return;
                }
            }
            // A raised support (step or bridge) takes precedence over the
            // unoccupied terrain under it. Only ground has a sampled gradient.
            if (island.Port.Bridge.Contains(at) || MathF.Abs(island.Sample(at).Y - bottom) > 0.18f)
            {
                left = right = new FootSupport(at, bottom);
                return;
            }
            Point across = Point.Forward(yaw).Right * 0.105f;
            left = FootSupport.Ground(island, at - across);
            right = FootSupport.Ground(island, at + across);
        }

        public void Dispose()
        {
            foreach (var person in crew) person?.View.Dispose();
            foreach (var person in residents.Values) person.View.Dispose();
        }
    }
}

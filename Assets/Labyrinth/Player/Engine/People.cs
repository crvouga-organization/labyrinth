using System;
using System.Collections.Generic;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace Labyrinth.Player
{
    internal sealed class People : IDisposable
    {
        sealed class Person
        {
            public readonly BodyMotion Motion;
            public readonly BodyView View;
            public SpearObservation Spear;
            public VoiceObservation Voice;
            public HuntHands Hands;
            public HuntBody Body;
            public Drench Drench;
            public bool Seen;
            public float Owed;          // seconds nobody has watched

            public Person(Outfit outfit, Crowd crowd, Material tools, Mesh spear = null)
            {
                Motion = new BodyMotion(outfit);
                View = new BodyView(outfit, crowd, tools, spear);
            }

            public BodyPose Solve(BodyInput input, bool carrying, in ViewFrame frame, float dt)
            {
                if (carrying && frame.Cargo.Visible)
                {
                    input.LoadKg = Harbor.CargoKg;
                    input.Handles = Handholds.Tideglass(frame.Cargo.At, frame.Cargo.Bottom, input.Yaw);
                }
                Point local = input.Position - frame.Current.Island.Port.Harbor.Ship;
                bool sheltered = input.Bed.Active || ShipLayout.InCabin(local) ||
                    input.Bottom < Harbor.Deck - .20f && ShipLayout.Inside(local, input.Bottom) && !ShipLayout.InHatch(local) ||
                    !frame.Launch.Davits && LaunchLayout.InShade(input.Position - frame.Boat);
                input.Wind = sheltered ? default : frame.Wind;
                input.Rain = sheltered ? 0 : frame.Rain;
                Drench.Observe(frame.Current.Island, input.Position, input.Bottom, dt, frame.Launch);
                View.Wet(Drench.Line, Drench.Amount);
                return Motion.Step(input, dt);
            }

            public void Draw(in BodyPose pose, Camera eye, in ViewFrame frame, ContactShade shade)
            {
                var viewer = new Vector3(frame.Eye.X, frame.Height, frame.Eye.Z);
                View.FirstPerson(eye != null);
                View.Show(pose, viewer, eye);
                void Foot(in FootPose boot) => shade.Foot(boot.Sole, boot.Forward, boot.Normal, boot.Pressure);
                Foot(pose.LeftFoot);
                Foot(pose.RightFoot);
                Seen = true;
            }
        }

        readonly Crowd crowd;
        readonly Material surface;
        readonly Mesh spearMesh;
        readonly Mesh[] chattels;
        readonly CommonTable table;
        readonly RenderParams solid;
        readonly DayLife.Held[] held = new DayLife.Held[DayLife.Most];
        const float Told = 45; // metres at which a mug or a broom can still be made out
        readonly HuntScene hunt;
        readonly SpearSpace space;
        readonly Camera camera;
        readonly Harbor harbor;
        readonly PlayerAssets game;
        readonly IReadOnlyDictionary<int, Outfit> residentOutfits;
        readonly Person boatKeeper, watchHand;
        ShipWatch watch;
        public bool Recorded => watch.Recorded;
        Boatman.Watch keeper;
        double watchSeconds = double.NaN;
        readonly Person[] crew = new Person[Rules.Crew];
        readonly BodyPose[] aboard = new BodyPose[Rules.Crew];
        readonly Dictionary<int, Person> residents = new Dictionary<int, Person>();
        readonly List<int> absent = new List<int>();

        public People(SceneAssets assets, Crowd crowd, Material surface, Camera camera, Mesh spearMesh,
                      Mesh[] chattels, HuntScene hunt = null)
        {
            this.hunt = hunt;
            harbor = assets.Island.Port.Harbor;
            space = assets.SpearSpace;
            game = assets.Game;
            this.crowd = crowd;
            residentOutfits = assets.Residents;
            this.surface = surface;
            this.camera = camera;
            this.spearMesh = spearMesh;
            if (harbor.Davits)
            {
                boatKeeper = new Person(game.BoatKeeper,crowd,surface);
                watchHand = new Person(game.Watch,crowd,surface);
                watch = new ShipWatch(harbor);
            }
            this.chattels = chattels;
            table = new CommonTable(assets.Island);
            solid = new RenderParams(surface)
            {
                shadowCastingMode = ShadowCastingMode.On, receiveShadows = true, lightProbeUsage = LightProbeUsage.Off
            };
        }

        // A single solve feeds the camera and the visible body. The lens
        // must be in place before projecting the first-person sleeves.
        public void PrepareCrew(ref ViewFrame frame, IReadOnlyList<PlayContact> contacts, float dt)
        {
            var current = frame.Current;
            for (int i = 0; i < crew.Length; i++)
            {
                Sailor sailor = frame.SailorAt(i, out Point velocity);
                if (!sailor.Online || sailor.Life == Condition.Dead)
                {
                    crew[i]?.View.Dispose();
                    crew[i] = null;
                    hunt?.Lantern(i, false, default, 0, default, 0);
                    continue;
                }
                // Crew appearance stays with the same seat across landfalls.
                var dressed = game.Crew(i);
                var person = crew[i] ??= new Person(dressed, crowd, surface, spearMesh);
                Supports(frame, sailor.Position, sailor.Y, sailor.Yaw, out var left, out var right);
                var input = BodyInput.Crew(sailor, velocity, left, right);
                if (hunt == null || current.Hunt == null)
                    input.Spear = person.Spear.Observe(frame, i, sailor.Position, contacts, space);
                else
                {
                    var vital = current.Hunt.Crew[i];
                    person.View.Hold(hunt.Weapon(vital.Weapon));
                    dressed = game.Crew(i, vital.Armour);
                    input.Spear = person.Hands.Observe(current, i, frame.Alpha, space.Around(frame, i, sailor.Position));
                    person.Body.Observe(current.Crew, i, vital, frame.Alpha, dt, ref input);
                    input.Lantern = vital.Lit;
                    BodyMotion.OnLadder(ref input, current.HuntPlan, current.Hunt, i);
                }
                input.WalkCycle = frame.CrewCycle(i);
                input.RestAboard(harbor, sailor);
                input.RestAtInn(current.Island, sailor);
                if (input.Bed.Active) person.Motion.FitBed(dressed);
                float reach = ViewFrame.ReachProgress(frame.Previous, current, frame.Alpha, i);
                if (reach > 0)
                    input.Handles = Handholds.Tideglass(frame.Cargo.At, frame.Cargo.Bottom, input.Yaw, reach);
                bool free = !sailor.Moving && current.ReachingSeat != i && current.BarrelHolder != i && current.Holder != i;
                person.Motion.Bench(ref input,frame.Launch,frame.Ride,free);
                BodyMotion.AtMess(ref input,harbor,free);
                ref var stance = ref aboard[i];
                stance = person.Solve(input, current.Grip == Grip.Player && current.Holder == i, frame, dt);
                person.View.Wear(person.Motion.Clothing(dressed));
                if (hunt != null && current.Hunt != null)
                    hunt.Lantern(i, input.Lantern && stance.Lantern.Carried, sailor.Position, sailor.Y, stance.Lantern.Place, frame.Seconds);
            }
            int eye = frame.EyeSeat;
            if (eye < 0 || crew[eye] == null) return;
            float rest = crew[eye].Motion.Resting;
            if (rest > 0) frame = new ViewFrame(frame, rest, crew[eye].View.Eyes(aboard[eye]));
        }

        public void Show(in ViewFrame frame, IReadOnlyList<PlayContact> contacts, float dt, ContactShade shade)
        {
            var current = frame.Current;
            if (boatKeeper != null)
            {
                float elapsed = double.IsNaN(watchSeconds) ? 0 : (float)(frame.Seconds-watchSeconds);
                watchSeconds = frame.Seconds;
                var hand = watch.Attend(frame.Launch,current.Crew,frame.Cargo,frame.Clock,elapsed,current.Won);
                var sit = keeper.Attend(harbor,frame.Launch,frame.Ride,current.Crew,
                    current.Grip == Grip.Player ? current.Holder : -1,frame.Cargo,watch.AtBrake,elapsed);
                var row = boatKeeper.Solve(sit,false,frame,dt);
                keeper.Eyes(frame.Launch,boatKeeper.View.Eyes(row));
                boatKeeper.Draw(row,null,frame,shade);
                var look = watchHand.Solve(hand,false,frame,dt);
                watch.Eyes(watchHand.View.Eyes(look));
                watchHand.Draw(look,null,frame,shade);
            }
            for (int i = 0; i < crew.Length; i++)
                crew[i]?.Draw(aboard[i], i == frame.EyeSeat ? camera : null, frame, shade);

            // Merge two already ID-ordered lists without allocating a per-frame map.
            table.Set();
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
                    person = new Person(residentOutfits[actor.Id], crowd, surface);
                    residents.Add(actor.Id, person);
                }
                bool carrying = current.Grip == Grip.Resident && current.Holder == actor.Id;
                // Whoever is behind the player or a hill catches up every fourth frame.
                if (person.View.Unseen && !carrying && (actor.Pose != DayLife.Drinking || actor.Phase == 0) &&
                    (Time.frameCount + actor.Id) % 4 != 0)
                {
                    person.Owed += dt;
                    person.Seen = true;
                    continue;
                }
                float passed = MathF.Min(.1f, dt + person.Owed);
                person.Owed = 0;
                Supports(frame, pose.At, pose.Bottom, pose.Yaw, out var left, out var right);
                var input = new BodyInput(pose.At, pose.Bottom, pose.Yaw, actor.Velocity, left, right)
                {
                    Gaze = actor.Attention - pose.At, LoadKg = actor.LoadKg,
                    Speaking = person.Voice.Observe(current, actor, frame.Seconds, contacts)
                };
                WorkObservation.Bedroom(current.Island, actor, ref input);
                DayLife.Observe(current.Island, actor, ref input,
                    prior < before.Count ? before[prior] : default, frame.Alpha, (float)frame.Seconds, current.Rain);
                var worn = residentOutfits[actor.Id];
                if (actor.Velocity.Squared > 0)
                    input.WalkCycle = prior < before.Count && before[prior].Id == actor.Id &&
                                      before[prior].Velocity.Squared > 0
                        ? Walking.Blend(before[prior].Phase, actor.Phase, frame.Alpha) : actor.Phase % 1;
                else
                    input.Work = WorkObservation.Observe(current.Island, actor,
                        prior < before.Count ? before[prior] : default, frame.Alpha);
                if (CommonTable.Listening(input))
                    for (int j = 0; j < current.Actors.Count; ++j)
                    {
                        var guest = current.Actors[j];
                        if (guest.Appearance is ResidentAppearance who)
                            CommonTable.Listen(ref input, person.Motion.Height, guest.Body.At, guest.Body.Bottom,
                                               who.Height, guest.Pose, current.Island);
                    }
                var shown = person.Solve(input, carrying, frame, passed);
                person.View.Wear(person.Motion.Clothing(worn));
                person.Draw(shown, null, frame, shade);
                if (carrying || pose.At.Distance(frame.Eye) > Told) continue;
                table.Observe(shown, input);
                int things = DayLife.Have(shown, input, person.Motion.Height, held);
                for (int k = 0; k < things; k++)
                    Graphics.RenderMesh(solid, chattels[(int)held[k].What], 0, HuntScene.Convert(held[k].At));
            }
            foreach (var cup in table.Cups)
                if (new Point(cup.At.M41, cup.At.M43).Distance(frame.Eye) <= Told)
                    Graphics.RenderMesh(solid, chattels[(int)cup.What], 0, HuntScene.Convert(cup.At));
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
            if (frame.Launch.Contains(at))
            {
                var craft = FootSupport.Boat(frame.Launch, frame.Ride, at);
                if (MathF.Abs(bottom-craft.Y) < .32f)
                {
                    left = right = craft;
                    return;
                }
            }
            if (harbor.OnShip(at))
            {
                var aboard = FootSupport.Ship(harbor, at, bottom);
                if (MathF.Abs(bottom - aboard.Y) < .32f)
                {
                    left = right = aboard;
                    return;
                }
            }
            if (harbor.OnPier(at) && MathF.Abs(bottom - Harbor.Deck) < .32f)
            {
                left = right = FootSupport.Deck(harbor.Ship, 2);
                return;
            }
            var logs = IslandRelief.For(island).Timber;
            for (int i = 0; i < logs.Count; i++)
            {
                var log = logs[i];
                if (!log.Supports(at, out float y) || y <= island.Sample(at).Y || MathF.Abs(y - bottom) > .08f)
                    continue;
                float x = (at - log.Center).Dot(log.Along);
                float slope = (log.Top(x + .05f) - log.Top(x - .05f)) * 10;
                left = right = new FootSupport(at, y, log.Along * slope);
                return;
            }
            // Other raised supports take precedence over the bank below.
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
            boatKeeper?.View.Dispose();
            watchHand?.View.Dispose();
            foreach (var person in crew) person?.View.Dispose();
            foreach (var person in residents.Values) person.View.Dispose();
        }
    }
}

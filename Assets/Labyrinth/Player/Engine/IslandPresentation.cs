using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Motion;
using Labyrinth.Rendering;
using UnityEngine;

namespace Labyrinth.Player
{
    internal sealed class IslandPresentation : IDisposable
    {
        DistrictView district;
        Crowd crowd;
        People people;
        Animals animals;
        GuardianView[] guardians;
        Soundscape sound;
        HuntFolk folk;
        IEnumerator<object> building;                   // null once the island stands
        DistrictModels cut;                             // what of it is not up yet
        readonly List<(double Took, string Part)> pace = new List<(double, string)>();
        int frames, seen;
        ulong hummed;
        int[] given; // ticks of each puzzle's giving way that have been heard
        WheelMount wheel;
        readonly Harbor harbor;
        readonly GateSound[] gates = new GateSound[4];
        readonly Footing[] sole = new Footing[Rules.Crew];
        readonly bool[] soleKnown = new bool[Rules.Crew];
        WheelSound paddles;
        LaunchSound launch;
        BearingSound bearings;
        RoomSound rooms;
        readonly TimberLookout lookout;
        TransferSound transfer;
        AcousticScene scene;
        readonly List<MeshRenderer> renderers = new List<MeshRenderer>();

        public readonly IIsland Island;
        public readonly AtlasWildlife Inspector;
        public readonly uint Run;

        public void Quality(int level) => district.Quality(level);

        public IslandPresentation(SceneAssets start, Camera camera, bool silent,
                                  Func<Chunk, IEnumerable<Vector3>> repeat = null)
        {
            Island = start.Island;
            lookout = start.Plan?.Lookout;
            Inspector = start.Inspector;
            Run = start.Run;
            harbor = Island.Port.Harbor;
            cut = start.Models;
            building = Build(start, camera, silent, repeat).GetEnumerator();
        }

        // Work on the next part. True once the island stands and is in sight.
        // Nothing of it shows before that. Whoever holds this disposes of it,
        // also when a step fails.
        public bool Step()
        {
            if (building == null) return true;
            if (seen != Time.frameCount) { seen = Time.frameCount; frames++; }
            double began = Time.realtimeSinceStartupAsDouble;
            bool more = building.MoveNext();
            pace.Add((Time.realtimeSinceStartupAsDouble - began, more ? building.Current as string : "opening"));
            PageMemory.Mark(pace[pace.Count - 1].Part);
            if (more) return false;
            building = null;
            int left = cut.Left;
            cut.Dispose();
            cut = null;
            double all = 0;
            foreach (var step in pace) all += step.Took;
            pace.Sort((x, y) => y.Took.CompareTo(x.Took));
            var words = new System.Text.StringBuilder("Island opened: ").Append((int)(1000 * all)).Append(" ms of work in ")
                .Append(frames).Append(" frames. Cut and never placed: ").Append(left).Append(". Longest steps:");
            for (int i = 0; i < pace.Count && i < 6; i++) words.Append(' ').Append(pace[i].Part).Append(' ').Append((int)(1000 * pace[i].Took)).Append(';');
            Debug.Log(words.ToString());
            if (PageMemory.Tell() is string grown) Debug.Log(grown);
            pace.Clear();
            return true;
        }

        IEnumerable<object> Build(SceneAssets start, Camera camera, bool silent, Func<Chunk, IEnumerable<Vector3>> repeat)
        {
            district = new DistrictView(Island, camera, start.Game.Library, start.Chunks, start.Plan, repeat, start.Maze, start.Models, start.Water);
            foreach (object part in district.Steps()) yield return part;
            yield return "pages let go";
            crowd = new Crowd();
            people = new People(start, crowd, district.SurfaceMaterial, camera, district.SpearMesh, district.Chattels, district.Hunt);
            if (start.Plan != null)
                folk = new HuntFolk(start.Cast, start.Plan, Island, start.SpearSpace, crowd, district.SurfaceMaterial, district.Chattels,
                                    district.Hunt.Weapon(Ware.Count), district.Hunt.Ember);
            yield return "people";
            animals = new Animals(district.SurfaceMaterial, start.Wildlife, start.Animals, camera);
            yield return "animals";
            guardians = new GuardianView[start.Guardians.Length];
            for (int i = 0; i < guardians.Length; ++i)
            {
                guardians[i] = new GuardianView(start.Guardians[i], district.SurfaceMaterial, camera);
                yield return "guardians";
            }
            if (!silent)
            {
                wheel = district.Wheel;
                Works w = Island.Works;
                for (int i = 0; i < gates.Length; i++)
                    gates[i] = new GateSound(District.LiftDrum, District.LowerTie, district.SillDepth(i));
                float length = Foundations.RunnerLength(w.Pan.Distance(w.Ballast));
                bearings = new BearingSound(w, Island.Sample(w.Plate).Y,
                    Island.Sample(w.Latch).Y + District.LeverPivot, District.Sleepers(length));
                rooms = new RoomSound(Island);
                sound = Soundscape.Attach(camera, Island.Seed, timbres: start.Game.Timbres);
            }
            district.Open();
        }

        // Walks the renderers, so only the open frame meter may ask.
        public SceneCount Count(in ViewFrame f)
        {
            district.Root.GetComponentsInChildren(true, renderers);
            int shown = 0;
            foreach (var r in renderers) if (r.isVisible) ++shown;
            return new SceneCount(renderers.Count, shown, district.LampCount, f.Current.Actors.Count);
        }

        public void PrepareCrew(ref ViewFrame frame, IReadOnlyList<PlayContact> contacts, float dt) =>
            people.PrepareCrew(ref frame, contacts, dt);

        public void Show(in ViewFrame f, IReadOnlyList<PlayContact> contacts, float dt)
        {
            var a = f.Previous;
            var b = f.Current;
            district.Show(f.Boat, f.Clock, f.Seconds, f.Wind, f.Rain, f.Ride, f.Launch);
            district.ShowMechanisms(f.Blend(a.Entrance, b.Entrance), f.Blend(a.Gate, b.Gate),
                f.Blend(a.Shortcut, b.Shortcut), f.Blend(a.Sluice, b.Sluice));
            district.ShowPlates(f.Blend(a.PanDepression, b.PanDepression), f.Blend(a.PlateDepression, b.PlateDepression));
            district.ShowLever(b.Tick, contacts);
            district.ShowFruit(ViewFrame.Interpolate(a.Fruit, b.Fruit, f.Alpha));
            district.ShowCargo(f.Cargo.At, f.Cargo.Bottom, f.Cargo.Yaw, f.Cargo.Visible);
            district.ShowChest(b.LidTicks);
            if (f.Ballast.Visible) district.ShowBallast(f.Ballast.At, f.Ballast.Bottom, f.Ballast.Yaw);
            if (f.Barrel.Visible) district.ShowBarrel(f.Barrel.At, f.Barrel.Bottom, f.Barrel.Yaw);
            district.ShowTrophies(b.EarlierVoyages);
            if (sound != null) Listen(f, contacts);
            people.Show(f, contacts, dt, district.Contacts);
            animals.Show(f, district.Contacts);
            if (sound != null)
                for (int i = 0; i < animals.Cries; i++)
                {
                    var cry = animals.Cry(i);
                    byte tone = cry.Kind switch { AnimalKind.Gull => 0, AnimalKind.Crow => 1, AnimalKind.Dog => 2, _ => 3 };
                    Emit(new SoundContact(Cue.Beast, new Point(cry.At.X, cry.At.Z), cry.At.Y, cry.Loud, b.Tick * 32 + (ulong)i, tone: tone));
                }
            if (b.Hunt != null && district.Hunt != null) Hunt(f, contacts, dt);
            foreach (var guardian in guardians)
            {
                guardian.Show(f, contacts, district.Contacts);
                var hit = guardian.Onset;
                if (sound != null && hit.Kind == ContactKind.Voice)
                    Emit(new SoundContact(Cue.Call, hit.At, hit.Y, hit.Loudness, hit.Sequence,
                        guardian: Guardians.KindOf(hit.Source)));
            }
            crowd.Upload();
            district.ShowContacts();
            Wet(f, contacts);
        }

        // Whatever touches the water leaves a mark on it.
        void Wet(in ViewFrame f, IReadOnlyList<PlayContact> contacts)
        {
            var view = f.Current;
            Point eye = f.Eye;
            double now = f.Seconds;
            float rain = f.Rain;
            for (int i = 0; i < contacts.Count; i++)
                if (contacts[i].Kind == ContactKind.Foot || contacts[i].Kind == ContactKind.Splash)
                    district.Strike(contacts[i].At, contacts[i].Y, contacts[i].Loudness * (contacts[i].Kind == ContactKind.Splash ? 1 : .6f), now, rain);
            void Body(int id, Point at, float y, float high, float wide)
            {
                if ((at - eye).Squared < 1600) district.Dip(id, at, y, high, wide, now, rain);
            }
            for (int i = 0; i < view.Crew.Count; i++)
                if (view.Crew[i].Active) { var who = f.SailorAt(i, out _); Body(i, who.Position, who.Y, 1.7f, .22f); }
            if (f.Cargo.Visible && view.Grip == Grip.Free) Body(100, f.Cargo.At, f.Cargo.Bottom, 2 * Harbor.CargoHalfHeight, Harbor.CargoRadius);
            if (f.Barrel.Visible) Body(101, f.Barrel.At, f.Barrel.Bottom, .9f, .4f);
            if (view.Hunt != null)
            {
                for (int i = 0; i < view.Hunt.FoeCount; i++)
                {
                    ref readonly var foe = ref view.Hunt.Foes[i];
                    if (foe.Alive) Body(1000 + i, foe.At, foe.Y, Foes.Card(foe.Kind).Height, Foes.Card(foe.Kind).Radius);
                }
                if (view.Hunt.Piles.Count > 0)
                {
                    var craft = harbor.Passage(view.Phase);
                    for (int i = 0; i < view.Hunt.Piles.Count; i++)
                    {
                        var pile = view.Hunt.Piles[i];
                        if (!pile.OnLaunch(harbor, craft) && !ShipLayout.Inside(pile.At - harbor.Ship, pile.Y))
                            Body(200 + i, pile.At, pile.Y, .3f, .18f);
                    }
                }
            }
            Point went = harbor.Boat(view.Phase) - harbor.Boat(f.Previous.Phase);
            district.Sail(f.Boat, went * (Rules.Hz / (float)Math.Max(1, view.Tick - f.Previous.Tick)), now, rain);
        }

        void Listen(in ViewFrame f, IReadOnlyList<PlayContact> contacts)
        {
            var view = f.Current;
            float shelter = 0;
            for (int i = 0; i < Island.Plots.Count; ++i)
            {
                var walls = Island.Plots[i].Walls;
                if (walls.Contains(f.Eye) && f.Height < walls.Top) { shelter = 1; break; }
            }
            scene = AcousticScene.Observe(Island, f.Eye, f.Height, f.Yaw, f.Wind, f.Rain,
                view.Grip != Grip.Free || view.Won, shelter,
                HuntWords.Around(view, f.Eye), HuntWords.Surge(view), animals.Song, animals.Dark);
            sound.SetScene(scene);
            var works = Island.Works;
            for (int i = 0; i < contacts.Count; ++i)
            {
                var e = contacts[i];
                if (e.Kind == ContactKind.Foot || e.Kind == ContactKind.Splash)
                {
                    bool splash = e.Kind == ContactKind.Splash;
                    float pressure = splash ? e.Loudness : MathF.Min(e.Loudness, 0.72f);
                    Step(e.At, e.Y, view.Phase, pressure, e.Sequence, splash, e.Source);
                    continue;
                }
                if (e.Kind == ContactKind.Secure && !view.Won) continue;
                if (e.Kind == ContactKind.Mechanism)
                {
                    var hit = new MechanismHit(e.Tick, e.Sequence, e.Source, e.At, e.Loudness);
                    if (bearings.Strike(hit, out var impact) ||
                        gates[0].Strike(hit, works.Entrance, view.Entrance, out impact) ||
                        gates[1].Strike(hit, works.Lock, view.Gate, out impact) ||
                        gates[2].Strike(hit, works.Shortcut, view.Shortcut, out impact) ||
                        gates[3].Strike(hit, works.Sluice, view.Sluice, out impact))
                    {
                        Emit(impact);
                        continue;
                    }
                }
                if (e.Kind >= ContactKind.Hit) { Fight(e, view); continue; }
                // The guardian's jaw and voice accept the same onset.
                if (e.Kind == ContactKind.Voice && Guardians.KindOf(e.Source) != GuardianKind.None) continue;
                Cue cue = e.Kind switch
                {
                    ContactKind.Voice => Voice(view.Actors, e.Source),
                    ContactKind.Bell => Cue.Bell,
                    ContactKind.Thrust => Cue.Thrust,
                    ContactKind.Secure => Cue.Bank,
                    ContactKind.Chest => Cue.Discovery,
                    ContactKind.Grip => Cue.Lift,
                    ContactKind.Trade or ContactKind.Rescue => Cue.Latch,
                    _ => Cue.Mechanism
                };
                Emit(new SoundContact(cue, e.At, e.Y, e.Loudness, e.Sequence));
            }

            var load = view.Ballast;
            if (bearings.Slide(view.Tick, load.At, load.Bottom, load.Visible, out var skid)) Emit(skid);
            Gate(0, view.Tick, works.Entrance, view.Entrance);
            Gate(1, view.Tick, works.Lock, view.Gate);
            Gate(2, view.Tick, works.Shortcut, view.Shortcut);
            Gate(3, view.Tick, works.Sluice, view.Sluice);
            if (transfer.Observe(view.Tick, view.Shortcut, District.TransferDrum, out float knock) &&
                District.HasGuideSockets(Island))
            {
                Knock(works.Lock, view.Tick, knock);
                Knock(works.Shortcut, view.Tick, knock);
            }
            if (paddles.Observe(view.Tick, wheel.Center, wheel.Axle, wheel.Axis, wheel.Radius, wheel.Immersion,
                wheel.Paddles, wheel.Angle(f.Seconds), wheel.Entry, out var contact)) Emit(contact);
            Span<SoundContact> boat = stackalloc SoundContact[LaunchSound.Capacity];
            int heard = launch.Observe(harbor, view.Tick, view.Phase, boat);
            for (int i = 0; i < heard; ++i) Emit(boat[i]);
        }

        void Hunt(in ViewFrame f, IReadOnlyList<PlayContact> contacts, float dt)
        {
            var view = f.Current;
            var before = f.Previous.Hunt ?? view.Hunt;
            for (int i = 0; i < contacts.Count; i++)
            {
                var e = contacts[i];
                if (e.Kind == ContactKind.Burst)
                {
                    // The missile is gone by now. The last view still has it.
                    int kind = 1;
                    float near = 9;
                    foreach (var m in before.Missiles)
                        if (m.Kind != 0 && (m.At - e.At).Squared < near) { near = (m.At - e.At).Squared; kind = m.Kind; }
                    district.Hunt.Burst(kind, e.At, e.Y, f.Seconds, kind == 1 ? .5f : kind == 4 ? 3.2f : 2.4f);
                }
                else if (e.Kind == ContactKind.Hit) district.Hunt.Burst(3, e.At, e.Y, f.Seconds, .4f);
            }
            district.Hunt.Show(before, view.Hunt, f.Alpha, f.Seconds, new Vector3(f.Eye.X, f.Height, f.Eye.Z),
                district.Contacts, harbor, view.Phase, f.Launch, f.Ride);
            folk.Show(f, dt, district.Contacts);
            bool burning = view.Hunt.Awake && !view.Won && view.HuntPlan.Curse == Curse.Burning;
            district.Hunt.Shine(burning, f.Cargo.At, f.Cargo.Bottom);
            Solve(view);
            // It hums wherever it is, and everything in the maze can hear it.
            if (sound == null || !view.Hunt.Awake || view.Won || view.HuntPlan.Curse != Curse.Singing || view.Tick < hummed) return;
            hummed = view.Tick + 47;
            Emit(new SoundContact(Cue.Chime, f.Cargo.At, f.Cargo.Bottom + .3f, .34f, view.Tick, tone: (byte)(view.Tick / 47 % 3 + 1)));
        }

        // Ticks after a puzzle is solved: a crack, stone dragged over stone, three
        // notes that climb over it, and the weight coming to rest.
        static readonly (int At, Cue Cue, float Energy, byte Tone)[] giving =
        {
            (0, Cue.Break, .7f, 0), (2, Cue.Mechanism, 1.5f, 0), (9, Cue.Mechanism, 1, 0), (12, Cue.Chime, .55f, 1), (16, Cue.Mechanism, 1.1f, 0), (21, Cue.Chime, .65f, 2),
            (24, Cue.Mechanism, .9f, 0), (31, Cue.Mechanism, 1, 0), (32, Cue.Chime, .85f, 3), (38, Cue.Mechanism, .8f, 0), (46, Cue.Mechanism, .8f, 0), (56, Cue.Mechanism, 1.8f, 0)
        };

        void Solve(PlaySnapshot view)
        {
            var live = view.Hunt.Puzzles;
            bool first = given == null || given.Length != live.Length;
            if (first) given = new int[live.Length];
            for (int i = 0; i < live.Length; i++)
            {
                int then = given[i], now = given[i] = live[i].Solved ? live[i].Timer : -1;
                if (first || now <= then || sound == null) continue;
                Point at = view.HuntPlan.Puzzles[i].At;
                float y = Island.Sample(at).Y + 1;
                foreach (var step in giving)
                    if (step.At > then && step.At <= now) Emit(new SoundContact(step.Cue, at, y, step.Energy, view.Tick * 16 + (ulong)step.At, tone: step.Tone));
            }
        }

        // Every blow, growl and click at the place it happened.
        void Fight(PlayContact e, PlaySnapshot view)
        {
            void Say(Cue cue, float energy, byte tone = 0) => Emit(new SoundContact(cue, e.At, e.Y, energy, e.Sequence, tone: tone));
            FoeKind Who(int i) => view.Hunt != null && (uint)i < (uint)view.Hunt.FoeCount ? view.Hunt.Foes[i].Kind : FoeKind.Rat;
            static byte Chest(FoeKind kind) => kind switch
            {
                FoeKind.Hunter or FoeKind.Listener or FoeKind.Doorward => 2,
                FoeKind.Hound or FoeKind.Briar or FoeKind.Rival or FoeKind.Sentinel or FoeKind.Tethered or FoeKind.Lurker or FoeKind.FalseCoffer => 1,
                _ => (byte)(Foes.Boss(kind) ? 3 : 0)
            };
            switch (e.Kind)
            {
                case ContactKind.Hit: Say(Cue.Hit, .5f + .6f * e.Loudness); break;
                case ContactKind.Struck: Say(Cue.Hit, 1.4f); if (e.Loudness > .7f) Say(Cue.Growl, .35f, 1); break;
                case ContactKind.Felled: Say(Cue.Hit, 1.1f); Say(Cue.Break, .35f); break;
                case ContactKind.Growl: Say(Cue.Growl, .55f + .7f * e.Loudness, Chest(Who(e.Source))); break;
                case ContactKind.Tell:
                    if (Who(e.Source) is FoeKind.Sentinel or FoeKind.Tethered or FoeKind.Doorward) Say(Cue.Mechanism, .9f);
                    else if (Who(e.Source) is FoeKind.Lurker or FoeKind.PaleMother) Say(Cue.Growl, .8f, 1);
                    else if (Who(e.Source) is FoeKind.FeverSac) Say(Cue.Growl, .5f);
                    else if (Who(e.Source) is FoeKind.Acolyte) Say(Cue.Burst, .3f);
                    else Say(Cue.Growl, .4f + .5f * e.Loudness, Chest(Who(e.Source)));
                    break;
                case ContactKind.Burst: Say(Cue.Burst, .3f + e.Loudness); break;
                case ContactKind.Chime: Say(Cue.Chime, .5f + .5f * e.Loudness, (byte)(e.Source >= 0 ? e.Source : 4)); break;
                case ContactKind.Gain: Say(Cue.Latch, .5f); break;
                case ContactKind.Break: Say(Cue.Break, 1.2f); break;
                case ContactKind.Spikes: Say(Cue.Break, .8f); break;
                case ContactKind.Click: Say(Cue.Latch, .8f); break;
                case ContactKind.Wake: Say(Cue.Wake, 2); break;
            }
        }

        void Knock(Portal portal, ulong tick, float strength)
        {
            if (!District.TransferSeat(Island.Works, portal, out int side, out int face)) return;
            Emit(new SoundContact(Cue.Mechanism, District.TransferPin(portal, side, face),
                portal.Base + District.TransferHeight, strength, tick));
        }

        void Gate(int index, ulong tick, Portal portal, float lift)
        {
            // A confirmed strike on this leaf takes precedence over travel.
            // No latch is inferred from the height of the leaf.
            if (gates[index].Observe(tick, portal, lift, false, out var hit, out var splash)) Emit(hit);
            if (splash.Energy > 0) Emit(splash);
        }

        void Step(Point at, float y, int phase, float pressure, ulong id, bool splash, int source)
        {
            if (!splash && rooms.Step(at, y, pressure, id, out var indoor))
            {
                if ((uint)source < (uint)Rules.Crew)
                {
                    sole[source] = indoor.Surface;
                    soleKnown[source] = true;
                }
                Emit(indoor);
                return;
            }
            var ground = Island.Sample(at);
            bool deck = harbor.OnShip(at)
                ? MathF.Abs(y - ShipLayout.Bearing(at - harbor.Ship, y)) < .32f
                : harbor.OnBoat(at,phase) && MathF.Abs(y - harbor.BoatStanding(at,phase)) < .32f ||
                  harbor.OnPier(at) && MathF.Abs(y-Harbor.Deck) < .32f;
            // Grass and stone need a clear sole. A worn edge used to flip the
            // timbre on every plant and stack two samples into a crunch.
            bool wood = IslandRelief.For(Island).OnTimber(at, out float top) && top > ground.Y &&
                        MathF.Abs(y - top) < .08f;
            bool planks = !splash && (lookout?.OnTimber(at, y) == true || ground.Water <= y + .025f && bearings.Timber(at, y));
            Footing raw = deck || wood || planks || Island.Port.Bridge.Contains(at) ? Footing.Timber :
                splash || ground.Water > y + 0.025f ? Footing.Water :
                ground.Wear > 0.82f ? Footing.Stone : ground.Cover > 0.28f ? Footing.Grass : Footing.Earth;
            bool decisive = raw == Footing.Timber || raw == Footing.Water ||
                (raw == Footing.Stone && ground.Wear > 0.9f) ||
                (raw == Footing.Grass && ground.Cover > 0.62f) ||
                (raw == Footing.Earth && ground.Cover < 0.18f && ground.Wear < 0.45f);
            Footing footing = raw;
            if (!splash && (uint)source < (uint)Rules.Crew)
            {
                if (!soleKnown[source] || decisive || raw == sole[source])
                {
                    sole[source] = raw;
                    soleKnown[source] = true;
                }
                footing = sole[source];
            }
            Emit(SoundContact.Step(at, y, footing, pressure, deck ? scene.Rain : ground.Moisture, id));
        }

        // Both footfalls and calls originate in the ordered contact stream.
        // An interpolated sole landing or singing pose must never replay them.
        static Cue Voice(IReadOnlyList<ActorPose> actors, int source)
        {
            for (int i = 0; i < actors.Count && actors[i].Id <= source; ++i)
                if (actors[i].Id == source && actors[i].Kind == ActorKind.Bird) return Cue.Bird;
            return Cue.Call;
        }

        void Emit(SoundContact contact) => sound.Emit(contact.Screened(Island, scene));

        public void Dispose()
        {
            sound?.Dispose();
            if (guardians != null) foreach (var guardian in guardians) guardian?.Dispose();
            folk?.Dispose();
            animals?.Dispose();
            people?.Dispose();
            crowd?.Dispose();
            district?.Dispose();
            cut?.Dispose();
        }
    }
}

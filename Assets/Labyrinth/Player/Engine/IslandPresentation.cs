using System;
using System.Collections.Generic;
using Labyrinth.Art;
using Labyrinth.Audio;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using UnityEngine;

namespace Labyrinth.Player
{
    internal sealed class IslandPresentation : IDisposable
    {
        readonly DistrictView district;
        readonly People people;
        readonly Animals animals;
        readonly GuardianView[] guardians;
        readonly Soundscape sound;
        readonly WheelMount wheel;
        readonly Harbor harbor;
        readonly GateSound[] gates = new GateSound[4];
        readonly Footing[] sole = new Footing[Rules.Crew];
        readonly bool[] soleKnown = new bool[Rules.Crew];
        WheelSound paddles;
        BearingSound bearings;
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
            Inspector = start.Inspector;
            Run = start.Run;
            harbor = new Harbor(Island.Port.Landing);
            try
            {
                district = new DistrictView(Island, camera, start.Game.Library, start.Chunks, repeat);
                people = new People(start, district.SurfaceMaterial, camera, district.SpearMesh);
                animals = new Animals(district.SurfaceMaterial, start.Wildlife, camera);
                guardians = new GuardianView[start.Guardians.Length];
                for (int i = 0; i < guardians.Length; ++i)
                    guardians[i] = new GuardianView(start.Guardians[i], district.SurfaceMaterial, camera);
                if (!silent)
                {
                    wheel = district.Wheel;
                    Works w = Island.Works;
                    for (int i = 0; i < gates.Length; i++)
                        gates[i] = new GateSound(District.LiftDrum, District.LowerTie, district.SillDepth(i));
                    float length = Foundations.RunnerLength(w.Pan.Distance(w.Ballast));
                    bearings = new BearingSound(w, Island.Sample(w.Plate).Y,
                        Island.Sample(w.Latch).Y + District.LeverPivot, District.Sleepers(length));
                    sound = Soundscape.Attach(camera, Island.Seed, timbres: start.Game.Timbres);
                }
            }
            catch { Dispose(); throw; }
        }

        // Walks the renderers, so only the open frame meter may ask.
        public SceneCount Count(in ViewFrame f)
        {
            district.Root.GetComponentsInChildren(true, renderers);
            int shown = 0;
            foreach (var r in renderers) if (r.isVisible) ++shown;
            return new SceneCount(renderers.Count, shown, district.LampCount, f.Current.Actors.Count);
        }

        public void Show(in ViewFrame f, IReadOnlyList<PlayContact> contacts, float dt)
        {
            var a = f.Previous;
            var b = f.Current;
            district.Show(f.Boat, f.Clock, f.Seconds, f.Wind, f.Rain);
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
            foreach (var guardian in guardians)
            {
                guardian.Show(f, contacts, district.Contacts);
                var hit = guardian.Onset;
                if (sound != null && hit.Kind == ContactKind.Voice)
                    Emit(new SoundContact(Cue.Call, hit.At, hit.Y, hit.Loudness, hit.Sequence,
                        guardian: Guardians.KindOf(hit.Source)));
            }
            district.ShowContacts();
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
                view.Grip != Grip.Free || view.Won, shelter);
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
            var ground = Island.Sample(at);
            bool deck = MathF.Abs(y - Harbor.Deck) < 0.32f &&
                        (harbor.OnBoat(at, phase) || harbor.OnShip(at) || harbor.OnPier(at));
            // Grass and stone need a clear sole. A worn edge used to flip the
            // timbre on every plant and stack two samples into a crunch.
            bool wood = IslandRelief.For(Island).OnTimber(at, out float top) && top > ground.Y &&
                        MathF.Abs(y - top) < .08f;
            bool planks = !splash && ground.Water <= y + .025f && bearings.Timber(at, y);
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
            animals?.Dispose();
            people?.Dispose();
            district?.Dispose();
        }
    }
}

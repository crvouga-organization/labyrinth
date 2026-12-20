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
        AcousticScene scene;

        public readonly IIsland Island;
        public readonly AtlasWildlife Inspector;
        public readonly uint Run;

        public IslandPresentation(SceneAssets start, Camera camera, bool silent)
        {
            Island = start.Island;
            Inspector = start.Inspector;
            Run = start.Run;
            harbor = new Harbor(Island.Port.Landing);
            try
            {
                district = new DistrictView(Island, camera, start.Game.Library, start.Chunks);
                people = new People(start, district.SurfaceMaterial, camera, district.SpearMesh);
                animals = new Animals(district.SurfaceMaterial, start.Wildlife, camera);
                guardians = new GuardianView[start.Guardians.Length];
                for (int i = 0; i < guardians.Length; ++i)
                    guardians[i] = new GuardianView(start.Guardians[i], district.SurfaceMaterial, camera);
                if (!silent)
                {
                    wheel = district.Wheel;
                    sound = Soundscape.Attach(camera, Island.Seed, timbres: start.Game.Timbres);
                }
            }
            catch { Dispose(); throw; }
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

            var works = Island.Works;
            Gate(0, view.Tick, works.Entrance, view.Entrance, contacts);
            Gate(1, view.Tick, works.Lock, view.Gate, contacts);
            Gate(2, view.Tick, works.Shortcut, view.Shortcut, contacts);
            Gate(3, view.Tick, works.Sluice, view.Sluice, contacts);
            if (paddles.Observe(view.Tick, wheel.Center, wheel.Axle, wheel.Axis, wheel.Radius, wheel.Immersion,
                wheel.Paddles, wheel.Angle(f.Seconds), wheel.Entry, out var contact)) Emit(contact);
        }

        void Gate(int index, ulong tick, Portal portal, float lift, IReadOnlyList<PlayContact> heard)
        {
            // No latch is inferred from the height of a leaf.
            if (!gates[index].Observe(tick, portal, lift, false, out var contact)) return;
            // A strike on this leaf takes priority over its travel sound.
            // A simultaneous grind in the port or a second leaf must not mute it.
            for (int i = 0; i < heard.Count; ++i)
                if (heard[i].Kind == ContactKind.Mechanism &&
                    (heard[i].At - portal.Center).Squared <= portal.HalfWidth * portal.HalfWidth) return;
            Emit(contact);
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
            Footing raw = deck || wood || Island.Port.Bridge.Contains(at) ? Footing.Timber :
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

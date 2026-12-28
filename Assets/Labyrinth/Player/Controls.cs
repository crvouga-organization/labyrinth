using System;
using System.Collections.Generic;
using Labyrinth.Contracts;

namespace Labyrinth.Player
{
    [Flags]
    public enum Buttons
    {
        None = 0, W = 1, S = 2, A = 4, D = 8,
        E = 16, Q = 32, F = 64, R = 128, Z = 256, N = 512,
        One = 1024, Two = 2048, Three = 4096, Four = 8192, Run = 16384,
        Attack = 32768, Dodge = 65536, Item = 131072, Lamp = 262144
    }

    // Read held movement, button edges and accumulated pointer pixels once per
    // display frame. Send each edge once, in order, even at 144 Hz or 15 Hz.
    public sealed class Controls
    {
        readonly Queue<(Verb verb, byte slot)> edges = new Queue<(Verb, byte)>(8);
        Point walk;
        ulong sequence;
        bool focused;
        public float Yaw { get; private set; }
        public float Pitch { get; private set; }
        public byte Slot { get; private set; }
        internal Buttons Movement { get; private set; }

        // Keep a buffered stride only while the held direction still
        // agrees with the confirmed displacement to within 45 degrees.
        internal bool WalkingAlong(Point travel)
        {
            float along = walk.Dot(travel);
            return along > 0 && 2 * along * along >= walk.Squared * travel.Squared;
        }

        public void Orient(Sailor sailor)
        {
            Release();
            sequence = Math.Max(sequence, sailor.Ack);
            Yaw = sailor.Yaw;
            Pitch = sailor.Pitch;
            Slot = sailor.Selected;
        }

        public void Release()
        {
            focused = false;
            walk = default;
            Movement = Buttons.None;
            edges.Clear();
        }

        public void Sample(bool locked, Buttons keys, float dx, float dy, Preferences settings, PlaySnapshot view = null)
        {
            if (!locked) { Release(); return; }
            // Ignore a cursor warp and key edges on initial capture or focus return.
            if (!focused) { focused = true; return; }
            float speed = 0.0024f * (settings.Sensitivity / 100f);
            if (Rules.Finite(dx) && Rules.Finite(dy))
            {
                Yaw = (Yaw + dx * speed) % (2 * MathF.PI);
                Pitch = Rules.Clamp(Pitch + dy * speed * (settings.InvertY ? -1 : 1), -1.48f, 1.48f);
            }

            int Held(Buttons key) => (keys & key) == 0 ? 0 : 1;
            int right = Held(Buttons.D) - Held(Buttons.A), forward = Held(Buttons.W) - Held(Buttons.S);
            Movement = right == 0 && forward == 0 ? Buttons.None : keys & (Buttons.W | Buttons.S | Buttons.A | Buttons.D);
            walk = Command.WorldWalk(right, forward, Yaw);
            if (Held(Buttons.Run) != 0 && walk.Squared > 0) walk *= Walking.Sprint;
            for (byte i = 0; i < Rules.Slots; ++i)
                if (Held((Buttons)((int)Buttons.One << i)) != 0) Slot = i;

            void Push(Buttons key, Verb verb)
            {
                if (Held(key) != 0 && edges.Count < 8) edges.Enqueue((verb, Slot));
            }
            // A key edge sampled with a slot change must not buy an item
            // before its quote arrives. Keep other actions (e.g. rescue) live.
            bool pending = false;
            if (view != null && Slot != view.Crew[view.Seat].Selected)
                for (int i = 0; i < view.Offers.Count; ++i)
                    pending |= Prompts.Service(view.Offers[i].Kind);
            if (!pending) Push(Buttons.E, Verb.Use);
            if (view?.Hunt != null)
            {
                Push(Buttons.Attack, Verb.Attack);
                Push(Buttons.Dodge, Verb.Dodge);
                Push(Buttons.Item, Verb.Consume);
                Push(Buttons.Lamp, Verb.Lamp);
            }
            Push(Buttons.Q, Verb.Drop);
            Push(Buttons.F, Verb.Call);
            Push(Buttons.R, Verb.ResetWeight);
            Push(Buttons.Z, Verb.Sleep);
            Push(Buttons.N, Verb.New);
        }

        public Command Next(ulong acknowledged)
        {
            sequence = checked(Math.Max(sequence, acknowledged) + 1);
            var (verb, slot) = edges.Count == 0 ? (Verb.None, Slot) : edges.Dequeue();
            return new Command(sequence, walk, Yaw, Pitch, verb, slot);
        }

        internal void Follow(Command input)
        {
            Yaw = input.Yaw;
            Pitch = input.Pitch;
            Slot = input.Slot;
        }
    }
}

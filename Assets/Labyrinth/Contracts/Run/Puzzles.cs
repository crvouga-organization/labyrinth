using System;
using System.Collections.Generic;

namespace Labyrinth.Contracts
{
    // The first eight can stand in the hedge ring. The rest ask for more and
    // lie deeper. The turning pillars, the ringing bells and the weight locks
    // are older than these and keep their own rules.
    public enum PuzzleKind : byte
    {
        Lamps, Scales, Basin, Path, Shadow, Kings, Model, Drum,
        Mirrors, Channels, Organ, Stars, Clock, Heads, Echo, Watchers, Count
    }

    // What solving one is good for.
    public enum PuzzleGift : byte { Coffer, Gate, Ladder, Fire, Lights, Count }

    public enum PuzzleSound : byte { Move, Click, Tone, Fire, Water, Wrong, Solved }

    // Something a puzzle just did, for the authority to pass on. Part is the
    // piece it came from, or -1 for the whole of it.
    public readonly struct PuzzleCue
    {
        public readonly PuzzleSound Sound;
        public readonly sbyte Part;
        public readonly byte Tone;
        public PuzzleCue(PuzzleSound sound, int part = -1, int tone = 0) { Sound = sound; Part = (sbyte)part; Tone = (byte)tone; }
    }

    // Somebody near enough to matter: where they stand and whether they shout.
    public readonly struct Walker
    {
        public readonly Point At;
        public readonly bool Called;
        public Walker(Point at, bool called) { At = at; Called = called; }
    }

    // One puzzle as the seed laid it out. Local metres run to the right of the
    // way out and along it, from the middle of its court.
    public sealed class Puzzle
    {
        public PuzzleKind Kind { get; internal set; }
        public PuzzleGift Gift { get; internal set; }
        public Ring Ring { get; internal set; }
        public bool Hard => Ring == Ring.Stone;
        public int Bay { get; internal set; }
        public Point At { get; internal set; }
        public Point Ahead { get; internal set; }
        public int First { get; internal set; } = -1;   // spot of part 0, the others follow it
        public int Parts { get; internal set; }         // how many can be worked by hand
        public int Clue { get; internal set; } = -1;    // spot to read
        public int Told { get; internal set; } = -1;    // the same clue again, by the harbour road
        public int Ladder { get; internal set; } = -1;  // the first of two rungs let down when solved
        public Point[] Lamps { get; internal set; } = Array.Empty<Point>(); // stones that light the way when solved
        internal byte[] Start, Data, Key;

        public Point Place(float x, float z) => At + Ahead.Right * x + Ahead * z;
        public Point Local(Point p) { Point d = p - At; return new Point(d.Dot(Ahead.Right), d.Dot(Ahead)); }
        public int Fact(int i) => Data[i];              // painted or built for anyone to see
        public int Facts => Data.Length;
        // For whoever cuts the slabs that tell it. Nothing that plays may ask.
        public int Answer(int i) => Key[i];
    }

    // The live half. A few bytes each, the same in a save and on every screen.
    public sealed class PuzzleLive
    {
        public bool Solved, Read;
        public byte Mood, Step;
        public short Timer;
        public ushort Mask;
        public readonly byte[] Cells;
        internal PuzzleLive(Puzzle p) { Cells = (byte[])p.Start.Clone(); }

        // Ticks a solved one takes to come to rest, and how far along it is.
        public const int Settling = 60;
        public float Settled => Solved ? Timer / (float)Settling : 0;

        // Nobody by and nothing running down: leave it alone.
        public bool Resting(Puzzle p, int near)
        {
            if (Solved) return Timer >= Settling;
            if (near > 0 || Timer > 0 || Mood != 0) return false;
            for (int i = 0; p.Kind == PuzzleKind.Lamps && i < Cells.Length; i++) if (Cells[i] > 0) return false;
            return true;
        }
    }

    // What every type does. No clocks, no engine and no memory of its own, so
    // the authority, the picture and the player all ask the same questions.
    public static class Puzzles
    {
        // ---------------------------------------------------------------- lamps
        // Four bowls. The bigger one burns longer. All must burn together.
        static readonly byte[] burns = { 66, 48, 29, 12 }; // in units of four ticks
        public static int Burn(int size) => burns[size];

        // All bowls lose one measure on the same beat. Someone who feeds a
        // wick just before that beat has less time even on the first pour.
        // Once the catch is home the bowls stay full and Timer is its stroke.
        public const int OilBeat = 4, Kindling = 14; // ticks per measure, ignition level in percent
        public static float Fuel(Puzzle p, PuzzleLive live, int part) => live.Solved ? 1 :
            Math.Max(0, live.Cells[part] * OilBeat - live.Timer) / (float)(Burn(p.Fact(part)) * OilBeat);

        // Metres above the plinth's bed. A cork carries the wick, so its
        // flame follows the oil until the float comes to rest on the bottom.
        public const float OilBottom = .891f, OilDepth = .112f, WickLift = .089f;
        public static float Wick(float fuel) => OilBottom + OilDepth * fuel + WickLift;

        // --------------------------------------------------------------- scales
        public const int ScaleStones = 5, ScaleSpill = 3;
        public static int Laid(Puzzle p, PuzzleLive live)
        {
            int sum = 0;
            for (int i = 0; i < ScaleStones; i++) if ((live.Mask & 1 << i) != 0) sum += p.Data[i];
            return sum;
        }
        // Below zero while the king is heavier. It shows as the lean of the beam.
        public static int Lean(Puzzle p, PuzzleLive live) => Laid(p, live) - p.Data[ScaleStones];

        // ---------------------------------------------------------------- basin
        public const int BasinDepth = 12, Valves = 3;
        public static int Pour(Puzzle p, int valve) => p.Data[valve] - 16;
        public static int Notch(Puzzle p) => p.Data[Valves];

        // ----------------------------------------------------------------- path
        public const int PathSide = 4, PathBeat = 18;
        public const float PathPitch = 1.45f;
        public static Point PathTile(int i) => new Point((i % PathSide - 1.5f) * PathPitch, 1.95f - i / PathSide * PathPitch);
        public static int PathAt(Point local)
        {
            for (int i = 0; i < PathSide * PathSide; i++) if (Within(local, PathTile(i), PathPitch * .5f - .17f)) return i;
            return -1;
        }

        // --------------------------------------------------------------- shadow
        public const int Sizes = 4, Turns = 8;

        // ---------------------------------------------------------------- model
        public const int ModelSide = 5, ModelHere = 12;
        public const float ModelPitch = 1.22f;
        // The model lies the way the maze does, so east on it is east.
        public static Point ModelTile(int i) => new Point((i % ModelSide - 2) * ModelPitch, (i / ModelSide - 2) * ModelPitch);
        public static int ModelAt(Point world)
        {
            for (int i = 0; i < ModelSide * ModelSide; i++) if (Within(world, ModelTile(i), ModelPitch * .5f - .14f)) return i;
            return -1;
        }
        public static int ModelGoal(Puzzle p) => p.Data[0];
        public static bool ModelCourt(Puzzle p, int tile) => (p.Data[1 + tile] & 16) != 0;
        public static bool ModelOpen(Puzzle p, int tile, int way) => (p.Data[1 + tile] & 1 << way) != 0;
        public static int ModelBeside(int tile, int way)
        {
            int x = tile % ModelSide + (way == 0 ? 1 : way == 2 ? -1 : 0), z = tile / ModelSide + (way == 1 ? 1 : way == 3 ? -1 : 0);
            return (uint)x < ModelSide && (uint)z < ModelSide ? z * ModelSide + x : -1;
        }
        public static bool ModelWalked(PuzzleLive live, int tile) => (live.Cells[tile >> 3] & 1 << (tile & 7)) != 0;

        // ----------------------------------------------------------------- drum
        public const int Pads = 5, DrumBeats = 12, DrumPatience = 3;
        public const float PadRing = 2.35f, PadReach = .8f;
        public static int DrumPeriod(Puzzle p) => p.Hard ? 34 : 40;
        public static int DrumNeed(Puzzle p) => p.Hard ? 7 : 5;
        public static Point Pad(int i) { Point d = Point.Forward(i * 2 * MathF.PI / Pads); return new Point(d.X * PadRing, d.Z * PadRing - .3f); }
        public static int DrumNext(Puzzle p, PuzzleLive live) => live.Mood == 1 ? p.Data[live.Step] : -1;

        // -------------------------------------------------------------- mirrors
        public const int Grid = 3, Slots = 12;
        public const float MirrorPitch = 2.35f, SlotReach = 4.0f;
        public static Point Cell(int i, float pitch) => new Point((i % Grid - 1) * pitch, (i / Grid - 1) * pitch);
        // Three slots a side: from the left, from the right, from the back, from the front.
        public static Point Slot(int slot, float pitch, float reach)
        {
            float k = (slot % Grid - 1) * pitch;
            return (slot / Grid) switch { 0 => new Point(-reach, k), 1 => new Point(reach, k), 2 => new Point(k, -reach), _ => new Point(k, reach) };
        }
        static int Inward(int slot) => (slot / Grid) switch { 0 => 0, 1 => 2, 2 => 1, _ => 3 };
        static int Enter(int slot) => (slot / Grid) switch { 0 => slot * Grid, 1 => slot % Grid * Grid + 2, 2 => slot % Grid, _ => 6 + slot % Grid };
        static int Next(int cell, int way, out int slot)
        {
            int x = cell % Grid + (way == 0 ? 1 : way == 2 ? -1 : 0), z = cell / Grid + (way == 1 ? 1 : way == 3 ? -1 : 0);
            slot = -1;
            if ((uint)x < Grid && (uint)z < Grid) return z * Grid + x;
            slot = way == 0 ? Grid + z : way == 2 ? z : way == 3 ? 2 * Grid + x : 3 * Grid + x;
            return -1;
        }
        // A mirror stands edge on to one line, square across another, and turns
        // the light at the two between. 0 is /, 1 is |, 2 is \ and 3 is a dash.
        static int Reflect(int way, int turn) => turn switch
        {
            0 => way ^ 1, 2 => 3 - way, 1 => (way & 1) == 0 ? way ^ 2 : way, _ => (way & 1) == 1 ? way ^ 2 : way
        };
        public static int Mirror(Puzzle p, int cell)
        {
            for (int i = 3; i < p.Data.Length; i++) if (p.Data[i] == cell) return i - 3;
            return -1;
        }
        // Follows the light. Returns the slot where it leaves, or -1 if it is
        // turned back on itself. Corners are the local points it passes.
        public static int Beam(Puzzle p, ReadOnlySpan<byte> turns, List<Point> corners = null)
        {
            int cell = Enter(p.Data[0]), way = Inward(p.Data[0]);
            corners?.Add(Slot(p.Data[0], MirrorPitch, SlotReach));
            for (int n = 0; n < 24; n++)
            {
                int mirror = Mirror(p, cell);
                if (mirror >= 0)
                {
                    int to = Reflect(way, turns[mirror]);
                    if (to != way) corners?.Add(Cell(cell, MirrorPitch));
                    if (to == (way ^ 2)) return -1;
                    way = to;
                }
                cell = Next(cell, way, out int slot);
                if (cell >= 0) continue;
                corners?.Add(Slot(slot, MirrorPitch, SlotReach));
                return slot;
            }
            return -1;
        }

        // ------------------------------------------------------------- channels
        public const float ChannelPitch = 1.95f, ChannelReach = 3.75f;
        // Bit set for each side a slab is cut through to. 0 is straight, 1 a bend.
        public static int Cut(int shape, int turn) => shape == 0 ? (turn & 1) == 0 ? 5 : 10 : (1 << turn) | (1 << (turn + 1) % 4);
        // Runs the water. Wet gets one bit a slab. Returns the slot it leaves by, or -1.
        public static int Flow(Puzzle p, ReadOnlySpan<byte> turns, out int wet)
        {
            wet = 0;
            int cell = Enter(p.Data[0]), way = Inward(p.Data[0]);
            for (int n = 0; n < 24; n++)
            {
                int cut = Cut(p.Data[2 + cell], turns[cell]);
                if ((cut & 1 << (way ^ 2)) == 0) return -1;
                wet |= 1 << cell;
                int on = cut & ~(1 << (way ^ 2));
                way = on == 1 ? 0 : on == 2 ? 1 : on == 4 ? 2 : 3;
                cell = Next(cell, way, out int slot);
                if (cell < 0) return slot;
                if ((wet & 1 << cell) != 0) return -1;
            }
            return -1;
        }

        // ---------------------------------------------------------------- organ
        public const int Pipes = 4, Notes = 5, OrganBeat = 20, Fork = 4, Bellows = 5;
        // From low to high, by the names the bell voices already have.
        static readonly byte[] voices = { 0, 1, 4, 2, 3 };
        public static int Voice(int note) => voices[note];
        public static int Note(int voice) => Array.IndexOf(voices, (byte)voice);

        // The note in the air now and the pipe it comes from, or the fork. -1 for none.
        public static int Sounding(Puzzle p, PuzzleLive live, out int part)
        {
            part = -1;
            if (p.Kind != PuzzleKind.Organ || live.Mood == 0) return -1;
            int k = (Pipes * OrganBeat - live.Timer) / OrganBeat;
            if (k >= Pipes) return -1;
            part = live.Mood == 1 ? Fork : k;
            return live.Mood == 1 ? p.Key[k] : live.Cells[k];
        }

        // ---------------------------------------------------------------- stars
        public const int Sky = 9;
        public static int Constellation(Puzzle p) => p.Data[0] | p.Data[1] << 8;
        public static Point Star(Puzzle p, int i) => Cell(i, 2.2f) + new Point((p.Data[2 + i] % 8 - 3.5f) * .09f, (p.Data[2 + i] / 8 - 3.5f) * .09f - .2f);

        // ---------------------------------------------------------------- heads
        public const int HeadCount = 3;
        // Metres over each stone and each pull's own bed. The longest
        // tongue hangs under the crown and sounds the lowest note.
        public const float Mouth = 1.02f, Grip = 1.06f;
        public const int Refusal = 90;
        public static int HeadVoice(int head) => Voice(head * 2);
        public static float Lip(int head) => head == 1 ? .524f : .469f;

        // The open throat rises on a spindle while the others turn away.
        // Speech follows the turning mouth even on a second visit.
        public static (float Turn, float Rise) HeadPose(Puzzle p, PuzzleLive live, int head)
        {
            if (!live.Solved) return default;
            if (Opened(p, live) == head)
                return (0, .12f * Rules.Ease(Math.Min(1, live.Settled * 2)));
            float turn = (head == 2 ? -1 : 1) * 2.7f;
            return (turn * Rules.Ease(Math.Max(0, (live.Settled - .1f) / .9f)), 0);
        }

        // 0: the way is under that one. 1: it is not. 2: that one lies.
        public static (int Says, int About) Speech(Puzzle p, int head) => (p.Data[head] >> 4, p.Data[head] & 15);
        public static int Honest(Puzzle p) => p.Data[HeadCount];
        // Whose chain was the right one, once it has been pulled. -1 before that.
        public static int Opened(Puzzle p, PuzzleLive live) => live.Solved ? p.Key[0] : -1;
        // Whether what is said fits a way under that head with so many honest.
        internal static int Fits(Puzzle p, int under)
        {
            int ways = 0;
            for (int truth = 0; truth < 8; truth++)
            {
                bool ok = (truth & 1) + (truth >> 1 & 1) + (truth >> 2 & 1) == Honest(p);
                for (int i = 0; i < HeadCount && ok; i++)
                {
                    var (says, about) = Speech(p, i);
                    bool so = says == 0 ? about == under : says == 1 ? about != under : (truth >> about & 1) == 0;
                    ok = so == ((truth >> i & 1) != 0);
                }
                if (ok) ways++;
            }
            return ways;
        }

        // ---------------------------------------------------------------- echo
        public const int Hush = 70; // ticks of silence that end a knock

        // ------------------------------------------------------------- watchers
        public const float GazeReach = 7.2f, GazeHalf = .17f, Ward = 3.1f, Lee = -2.2f; // metres, radians, and the strip they look at
        public static int GazePeriod(Puzzle p) => p.Hard ? 230 : 270;
        public static Point Watcher(int i) => new Point(i == 1 ? 3.95f : -3.95f, 1.5f - 1.9f * i);
        // Local yaw of one head at one moment.
        public static float Gaze(Puzzle p, int head, float tick)
        {
            float a = 2 * MathF.PI * (tick % GazePeriod(p) / GazePeriod(p) + p.Data[head] / 32f);
            return (head == 1 ? -MathF.PI / 2 : MathF.PI / 2) + .82f * MathF.Sin(a);
        }
        public static bool Watched(Puzzle p, Point local, float tick, float pad = 0)
        {
            // The altar stands under their chins, where none of them can look.
            if (local.Z > Ward || local.Z < Lee || MathF.Abs(local.X) > 5) return false;
            for (int i = 0; i < 3; i++)
            {
                Point d = local - Watcher(i);
                float gap = d.Length;
                if (gap > GazeReach + pad || gap < .5f) continue;
                if (MathF.Abs(Arc(d.Yaw - Gaze(p, i, tick))) < GazeHalf + (pad + .18f) / gap) return true;
            }
            return false;
        }

        static float Arc(float a) => MathF.Atan2(MathF.Sin(a), MathF.Cos(a));
        static bool Within(Point p, Point tile, float half) => MathF.Abs(p.X - tile.X) < half && MathF.Abs(p.Z - tile.Z) < half;

        // Which floor tile or pad shines now, for whoever is watching.
        public static bool Lit(Puzzle p, PuzzleLive live, int tile)
        {
            switch (p.Kind)
            {
                case PuzzleKind.Path:
                    if (live.Solved) return Array.IndexOf(p.Key, (byte)tile) >= 0;
                    if (live.Mood == 1)
                    {
                        int at = p.Key.Length * PathBeat + 12 - live.Timer;
                        return at >= 0 && at / PathBeat < p.Key.Length && at % PathBeat < PathBeat - 4 && p.Key[at / PathBeat] == tile;
                    }
                    for (int i = 0; i < live.Step; i++) if (p.Key[i] == tile) return true;
                    return false;
                case PuzzleKind.Drum: return live.Solved || DrumNext(p, live) == tile;
                case PuzzleKind.Model: return live.Solved ? ModelWalked(live, tile) || tile == ModelGoal(p) : live.Mood == 1 && ModelWalked(live, tile);
                case PuzzleKind.Stars: return (live.Mask & 1 << tile) != 0;
                default: return false;
            }
        }

        // Ticks before each will be touched again.
        const short Slosh = 14, Toll = 60, Outcry = 110;

        // The largest value each remembered byte may have, for a careful reader.
        public static int Most(Puzzle p, int cell) => p.Kind switch
        {
            PuzzleKind.Lamps => burns[0], PuzzleKind.Basin => BasinDepth, PuzzleKind.Shadow => cell == 0 ? Sizes - 1 : Turns - 1,
            PuzzleKind.Kings => 3, PuzzleKind.Model => cell == 3 ? 1 : 255, PuzzleKind.Drum => cell == 0 ? DrumNeed(p) : DrumPatience - 1,
            PuzzleKind.Mirrors => 3, PuzzleKind.Channels => 3, PuzzleKind.Organ => Notes - 1, PuzzleKind.Clock => cell == 0 ? 11 : 3,
            _ => 0
        };

        public static bool Sound(Puzzle p, PuzzleLive live)
        {
            for (int i = 0; i < live.Cells.Length; i++) if (live.Cells[i] > Most(p, i)) return false;
            int moods = p.Kind switch { PuzzleKind.Path => 4, PuzzleKind.Model => 4, PuzzleKind.Drum => 2, PuzzleKind.Organ => 3, _ => 1 };
            int steps = p.Kind switch { PuzzleKind.Path => p.Key.Length + (live.Solved ? 1 : 0), PuzzleKind.Drum => DrumBeats, PuzzleKind.Echo => 10, _ => 1 };
            int mask = p.Kind switch { PuzzleKind.Scales => 1 << ScaleStones, PuzzleKind.Stars => 1 << Sky, _ => 1 };
            if (live.Mood >= moods || live.Step >= steps || live.Mask >= mask || live.Timer < 0) return false;
            if (live.Solved) return live.Mood == 0 && live.Timer <= PuzzleLive.Settling;
            // A clock runs only while there is something to count.
            int most = p.Kind switch
            {
                PuzzleKind.Lamps => OilBeat - 1, PuzzleKind.Basin => Slosh, PuzzleKind.Clock => Toll, PuzzleKind.Heads => Refusal, PuzzleKind.Watchers => Outcry,
                PuzzleKind.Path => live.Mood == 1 ? p.Key.Length * PathBeat + 12 : 0, PuzzleKind.Drum => live.Mood == 1 ? 2 * DrumPeriod(p) : 0,
                PuzzleKind.Organ => live.Mood != 0 ? Pipes * OrganBeat : 0, PuzzleKind.Echo => live.Step > 0 ? Hush : 0, _ => 0
            };
            bool counting = p.Kind is PuzzleKind.Path && live.Mood == 1 || p.Kind is PuzzleKind.Drum or PuzzleKind.Organ && live.Mood != 0 || p.Kind == PuzzleKind.Echo && live.Step > 0;
            if (live.Timer > most || counting && live.Timer == 0) return false;
            return p.Kind != PuzzleKind.Model || live.Mood != 2;
        }

        // Whether a hand on this piece would do anything now.
        public static bool Usable(Puzzle p, PuzzleLive live, int part)
        {
            if (live.Solved || part >= p.Parts) return false;
            switch (p.Kind)
            {
                case PuzzleKind.Basin: case PuzzleKind.Clock: case PuzzleKind.Heads: case PuzzleKind.Watchers: return live.Timer == 0;
                case PuzzleKind.Path: return live.Mood != 1;
                case PuzzleKind.Drum: case PuzzleKind.Organ: return live.Mood == 0;
                case PuzzleKind.Stars: return (live.Mask & 1 << part) == 0;
                default: return true;
            }
        }

        static void Win(PuzzleLive live, List<PuzzleCue> say, int part)
        {
            live.Solved = true;
            live.Mood = 0;
            live.Timer = 0;
            say.Add(new PuzzleCue(PuzzleSound.Solved, part));
        }

        public static void Use(Puzzle p, PuzzleLive live, int part, List<PuzzleCue> say)
        {
            if (!Usable(p, live, part)) return;
            var cells = live.Cells;
            void Say(PuzzleSound sound, int tone = 0) => say.Add(new PuzzleCue(sound, part, tone));
            switch (p.Kind)
            {
                case PuzzleKind.Lamps:
                {
                    cells[part] = burns[p.Data[part]];
                    Say(PuzzleSound.Fire);
                    if (cells[0] > 0 && cells[1] > 0 && cells[2] > 0 && cells[3] > 0) Win(live, say, part);
                    break;
                }
                case PuzzleKind.Scales:
                {
                    live.Mask ^= (ushort)(1 << part);
                    int lean = Lean(p, live);
                    Say(PuzzleSound.Move);
                    if (lean == 0) Win(live, say, part);
                    else if (lean > ScaleSpill) { live.Mask = 0; Say(PuzzleSound.Wrong); }
                    break;
                }
                case PuzzleKind.Basin:
                {
                    int level = cells[0] + Pour(p, part);
                    Say(PuzzleSound.Water);
                    live.Timer = Slosh;
                    if (level > BasinDepth) { cells[0] = 0; Say(PuzzleSound.Wrong); break; }
                    cells[0] = (byte)Math.Max(0, level);
                    if (cells[0] == Notch(p)) Win(live, say, part);
                    break;
                }
                case PuzzleKind.Path:
                    live.Mood = 1;
                    live.Step = 0;
                    live.Timer = (short)(p.Key.Length * PathBeat + 12);
                    Say(PuzzleSound.Click);
                    break;
                case PuzzleKind.Shadow:
                {
                    cells[part] = (byte)((cells[part] + 1) % (part == 0 ? Sizes : Turns));
                    Say(PuzzleSound.Move);
                    if (cells.AsSpan().SequenceEqual(p.Key)) Win(live, say, part);
                    break;
                }
                case PuzzleKind.Kings:
                {
                    Push(cells, p.Data, part);
                    Say(PuzzleSound.Move);
                    if (cells[0] + cells[1] + cells[2] + cells[3] == 0) Win(live, say, part);
                    break;
                }
                case PuzzleKind.Drum:
                    live.Mood = 1;
                    live.Step = 0;
                    live.Timer = (short)(2 * DrumPeriod(p));
                    cells[0] = cells[1] = 0;
                    Say(PuzzleSound.Tone, 0);
                    break;
                case PuzzleKind.Mirrors:
                {
                    cells[part] = (byte)((cells[part] + 1) % 4);
                    Say(PuzzleSound.Move);
                    int slot = Beam(p, cells);
                    if (slot == p.Data[1]) Win(live, say, part);
                    else if (slot >= 0 && slot == p.Data[2]) Say(PuzzleSound.Wrong);
                    break;
                }
                case PuzzleKind.Channels:
                {
                    cells[part] = (byte)((cells[part] + 1) % 4);
                    int slot = Flow(p, cells, out int wet);
                    Say((wet & 1 << part) != 0 ? PuzzleSound.Water : PuzzleSound.Move);
                    if (slot == p.Data[1]) Win(live, say, part);
                    break;
                }
                case PuzzleKind.Organ:
                    if (part < Pipes)
                    {
                        cells[part] = (byte)((cells[part] + 1) % Notes);
                        Say(PuzzleSound.Tone, Voice(cells[part]));
                        break;
                    }
                    live.Mood = (byte)(part == Fork ? 1 : 2);
                    live.Timer = Pipes * OrganBeat;
                    Say(PuzzleSound.Click);
                    break;
                case PuzzleKind.Stars:
                    if ((Constellation(p) & 1 << part) == 0) { live.Mask = 0; Say(PuzzleSound.Wrong); break; }
                    live.Mask |= (ushort)(1 << part);
                    Say(PuzzleSound.Tone, Bits(live.Mask) % 4);
                    if (live.Mask == Constellation(p)) Win(live, say, part);
                    break;
                case PuzzleKind.Clock:
                    if (part < 2)
                    {
                        cells[part] = (byte)((cells[part] + 1) % (part == 0 ? 12 : 4));
                        Say(PuzzleSound.Click);
                    }
                    else if (cells.AsSpan().SequenceEqual(p.Key)) Win(live, say, part);
                    else { live.Timer = Toll; Say(PuzzleSound.Tone, 0); Say(PuzzleSound.Wrong); }
                    break;
                case PuzzleKind.Heads:
                    if (part == p.Key[0]) { Win(live, say, part); break; }
                    live.Timer = Refusal;
                    Say(PuzzleSound.Wrong);
                    break;
                case PuzzleKind.Echo: Knock(live, say); break;
                case PuzzleKind.Watchers: Win(live, say, part); break;
            }
        }

        internal static void Push(Span<byte> kings, byte[] chain, int i)
        {
            kings[i] = (byte)((kings[i] + 1) % 4);
            kings[chain[i]] = (byte)((kings[chain[i]] + 1) % 4);
        }

        static void Knock(PuzzleLive live, List<PuzzleCue> say)
        {
            if (live.Step < 9) live.Step++;
            live.Timer = Hush;
            say.Add(new PuzzleCue(PuzzleSound.Tone, 0, Math.Min(live.Step - 1, 3)));
        }

        internal static int Bits(int mask) { int n = 0; for (; mask != 0; mask &= mask - 1) n++; return n; }

        // Once a tick, with whoever stands in its court.
        public static void Step(Puzzle p, PuzzleLive live, int tick, ReadOnlySpan<Walker> walkers, List<PuzzleCue> say)
        {
            if (live.Solved) { if (live.Timer < PuzzleLive.Settling) live.Timer++; return; }
            var cells = live.Cells;
            switch (p.Kind)
            {
                case PuzzleKind.Lamps:
                {
                    live.Timer = (short)((live.Timer + 1) % OilBeat);
                    if (live.Timer != 0) break;
                    bool died = false, left = false;
                    for (int i = 0; i < 4; i++)
                    {
                        if (cells[i] == 0) continue;
                        if (--cells[i] == 0) { died = true; say.Add(new PuzzleCue(PuzzleSound.Click, i)); }
                        else left = true;
                    }
                    if (died && !left) say.Add(new PuzzleCue(PuzzleSound.Wrong));
                    break;
                }
                case PuzzleKind.Basin: case PuzzleKind.Clock: case PuzzleKind.Heads:
                    if (live.Timer > 0) live.Timer--;
                    break;
                case PuzzleKind.Path: Tread(p, live, walkers, say); break;
                case PuzzleKind.Model: Trace(p, live, walkers, say); break;
                case PuzzleKind.Drum:
                {
                    if (live.Mood == 0 || --live.Timer > 0) break;
                    int pad = p.Data[live.Step];
                    bool there = false;
                    foreach (var w in walkers) there |= p.Local(w.At).Distance(Pad(pad)) < PadReach;
                    say.Add(new PuzzleCue(PuzzleSound.Tone, 0, there ? 1 + cells[0] % 3 : 0));
                    live.Step = (byte)((live.Step + 1) % DrumBeats);
                    live.Timer = (short)DrumPeriod(p);
                    if (there)
                    {
                        if (++cells[0] == DrumNeed(p)) Win(live, say, 0);
                        break;
                    }
                    cells[0] = 0;
                    if (++cells[1] < DrumPatience) break;
                    cells[1] = 0;
                    live.Mood = live.Step = 0;
                    live.Timer = 0;
                    say.Add(new PuzzleCue(PuzzleSound.Wrong));
                    break;
                }
                case PuzzleKind.Organ:
                {
                    if (live.Mood == 0) break;
                    int at = Pipes * OrganBeat - live.Timer--;
                    if (at % OrganBeat == 0 && at / OrganBeat < Pipes)
                    {
                        int k = at / OrganBeat;
                        say.Add(live.Mood == 1 ? new PuzzleCue(PuzzleSound.Tone, Fork, Voice(p.Key[k])) : new PuzzleCue(PuzzleSound.Tone, k, Voice(cells[k])));
                    }
                    if (live.Timer > 0) break;
                    live.Timer = 0;
                    bool played = live.Mood == 2;
                    live.Mood = 0;
                    if (!played) break;
                    if (cells.AsSpan().SequenceEqual(p.Key)) Win(live, say, Bellows);
                    else say.Add(new PuzzleCue(PuzzleSound.Wrong, Bellows));
                    break;
                }
                case PuzzleKind.Echo:
                    foreach (var w in walkers) if (w.Called && w.At.Distance(p.At) < 6.5f) Knock(live, say);
                    if (live.Step == 0 || live.Timer > 0 && --live.Timer > 0) break;
                    if (live.Step == p.Key[0]) { live.Step = 0; Win(live, say, 0); break; }
                    live.Step = 0;
                    say.Add(new PuzzleCue(PuzzleSound.Wrong, 0));
                    break;
                case PuzzleKind.Watchers:
                    if (live.Timer > 0) { live.Timer--; break; }
                    foreach (var w in walkers)
                        if (Watched(p, p.Local(w.At), tick)) { live.Timer = Outcry; say.Add(new PuzzleCue(PuzzleSound.Wrong, 0)); break; }
                    break;
            }
        }

        // Asleep until the lever shows the way. A wrong slab drops the lot, and
        // they come up again once nobody is standing on them.
        static void Tread(Puzzle p, PuzzleLive live, ReadOnlySpan<Walker> walkers, List<PuzzleCue> say)
        {
            if (live.Mood == 1)
            {
                int at = p.Key.Length * PathBeat + 12 - live.Timer;
                if (at % PathBeat == 0 && at / PathBeat < p.Key.Length) say.Add(new PuzzleCue(PuzzleSound.Tone, 0, at / PathBeat % 4));
                if (--live.Timer == 0) live.Mood = 2;
                return;
            }
            if (live.Mood == 0) return;
            if (walkers.Length == 0) { live.Mood = live.Step = 0; return; }
            bool stood = false;
            foreach (var w in walkers)
            {
                int tile = PathAt(p.Local(w.At));
                if (tile < 0) continue;
                stood = true;
                if (live.Mood == 3) continue;
                if (tile == p.Key[live.Step])
                {
                    say.Add(new PuzzleCue(PuzzleSound.Tone, 0, live.Step % 4));
                    if (++live.Step == p.Key.Length) { Win(live, say, 0); return; }
                    continue;
                }
                if (Array.IndexOf(p.Key, (byte)tile, 0, live.Step) >= 0) continue;
                live.Mood = 3;
                live.Step = 0;
                say.Add(new PuzzleCue(PuzzleSound.Wrong));
            }
            if (live.Mood == 3 && !stood) live.Mood = 2;
        }

        // Stand where you are, then walk to the mark as the walls allow.
        static void Trace(Puzzle p, PuzzleLive live, ReadOnlySpan<Walker> walkers, List<PuzzleCue> say)
        {
            var cells = live.Cells;
            if (walkers.Length == 0) { live.Mood = 0; Array.Clear(cells, 0, cells.Length); return; }
            bool stood = false;
            foreach (var w in walkers)
            {
                int tile = ModelAt(w.At - p.At);
                if (tile < 0) continue;
                stood = true;
                if (live.Mood == 3) continue;
                if (live.Mood == 0)
                {
                    if (tile != ModelHere) continue;
                    live.Mood = 1;
                    Mark(cells, tile);
                    say.Add(new PuzzleCue(PuzzleSound.Tone, -1, 0));
                    continue;
                }
                if (ModelWalked(live, tile)) continue;
                bool open = false;
                for (int way = 0; way < 4 && !open; way++)
                {
                    int from = ModelBeside(tile, way);
                    open = from >= 0 && ModelWalked(live, from) && ModelOpen(p, tile, way);
                }
                if (!open)
                {
                    // Whoever only crossed the floor by chance has done no harm.
                    bool began = Bits(cells[0]) + Bits(cells[1]) + Bits(cells[2]) + Bits(cells[3]) > 1;
                    live.Mood = 3;
                    Array.Clear(cells, 0, cells.Length);
                    say.Add(new PuzzleCue(began ? PuzzleSound.Wrong : PuzzleSound.Click));
                    continue;
                }
                Mark(cells, tile);
                say.Add(new PuzzleCue(PuzzleSound.Tone, -1, 1 + tile % 3));
                if (tile == ModelGoal(p)) { Win(live, say, -1); return; }
            }
            if (live.Mood == 3 && !stood) live.Mood = 0;
        }
        static void Mark(byte[] cells, int tile) => cells[tile >> 3] |= (byte)(1 << (tile & 7));
    }
}

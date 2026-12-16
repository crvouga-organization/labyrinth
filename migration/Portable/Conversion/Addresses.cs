using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using Labyrinth.Contracts;
using static Labyrinth.Checks.Banks;

namespace Labyrinth.Checks
{
    public sealed partial class LegacyIsland
    {
        public static IIsland Study(ulong seed)
        {
            const string pin = "migration/catalogue/islands.sha256";
            string digest = File.ReadAllText(pin).Trim();
            if (digest.Length != 64 || Convert.ToHexStringLower(Convert.FromHexString(digest)) != digest)
                throw new InvalidDataException("Invalid study catalogue identity.");
            string path = Path.Combine("content", "islands", digest);
            byte[] Read(string name, int limit)
            {
                using var file = File.OpenRead(Path.Combine(path, name));
                if (file.Length < 1 || file.Length > limit) throw new InvalidDataException("Invalid study file size.");
                byte[] content = new byte[(int)file.Length];
                file.ReadExactly(content);
                if (file.ReadByte() != -1) throw new InvalidDataException("Changing study input.");
                return content;
            }
            byte[] bytes = Read("islands.index", Persistence.IslandIndex.Limit);
            if (Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)) != digest)
                throw new InvalidDataException("Unexpected study index.");
            var index = Persistence.IslandIndex.Read(bytes);
            int n = index.PageSize(seed);
            byte[] raw = new byte[n];
            var packed = Read($"{seed}.island.br", System.IO.Compression.BrotliEncoder.GetMaxCompressedLength(n));
            using var decoder = new System.IO.Compression.BrotliDecoder();
            var result = decoder.Decompress(packed, raw, out int read, out int written);
            if (result != System.Buffers.OperationStatus.Done || read != packed.Length || written != n)
                throw new InvalidDataException("Invalid study page.");
            return index.Mount(raw, seed);
        }

        MillDrive DriveAt(int index)
        {
            var d = new Cursor(Page(source.Millrace, index, 56).Span[8..]);
            return new MillDrive(d.Point(), d.F32(), d.F32(), d.F32(), d.Point(), d.F32(),
                d.F32(), d.F32(), d.F32(), checked((int)d.U32()));
        }

        Residence[] ReadHomes(int index)
        {
            var data = new Cursor(source.Lanes);
            for (int i = 0; i < index; ++i) data.Take(checked((int)data.U32()));
            var lanes = data.Take(checked((int)data.U32()));
            if (!lanes.EndsWith(Encoding.ASCII.GetBytes("HOMEv001")))
                throw new InvalidDataException("Missing town roster.");
            var owners = new Cursor(lanes[^20..^8]);
            var grid = new Cursor(lanes);
            int west = grid.I16(), north = grid.I16(), width = grid.U16(), depth = grid.U16();
            int count = grid.U16();
            if (width == 0 || depth == 0 || count < 2 || count > 512)
                throw new InvalidDataException("Invalid walking survey.");
            grid.Take(2 + 4 * count + 4 * 9);
            int route = BinaryPrimitives.ReadUInt16LittleEndian(town.Span[33..]);
            var ledger = new Cursor(town.Span[(PathStart + route * 8)..TownGrid]);
            if (!ledger.Take(4).SequenceEqual(Encoding.ASCII.GetBytes("LOG1")))
                throw new InvalidDataException("Missing town household history.");
            int generations = ledger.Byte();
            ledger.Byte();
            ledger.Take(generations * 36);
            ReadOnlySpan<byte> households = ledger.Take(Plots.Count * 21);
            var homes = new Residence[12];
            for (int i = 0; i < homes.Length; ++i)
            {
                int plot = owners.Byte();
                int cell = checked((int)grid.U32());
                if (plot >= Plots.Count || cell >= (long)width * depth)
                    throw new InvalidDataException("Unknown plot or street approach.");
                Point approach = new Point(west + cell % width, north - cell / width) * 0.5f;
                var h = new Cursor(households[(plot * 21)..]);
                byte built = h.Byte(), residents = h.Byte();
                if (h.Byte() != 0) throw new InvalidDataException("Vacant home in resident roster.");
                Trade work = (Trade)h.Byte();
                Point workplace = h.Point();
                Block shell = Plots[plot].Walls;
                Point offset = Plots[plot].Door - shell.Center;
                bool side = MathF.Abs(offset.X) - shell.Half.X > MathF.Abs(offset.Z) - shell.Half.Z;
                Point outward = side ? new Point(MathF.Sign(offset.X), 0) : new Point(0, MathF.Sign(offset.Z));
                float extent = side ? shell.Half.X : shell.Half.Z;
                Point right = outward.Right;
                Point door = shell.Center + outward * extent + right * offset.Dot(right);
                float sill = MathF.Max(Sample(door).Y, MathF.Max(Sample(door - right * 0.5f).Y,
                    Sample(door + right * 0.5f).Y)) + 0.065f;
                Point bed = door - outward * MathF.Min(2, 2 * extent - 0.95f);
                homes[i] = new Residence(plot, approach, door, outward, bed, sill, sill + 0.028f, work,
                    workplace, built, residents, h.U16(), h.U16(), h.Byte(), h.U16(), h.U16());
            }
            return homes;
        }

        (int, Point[]) ReadDuty(int index)
        {
            var r = new Cursor(source.Commerce);
            r.Take(189 * source.Seeds.Length);
            if (!r.Take(8).SequenceEqual(Encoding.ASCII.GetBytes("WALKv001")))
                throw new InvalidDataException("Missing counter walks.");
            for (int i = 0; i < index; ++i)
            {
                r.Take(9);
                r.Take(r.U16());
            }
            if (r.U64() != Seed) throw new InvalidDataException("Wrong seller survey.");
            byte seller = r.Byte();
            int count = r.U16();
            if (Port.Abandoned || Port.Supplier == Supplier.TradingBoat)
            {
                if (seller != 255 || count != 0) throw new InvalidDataException("Unexpected resident seller.");
                return (-1, Array.Empty<Point>());
            }
            if (seller >= Homes.Count || count < 1 || count > 1024)
                throw new InvalidDataException("Invalid counter walk.");
            Point[] steps = { new Point(1, 0), new Point(0, -1), new Point(-1, 0), new Point(0, 1),
                new Point(1, -1), new Point(-1, -1), new Point(-1, 1), new Point(1, 1) };
            var path = new Point[count + 1];
            path[count] = Port.Seller;
            for (int i = count; i > 0; --i)
            {
                int d = r.Byte();
                if (d >= steps.Length) throw new InvalidDataException("Invalid counter direction.");
                path[i - 1] = path[i] + steps[d] * 0.5f;
            }
            return (seller, path);
        }
    }
}

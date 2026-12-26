using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace WalkIn
{
    /// <summary>Pictures are W x H pixels of red, green, blue, alpha, from the bottom row up.</summary>
    static class Picture
    {
        public const int W = 192, H = 108;

        static bool Near(byte[] a, int i, byte[] b, int j) => Math.Abs(a[i] - b[j]) + Math.Abs(a[i + 1] - b[j + 1]) + Math.Abs(a[i + 2] - b[j + 2]) < .06 * 765;

        /// <summary>Whether a pixel is less than 6% off from the original at that place or one of its 8 neighbours.</summary>
        static bool Same(byte[] picture, byte[] original, int x, int y)
        {
            for (int v = Math.Max(0, y - 1); v <= Math.Min(H - 1, y + 1); v++)
                for (int u = Math.Max(0, x - 1); u <= Math.Min(W - 1, x + 1); u++)
                    if (Near(picture, (y * W + x) * 4, original, (v * W + u) * 4))
                        return true;
            return false;
        }

        public static double Share(byte[] picture, byte[] original)
        {
            int n = 0;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (Same(picture, original, x, y))
                        n++;
            return n / (double)(W * H);
        }

        public static bool White(byte[] p) => p.Where((_, i) => i % 4 != 3).All(v => v == 255);

        /// <summary>A picture that a single colour would match as well says nothing about the conversion.</summary>
        public static bool Flat(byte[] p)
        {
            var middle = Enumerable.Range(0, 3).Select(c => p.Where((_, i) => i % 4 == c).OrderBy(v => v).ElementAt(W * H / 2)).ToArray();
            return new[] { new byte[3], middle }.Any(colour => Share(Enumerable.Range(0, W * H * 4).Select(i => i % 4 == 3 ? (byte)255 : colour[i % 4]).ToArray(), p) >= .9);
        }

        /// <summary>The pictures next to each other. The last tile is the last picture, with its wrong pixels in red.</summary>
        public static void Save(string file, byte[]?[] pictures, byte[]? original)
        {
            var last = pictures[^1];
            int n = pictures.Length + 1;
            var rows = new byte[H * (W * n * 3 + 1)];
            for (int y = 0; y < H; y++)
                for (int k = 0; k < n; k++)
                    for (int x = 0; x < W; x++)
                    {
                        int to = (H - 1 - y) * (W * n * 3 + 1) + 1 + (k * W + x) * 3;
                        var p = k < pictures.Length ? pictures[k] : last;
                        if (p == null)
                        {
                            rows[to] = rows[to + 1] = rows[to + 2] = 40;
                            continue;
                        }
                        if (k == n - 1 && original != null && !Same(p, original, x, y))
                        {
                            rows[to] = 255;
                            continue;
                        }
                        Array.Copy(p, (y * W + x) * 4, rows, to, 3);
                    }
            using var f = File.Create(file);
            f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            var head = new byte[13];
            BinaryPrimitives.WriteInt32BigEndian(head, W * n);
            BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), H);
            head[8] = 8;
            head[9] = 2;
            var packed = new MemoryStream();
            using (var z = new ZLibStream(packed, CompressionLevel.Optimal, true))
                z.Write(rows);
            Chunk(f, "IHDR", head);
            Chunk(f, "IDAT", packed.ToArray());
            Chunk(f, "IEND", new byte[0]);
        }

        static void Chunk(Stream f, string name, byte[] data)
        {
            var b = new byte[data.Length + 12];
            BinaryPrimitives.WriteInt32BigEndian(b, data.Length);
            Encoding.ASCII.GetBytes(name, 0, 4, b, 4);
            data.CopyTo(b, 8);
            uint crc = ~0u;
            foreach (byte v in b.AsSpan(4, data.Length + 4))
            {
                crc ^= v;
                for (int i = 0; i < 8; i++)
                    crc = (crc & 1) != 0 ? crc >> 1 ^ 0xEDB88320 : crc >> 1;
            }
            BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(data.Length + 8), ~crc);
            f.Write(b);
        }
    }
}

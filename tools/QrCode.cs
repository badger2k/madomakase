// QrCode: a text as a QR code (ISO/IEC 18004), so that a phone can read an address from the screen: Settings > Sync Devices > Connect a phone.
// Made here, as nothing in it may go to a service on the internet: it can hold a password. Only what is needed: text as bytes,
// error correction M (15 % may be unreadable), versions 1 to 20, which is up to 666 bytes. The steps have the names of the standard.
// Part of MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;

static class QrCode
{
    // for version 1, 2, 3 ... at level M: check bytes in each block, and blocks
    static readonly int[] Check = { 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26 };
    static readonly int[] Blocks = { 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16 };

    // true: black. Without the white edge it needs around it
    public static bool[,] Make(string text)
    {
        var data = Encoding.UTF8.GetBytes(text);
        int v = 1;
        while (v <= Check.Length && data.Length > Room(v)) v++;
        if (v > Check.Length) throw new ArgumentException("Too long for a QR code");
        return new Drawing(v, Codewords(data, v)).Best();
    }

    static int Raw(int v) { int n = (16 * v + 128) * v + 64; if (v >= 2) { int a = v / 7 + 2; n -= (25 * a - 10) * a - 55; if (v >= 7) n -= 36; } return n / 8; }
    static int Data(int v) { return Raw(v) - Check[v - 1] * Blocks[v - 1]; }
    static int Room(int v) { return Data(v) - (v < 10 ? 2 : 3); }

    // the bytes with their head and filling, in blocks with check bytes, and the blocks mixed
    static byte[] Codewords(byte[] data, int v)
    {
        var bits = new List<bool>();
        Action<int, int> put = (value, n) => { for (int i = n - 1; i >= 0; i--) bits.Add((value >> i & 1) != 0); };
        put(4, 4);
        put(data.Length, v < 10 ? 8 : 16);
        foreach (byte b in data) put(b, 8);
        int room = Data(v) * 8;
        put(0, Math.Min(4, room - bits.Count));
        put(0, (8 - bits.Count % 8) % 8);
        for (int fill = 0xEC; bits.Count < room; fill ^= 0xEC ^ 0x11) put(fill, 8);
        var all = new byte[bits.Count / 8];
        for (int i = 0; i < bits.Count; i++) if (bits[i]) all[i / 8] |= (byte)(0x80 >> i % 8);

        int blocks = Blocks[v - 1], check = Check[v - 1], raw = Raw(v), small = blocks - raw % blocks, length = raw / blocks - check;
        var divisor = Divisor(check);
        var parts = new List<byte[]>(); var checks = new List<byte[]>();
        for (int i = 0, at = 0; i < blocks; i++)
        {
            int n = length + (i < small ? 0 : 1);
            var part = new byte[n];
            Array.Copy(all, at, part, 0, n);
            at += n;
            parts.Add(part); checks.Add(Rest(part, divisor));
        }
        var mixed = new List<byte>();
        for (int i = 0; i <= length; i++) foreach (var p in parts) if (i < p.Length) mixed.Add(p[i]);
        for (int i = 0; i < check; i++) foreach (var c in checks) mixed.Add(c[i]);
        return mixed.ToArray();
    }

    // Reed-Solomon, in the numbers of GF(2^8) with 0x11D
    static byte Times(int x, int y) { int z = 0; for (int i = 7; i >= 0; i--) { z = z << 1 ^ (z >> 7) * 0x11D; z ^= (y >> i & 1) * x; } return (byte)z; }
    static byte[] Divisor(int n)
    {
        var r = new byte[n];
        r[n - 1] = 1;
        byte root = 1;
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++) { r[j] = Times(r[j], root); if (j + 1 < n) r[j] ^= r[j + 1]; }
            root = Times(root, 2);
        }
        return r;
    }
    static byte[] Rest(byte[] data, byte[] divisor)
    {
        var r = new byte[divisor.Length];
        foreach (byte b in data)
        {
            int f = b ^ r[0];
            Array.Copy(r, 1, r, 0, r.Length - 1);
            r[r.Length - 1] = 0;
            for (int i = 0; i < r.Length; i++) r[i] ^= Times(divisor[i], f);
        }
        return r;
    }

    sealed class Drawing
    {
        readonly int v, size;
        readonly bool[,] on, own;                                // own: patterns that carry no data
        public Drawing(int version, byte[] words)
        {
            v = version; size = 17 + 4 * v;
            on = new bool[size, size]; own = new bool[size, size];
            Patterns();
            Fill(words);
        }

        void Set(int x, int y, bool black) { on[x, y] = black; own[x, y] = true; }

        void Patterns()
        {
            for (int i = 0; i < size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
            foreach (var c in new[] { new Point(3, 3), new Point(size - 4, 3), new Point(3, size - 4) })
                for (int dy = -4; dy <= 4; dy++) for (int dx = -4; dx <= 4; dx++)
                {
                    int far = Math.Max(Math.Abs(dx), Math.Abs(dy)), x = c.X + dx, y = c.Y + dy;
                    if (x >= 0 && x < size && y >= 0 && y < size) Set(x, y, far != 2 && far != 4);
                }
            var at = Marks();
            for (int i = 0; i < at.Length; i++) for (int j = 0; j < at.Length; j++)
            {
                if (i == 0 && j == 0 || i == 0 && j == at.Length - 1 || i == at.Length - 1 && j == 0) continue;
                for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) Set(at[i] + dx, at[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }
            Format(0);                                           // only keeps the place free
            if (v < 7) return;
            int rest = v;
            for (int i = 0; i < 12; i++) rest = rest << 1 ^ (rest >> 11) * 0x1F25;
            int bits = v << 12 | rest;
            for (int i = 0; i < 18; i++) { bool b = (bits >> i & 1) != 0; Set(size - 11 + i % 3, i / 3, b); Set(i / 3, size - 11 + i % 3, b); }
        }

        int[] Marks()
        {
            if (v == 1) return new int[0];
            int n = v / 7 + 2, step = (v * 8 + n * 3 + 5) / (n * 4 - 4) * 2;
            var r = new int[n];
            r[0] = 6;
            for (int i = n - 1, p = size - 7; i >= 1; i--, p -= step) r[i] = p;
            return r;
        }

        void Format(int mask)
        {
            int data = mask, rest = data;                        // level M is 00
            for (int i = 0; i < 10; i++) rest = rest << 1 ^ (rest >> 9) * 0x537;
            int bits = (data << 10 | rest) ^ 0x5412;
            Func<int, bool> bit = i => (bits >> i & 1) != 0;
            for (int i = 0; i <= 5; i++) Set(8, i, bit(i));
            Set(8, 7, bit(6)); Set(8, 8, bit(7)); Set(7, 8, bit(8));
            for (int i = 9; i < 15; i++) Set(14 - i, 8, bit(i));
            for (int i = 0; i < 8; i++) Set(size - 1 - i, 8, bit(i));
            for (int i = 8; i < 15; i++) Set(8, size - 15 + i, bit(i));
            Set(8, size - 8, true);
        }

        // in two columns at a time, from the right, up and down in turns
        void Fill(byte[] words)
        {
            int i = 0;
            for (int right = size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int n = 0; n < size; n++) for (int j = 0; j < 2; j++)
                {
                    int x = right - j, y = (right + 1 & 2) == 0 ? size - 1 - n : n;
                    if (own[x, y] || i >= words.Length * 8) continue;
                    on[x, y] = (words[i / 8] >> 7 - i % 8 & 1) != 0;
                    i++;
                }
            }
        }

        void Mask(int mask)
        {
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                if (own[x, y]) continue;
                bool turn;
                switch (mask)
                {
                    case 0: turn = (x + y) % 2 == 0; break;
                    case 1: turn = y % 2 == 0; break;
                    case 2: turn = x % 3 == 0; break;
                    case 3: turn = (x + y) % 3 == 0; break;
                    case 4: turn = (x / 3 + y / 2) % 2 == 0; break;
                    case 5: turn = x * y % 2 + x * y % 3 == 0; break;
                    case 6: turn = (x * y % 2 + x * y % 3) % 2 == 0; break;
                    default: turn = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                }
                on[x, y] ^= turn;
            }
        }

        // the mask that leaves the picture calmest, by the points of the standard
        public bool[,] Best()
        {
            int best = 0, least = int.MaxValue;
            for (int m = 0; m < 8; m++)
            {
                Mask(m); Format(m);
                int p = Points();
                if (p < least) { least = p; best = m; }
                Mask(m);                                         // the second time takes it away again
            }
            Mask(best); Format(best);
            return on;
        }

        int Points()
        {
            int sum = 0, black = 0;
            for (int turned = 0; turned < 2; turned++)
                for (int a = 0; a < size; a++)
                {
                    int run = 0;
                    long last = 0;
                    for (int b = 0; b < size; b++)
                    {
                        bool now = turned == 0 ? on[b, a] : on[a, b];
                        if (b > 0 && now == (turned == 0 ? on[b - 1, a] : on[a, b - 1])) { run++; if (run == 5) sum += 3; else if (run > 5) sum++; }
                        else run = 1;
                        last = (last << 1 | (now ? 1L : 0L)) & 0x7FF;
                        if (b >= 10 && (last == 0x5D0 || last == 0x05D)) sum += 40;      // looks like one of the three corners
                        if (turned == 0 && now) black++;
                    }
                }
            for (int y = 0; y < size - 1; y++) for (int x = 0; x < size - 1; x++) if (on[x, y] == on[x + 1, y] && on[x, y] == on[x, y + 1] && on[x, y] == on[x + 1, y + 1]) sum += 3;
            return sum + Math.Abs(black * 20 - size * size * 10) / (size * size) * 10;
        }
    }
}

// The picture on a page. Always black on white, whatever the theme is: some cameras do not read it the other way round
sealed class QrPicture : Ctl
{
    readonly bool[,] code;
    public QrPicture(string text)
    {
        code = QrCode.Make(text);
        TabStop = false;
        // whole pixels for each square, or it gets blurred
        int all = code.GetLength(0) + 8;
        Dot = Math.Max(2, Theme.Px(230) / all);
        Size = new Size(Dot * all, Dot * all);
    }
    readonly int Dot;
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        int n = code.GetLength(0);
        g.FillRectangle(Brushes.White, 0, 0, (n + 8) * Dot, (n + 8) * Dot);
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (code[x, y]) g.FillRectangle(Brushes.Black, (x + 4) * Dot, (y + 4) * Dot, Dot, Dot);
    }
}

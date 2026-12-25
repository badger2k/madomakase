// Plop: the short, soft sound when an answer of the AI widget is ready (Settings > AI > Plop). Made here, so it needs no file: a tone
// that slides up quickly and dies away, like a drop. Shared by the helper and Settings. C# 5, ASCII only.
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

static class Plop
{
    [DllImport("winmm.dll")] static extern bool PlaySound(byte[] wave, IntPtr module, uint flags);
    const int Rate = 44100;

    // Waits until it is over, about a third of a second. As loud as Windows' own sounds are set.
    public static void Play() { PlaySound(Wave(), IntPtr.Zero, 0x200006); }                  // SYSTEM | MEMORY | NODEFAULT

    public static byte[] Wave()
    {
        // silence before it: a sound device that slept swallows the first moment
        int before = Rate * 80 / 1000, tone = Rate * 140 / 1000, after = Rate * 100 / 1000, all = before + tone + after;
        var m = new MemoryStream();
        var w = new BinaryWriter(m);
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + all * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(all * 2);
        double turn = 0;
        for (int i = 0; i < all; i++)
        {
            double t = (i - before) / (double)Rate, v = 0;
            if (i >= before && i < before + tone)
            {
                turn += 2 * Math.PI * (300 + 420 * Math.Min(1, t / 0.07)) / Rate;
                // it swells for 6 ms and ends at zero, or it would click
                v = Math.Sin(turn) * Math.Min(1, t / 0.006) * Math.Exp(-t * 32) * Math.Min(1, (tone - (i - before)) / (Rate * 0.02));
            }
            w.Write((short)(v * 0.35 * short.MaxValue));
        }
        return m.ToArray();
    }
}

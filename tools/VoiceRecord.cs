// VoiceRecord: the sound of Windows' standard microphone, 16000 times a second, one channel, as it comes (Voice.cs). Nothing is written to the disk. Part of MadomakaseHelper.
// C# 5, ASCII only.
using System;
using System.Runtime.InteropServices;
using System.Threading;

sealed class VoiceRecord : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct FORMAT { public short tag, channels; public int rate, bytes; public short align, bits, more; }
    [StructLayout(LayoutKind.Sequential)] struct HEADER { public IntPtr data; public int length, recorded; public IntPtr user; public int flags, loops; public IntPtr next, reserved; }
    [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, int device, ref FORMAT f, IntPtr signal, IntPtr instance, int flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInGetNumDevs();

    const int Buffers = 8, Bytes = VoiceEngine.Rate / 20 * 2, Done = 1;                       // 50 ms each
    static readonly int Size = Marshal.SizeOf(typeof(HEADER)), RecordedAt = (int)Marshal.OffsetOf(typeof(HEADER), "recorded"), FlagsAt = (int)Marshal.OffsetOf(typeof(HEADER), "flags");
    readonly IntPtr[] headers = new IntPtr[Buffers];
    readonly AutoResetEvent signal = new AutoResetEvent(false);
    readonly Thread thread;
    readonly Action<byte[]> heard;
    IntPtr h;
    volatile bool end;

    public static bool Any { get { return waveInGetNumDevs() > 0; } }

    // heard: on a thread of its own, 20 times a second
    public VoiceRecord(Action<byte[]> heard)
    {
        this.heard = heard;
        var f = new FORMAT { tag = 1, channels = 1, rate = VoiceEngine.Rate, bits = 16, align = 2, bytes = VoiceEngine.Rate * 2 };
        int wrong = waveInOpen(out h, -1, ref f, signal.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000);
        if (wrong != 0) { signal.Dispose(); throw new InvalidOperationException("Windows does not give the microphone: " + wrong); }
        for (int i = 0; i < Buffers; i++)
        {
            IntPtr p = headers[i] = Marshal.AllocHGlobal(Size + Bytes);
            Marshal.StructureToPtr(new HEADER { data = p + Size, length = Bytes }, p, false);
            waveInPrepareHeader(h, p, Size);
            waveInAddBuffer(h, p, Size);
        }
        thread = new Thread(Run) { IsBackground = true, Name = "Voice sound", Priority = ThreadPriority.AboveNormal };
        thread.Start();
        waveInStart(h);
    }

    void Run()
    {
        int at = 0;
        for (;;)
        {
            bool last = end;
            signal.WaitOne(200);
            for (int n = 0; n < Buffers && (Marshal.ReadInt32(headers[at], FlagsAt) & Done) != 0; n++, at = (at + 1) % Buffers)
            {
                var b = new byte[Marshal.ReadInt32(headers[at], RecordedAt)];
                Marshal.Copy(headers[at] + Size, b, 0, b.Length);
                if (b.Length > 0) heard(b);
                Marshal.WriteInt32(headers[at], FlagsAt, Marshal.ReadInt32(headers[at], FlagsAt) & ~Done);
                if (!last) waveInAddBuffer(h, headers[at], Size);
            }
            if (last) return;
        }
    }

    // gives back what is still on its way, then lets go of the microphone
    public void Dispose()
    {
        if (end) return;
        end = true;
        waveInReset(h);
        signal.Set();
        thread.Join(2000);
        foreach (var p in headers) { waveInUnprepareHeader(h, p, Size); }
        waveInClose(h);
        foreach (var p in headers) Marshal.FreeHGlobal(p);
        signal.Dispose();
    }
}

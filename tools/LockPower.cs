// LockPower: the PC saves energy while it is locked (Settings > System > Save energy while locked; settings.json "lock_power", off by default).
//
// Not simply Windows' plan "Power saver": that one also puts a PC on mains to sleep after 15 minutes, and saves at the network card, the Wi-Fi and
// USB. What runs on (a server, a download, a task for the AI) would be gone then. So the lock gets a copy of the plan in use, and only the
// processor, the graphics and the screen are as in Power saver. Sleep, lid, network, USB, disks and the sign-in stay as they were.
// The copy has a number of its own (Ours), and the plan from before is written in its description: whoever finds it can go back, also after
// a crash or a power cut, and also the helper of another user. Unlocked, the plan from before is set and the copy deleted. Whoever
// chooses another plan meanwhile keeps that.
// Windows says when it is locked (WM_WTSSESSION_CHANGE): no timer, and with the switch off nothing at all. Another user at the screen: not
// for them. No admin rights needed.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class LockPower
{
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
    [DllImport("powrprof.dll")] static extern uint PowerDuplicateScheme(IntPtr root, ref Guid from, ref IntPtr to);
    [DllImport("powrprof.dll")] static extern uint PowerDeleteScheme(IntPtr root, ref Guid scheme);
    [DllImport("powrprof.dll")] static extern uint PowerEnumerate(IntPtr root, IntPtr scheme, IntPtr group, uint what, uint index, ref Guid found, ref uint size);
    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)] static extern uint PowerWriteFriendlyName(IntPtr root, ref Guid scheme, IntPtr group, IntPtr setting, string text, uint size);
    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)] static extern uint PowerWriteDescription(IntPtr root, ref Guid scheme, IntPtr group, IntPtr setting, string text, uint size);
    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)] static extern uint PowerReadDescription(IntPtr root, ref Guid scheme, IntPtr group, IntPtr setting, StringBuilder text, ref uint size);
    delegate uint Reads(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
    delegate uint Writes(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, out uint value);
    // what Windows has for a kind of plan, also where the plan itself is not on the PC (laptops with Modern Standby only have Balanced)
    [DllImport("powrprof.dll")] static extern uint PowerReadACDefaultIndex(IntPtr root, ref Guid kind, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCDefaultIndex(IntPtr root, ref Guid kind, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid group, ref Guid setting, uint value);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

    [DllImport("wtsapi32.dll", SetLastError = true)] static extern bool WTSRegisterSessionNotification(IntPtr window, int whose);
    [DllImport("wtsapi32.dll")] static extern bool WTSUnRegisterSessionNotification(IntPtr window);
    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode)] static extern bool WTSQuerySessionInformation(IntPtr server, int session, int what, out IntPtr info, out int size);
    [DllImport("wtsapi32.dll")] static extern bool WTSEnumerateSessions(IntPtr server, int zero, int version, out IntPtr list, out int count);
    [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
    [StructLayout(LayoutKind.Sequential)] struct Session { public int Id; public IntPtr Name; public int State; }

    public const string Key = "lock_power";
    static readonly Guid Ours = new Guid("6d61646f-6c6f-436b-8564-706f77657221"), Saver = new Guid("a1841308-3541-4fab-bc81-f71556f20b4a"), Balanced = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
    static readonly Guid NoGroup = new Guid("fea3413e-7e05-4911-9a71-700331f1c294"), Kind = new Guid("245d8541-3943-4422-b025-13a784f679b7");
    // as in Power saver: the processor, the screen, the graphics (Windows' and Intel's). All others stay
    static readonly Guid[] Saved = { new Guid("54533251-82be-4824-96c1-47b60b740d00"), new Guid("7516b95f-f776-4464-8c53-06167f40cc99"), new Guid("5fb4938d-1ee8-4b0f-9a3c-5036b0ab995c"), new Guid("44f3beca-a7c0-460e-9df2-bb8b99e0cba6") };

    static Action<string> log = delegate { };
    static readonly object gate = new object();
    static volatile bool on, locked;
    static Ear ear;

    // ---------------------------------------------------------------- the running helper
    public static void Start(Action<string> logger)
    {
        log = logger ?? delegate { };
        LoadSettings();
        if (!on) Later();                                            // one that a crash left behind
    }

    // on the helper's own thread: the window belongs to it
    public static void LoadSettings()
    {
        bool now = Json.Bool(Json.Get(HelperSettings.Load(), Key), false);
        if (now == on) return;
        on = now;
        if (on) { if (ear == null) ear = new Ear(); locked = Away; }
        else if (ear != null) { ear.Close(); ear = null; }
        Later();
    }

    static void Later()
    {
        ThreadPool.QueueUserWorkItem(delegate
        {
            // what is true when it is its turn, not when it was asked for: locked and unlocked at once ends unlocked
            lock (gate) try { if (on && locked && !Others()) Save(); else Back(); } catch (Exception e) { log(ErrorLog.Add("power plan", e)); }
        });
    }

    sealed class Ear : NativeWindow
    {
        readonly int me = System.Diagnostics.Process.GetCurrentProcess().SessionId;
        public Ear()
        {
            CreateHandle(new CreateParams { Caption = "madomakase lock" });
            if (!WTSRegisterSessionNotification(Handle, 1 /* all sessions: another user may sign in while this one is locked */)) log("power plan: Windows does not say when it is locked, error " + Marshal.GetLastWin32Error());
        }
        public void Close() { WTSUnRegisterSessionNotification(Handle); DestroyHandle(); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x2B1 /* WM_WTSSESSION_CHANGE */)
            {
                int what = (int)m.WParam;
                bool mine = (int)m.LParam == me;
                // the event says it for sure; Windows' own state may still be the old one at that moment
                locked = mine && what == 7 /* WTS_SESSION_LOCK */ || !(mine && what == 8 /* WTS_SESSION_UNLOCK */) && Away;
                Later();
            }
            base.WndProc(ref m);
        }
    }

    // locked, or not shown anywhere: after Remote Desktop was closed the PC stands at the sign-in
    static bool Away { get { return PowerActions.Locked || StateOf(-1) == 4 /* WTSDisconnected */; } }

    static int StateOf(int session)
    {
        IntPtr info; int size;
        if (!WTSQuerySessionInformation(IntPtr.Zero, session, 8 /* WTSConnectState */, out info, out size)) return -1;
        try { return Marshal.ReadInt32(info); } finally { WTSFreeMemory(info); }
    }

    // is somebody else working at this PC? The plan is one for all
    static bool Others()
    {
        IntPtr list; int count, me = System.Diagnostics.Process.GetCurrentProcess().SessionId, size = Marshal.SizeOf(typeof(Session));
        if (!WTSEnumerateSessions(IntPtr.Zero, 0, 1, out list, out count)) return false;
        try
        {
            for (int i = 0; i < count; i++)
            {
                var s = (Session)Marshal.PtrToStructure(new IntPtr(list.ToInt64() + i * size), typeof(Session));
                if (s.Id != me && s.State == 0 /* WTSActive */ && Named(s.Id)) return true;
            }
            return false;
        }
        finally { WTSFreeMemory(list); }
    }

    // the sign-in screen is a session without a user
    static bool Named(int session)
    {
        IntPtr info; int size;
        if (!WTSQuerySessionInformation(IntPtr.Zero, session, 5 /* WTSUserName */, out info, out size)) return true;
        try { return !string.IsNullOrEmpty(Marshal.PtrToStringUni(info)); } finally { WTSFreeMemory(info); }
    }

    // ---------------------------------------------------------------- the plans
    static Guid Active
    {
        get
        {
            IntPtr p;
            uint error = PowerGetActiveScheme(IntPtr.Zero, out p);
            if (error != 0) throw new InvalidOperationException("no active power plan, error " + error);
            try { return (Guid)Marshal.PtrToStructure(p, typeof(Guid)); } finally { LocalFree(p); }
        }
    }

    static void Must(uint error, string what) { if (error != 0) throw new InvalidOperationException(what + ", error " + error); }

    internal static void Save()
    {
        Guid before = Active, ours = Ours, kind = Kind, none = NoGroup, saver = Saver;
        if (before == Ours || before == Saver) return;               // it is already, or the user has it all the time
        PowerDeleteScheme(IntPtr.Zero, ref ours);                    // of a run that was cut off
        IntPtr to = Marshal.AllocHGlobal(16);
        try
        {
            Marshal.StructureToPtr(Ours, to, false);
            Must(PowerDuplicateScheme(IntPtr.Zero, ref before, ref to), "the power plan cannot be copied");
        }
        finally { Marshal.FreeHGlobal(to); }
        try
        {
            string name = "madomakase (locked)", text = Before + before;
            Must(PowerWriteDescription(IntPtr.Zero, ref ours, IntPtr.Zero, IntPtr.Zero, text, (uint)(text.Length + 1) * 2), "the plan from before cannot be written down");
            PowerWriteFriendlyName(IntPtr.Zero, ref ours, IntPtr.Zero, IntPtr.Zero, name, (uint)(name.Length + 1) * 2);
            // its kind first. What a plan does not say itself comes from its kind, sleep too: so every other value is compared after that
            Copy(PowerReadACValueIndex, PowerReadACDefaultIndex, PowerWriteACValueIndex, saver, none, kind, true);
            Copy(PowerReadDCValueIndex, PowerReadDCDefaultIndex, PowerWriteDCValueIndex, saver, none, kind, true);
            foreach (var g in Children(Guid.Empty, 17 /* ACCESS_SUBGROUP */).Concat(new[] { NoGroup }).Distinct())
                foreach (var x in Children(g, 18 /* ACCESS_INDIVIDUAL_SETTING */))
                {
                    if (g == NoGroup && x == Kind) continue;
                    bool less = Saved.Contains(g);
                    Copy(PowerReadACValueIndex, PowerReadACDefaultIndex, PowerWriteACValueIndex, less ? Saver : before, g, x, less);
                    Copy(PowerReadDCValueIndex, PowerReadDCDefaultIndex, PowerWriteDCValueIndex, less ? Saver : before, g, x, less);
                }
            if (Active != before) throw new InvalidOperationException("the power plan was changed meanwhile");
            Must(PowerSetActiveScheme(IntPtr.Zero, ref ours), "the power plan cannot be set");
            log("power plan: saves energy, locked");
        }
        catch { PowerDeleteScheme(IntPtr.Zero, ref ours); throw; }
    }

    // less: from Power saver, and it does no harm if Windows has no value for it. Else it must be as before, or the copy is not used
    static void Copy(Reads read, Reads standard, Writes write, Guid from, Guid group, Guid setting, bool less)
    {
        Guid ours = Ours;
        uint want, has;
        uint error = read(IntPtr.Zero, ref from, ref group, ref setting, out want);
        if (error != 0 && less) error = standard(IntPtr.Zero, ref from, ref group, ref setting, out want);
        if (error != 0) return;                                      // the plan from before has none either
        if (read(IntPtr.Zero, ref ours, ref group, ref setting, out has) == 0 && has == want) return;
        error = write(IntPtr.Zero, ref ours, ref group, ref setting, want);
        if (!less) Must(error, "a value of the power plan cannot be kept (" + setting + ")");
    }

    static List<Guid> Children(Guid group, uint what)
    {
        var all = new List<Guid>();
        IntPtr p = IntPtr.Zero;
        if (group != Guid.Empty) { p = Marshal.AllocHGlobal(16); Marshal.StructureToPtr(group, p, false); }
        try
        {
            for (uint i = 0; i < 1000; i++)
            {
                Guid found = Guid.Empty; uint size = 16;
                if (PowerEnumerate(IntPtr.Zero, IntPtr.Zero, p, what, i, ref found, ref size) != 0) break;
                all.Add(found);
            }
        }
        finally { if (p != IntPtr.Zero) Marshal.FreeHGlobal(p); }
        return all;
    }

    const string Before = "madomakase, while the PC is locked. Before: ";

    // The plan from before, and nothing of ours is left. Also for the uninstaller (--let-go)
    public static void Back()
    {
        Guid ours = Ours, was;
        var said = new StringBuilder(512);
        uint size = 1024;
        if (Active == Ours)
        {
            string text = PowerReadDescription(IntPtr.Zero, ref ours, IntPtr.Zero, IntPtr.Zero, said, ref size) == 0 ? said.ToString() : "";
            if (!text.StartsWith(Before, StringComparison.Ordinal) || !Guid.TryParse(text.Substring(Before.Length), out was) || PowerSetActiveScheme(IntPtr.Zero, ref was) != 0)
            {
                was = Balanced;                                      // the one from before is gone from the PC
                Must(PowerSetActiveScheme(IntPtr.Zero, ref was), "the power plan from before cannot be set");
            }
            log("power plan: as before");
        }
        PowerDeleteScheme(IntPtr.Zero, ref ours);                    // not there: an error, and right so
    }
}

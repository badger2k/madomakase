// ShotShare: what a screenshot (Shot.cs) can be given to: the programs Windows knows for pictures ("Open with"), and "Share":
// LocalSend, Windows' own share window, the chat and mail programs of this PC, their web pages, the clipboard.
//
// Nothing is sent from here: a chat gets the picture through the clipboard, and it is the user who chooses the person and pastes.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class ShotShare
{
    public sealed class Choice { public string Text, Note = ""; public Action<Bitmap, Rectangle> Run; }       // the picture; the monitor it was on

    // ---------------------------------------------------------------- open with
    [ComImport, Guid("973810ae-9599-4b88-9e4d-6ee98c9552da"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumAssocHandlers { [PreserveSig] int Next(uint n, out IAssocHandler h, out uint got); }
    [ComImport, Guid("F04061AC-1659-4a3f-A954-775AA57FC083"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAssocHandler
    {
        void GetName([MarshalAs(UnmanagedType.LPWStr)] out string s);
        void GetUIName([MarshalAs(UnmanagedType.LPWStr)] out string s);
        void GetIconLocation([MarshalAs(UnmanagedType.LPWStr)] out string s, out int i);
        [PreserveSig] int IsRecommended();
        void MakeDefault([MarshalAs(UnmanagedType.LPWStr)] string s);
        void Invoke(System.Runtime.InteropServices.ComTypes.IDataObject o);
    }
    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem { void BindToHandler(IntPtr bind, [In] ref Guid handler, [In] ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void SHAssocEnumHandlers(string ext, int filter, out IEnumAssocHandlers e);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern void SHCreateItemFromParsingName(string path, IntPtr bind, [In] ref Guid riid, out IShellItem item);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct OPENASINFO { public string File, Class; public int Flags; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHOpenWithDialog(IntPtr owner, ref OPENASINFO i);

    static IEnumerable<IAssocHandler> Handlers()
    {
        IEnumAssocHandlers e;
        SHAssocEnumHandlers(".png", 1 /* recommended */, out e);
        IAssocHandler h;
        uint got;
        while (e.Next(1, out h, out got) == 0 && got == 1) yield return h;
    }

    // on any STA thread: only names are kept, as a COM object belongs to its thread
    public static List<Choice> Programs()
    {
        var list = new List<Choice>();
        try
        {
            foreach (var h in Handlers())
            {
                string id, name;
                h.GetName(out id); h.GetUIName(out name);
                if (string.IsNullOrEmpty(name) || list.Any(c => c.Text == name)) continue;
                list.Add(new Choice { Text = name, Run = (p, m) => OpenWith(id, Shot.Store(p)) });
            }
        }
        catch { }
        list.Add(new Choice { Text = Lang.X("Another program") + " ...", Run = (p, m) =>
        {
            var i = new OPENASINFO { File = Shot.Store(p), Flags = 4 | 0x20 };           // open it; no "always"
            using (var host = new Host(m)) SHOpenWithDialog(host.Handle, ref i);
        } });
        return list;
    }

    static void OpenWith(string id, string file)
    {
        foreach (var h in Handlers())
        {
            string name;
            h.GetName(out name);
            if (name != id) continue;
            Guid item = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), data = new Guid("0000010e-0000-0000-C000-000000000046"), bhid = new Guid("B8C0BD9F-ED24-455c-83E6-D5390C4FE8C4");
            IShellItem i;
            object o;
            SHCreateItemFromParsingName(file, IntPtr.Zero, ref item, out i);
            i.BindToHandler(IntPtr.Zero, ref bhid, ref data, out o);
            h.Invoke((System.Runtime.InteropServices.ComTypes.IDataObject)o);
            return;
        }
    }

    // ---------------------------------------------------------------- share
    sealed class Chat { public string Name, Web; public string[] Apps; }
    static readonly Chat[] Chats = {
        new Chat { Name = "WhatsApp", Web = "https://web.whatsapp.com/", Apps = new[] { "WhatsApp", "WhatsApp Web" } },
        new Chat { Name = "Discord", Web = "https://discord.com/app", Apps = new[] { "Discord" } },
        new Chat { Name = "Telegram", Web = "https://web.telegram.org/", Apps = new[] { "Telegram", "Telegram Desktop" } },
        new Chat { Name = "Signal", Apps = new[] { "Signal" } },
        new Chat { Name = "Microsoft Teams", Web = "https://teams.microsoft.com/", Apps = new[] { "Microsoft Teams", "Microsoft Teams (work or school)" } },
        new Chat { Name = "Slack", Web = "https://app.slack.com/client", Apps = new[] { "Slack" } },
        new Chat { Name = "Element", Web = "https://app.element.io/", Apps = new[] { "Element" } },
        new Chat { Name = "Outlook", Apps = new[] { "Outlook", "Outlook (new)", "Outlook (classic)" } },
        new Chat { Name = "Thunderbird", Apps = new[] { "Thunderbird", "Mozilla Thunderbird" } },
        new Chat { Name = "Gmail", Web = "https://mail.google.com/mail/?view=cm", Apps = new[] { "Gmail" } } };

    public static List<Choice> Targets()
    {
        var list = new List<Choice>();
        if (LocalSend.Installed) list.Add(new Choice { Text = "LocalSend", Note = Lang.X("a device nearby"), Run = (p, m) => LocalSend.Share(Shot.Store(p)) });
        list.Add(new Choice { Text = "Windows", Note = Lang.X("PCs nearby, mail, apps"), Run = (p, m) => ShareWindow(Shot.Store(p), m) });
        var apps = Ai.StartMenu(Chats.SelectMany(c => c.Apps));
        var web = new List<Choice>();
        foreach (var each in Chats)
        {
            var c = each;
            string app = c.Apps.Where(apps.ContainsKey).Select(a => apps[a]).FirstOrDefault(), mail = Mail(c.Name);
            if (mail != null) list.Add(new Choice { Text = c.Name, Note = Lang.X("a new mail"), Run = (p, m) => NewMail(c.Name, mail, Shot.Store(p)) });
            else if (app != null) list.Add(new Choice { Text = c.Name, Note = Lang.X("paste it there"), Run = (p, m) => Paste(p, c.Name, delegate { Ai.OpenApp(app); }) });
            else if (c.Web != null) web.Add(new Choice { Text = c.Name, Note = Lang.X("in the browser"), Run = (p, m) => Paste(p, c.Name, delegate { using (Process.Start(new ProcessStartInfo(c.Web) { UseShellExecute = true })) { } }) });
        }
        list.AddRange(web);
        list.Add(new Choice { Text = Lang.X("Copy as a file"), Note = Lang.X("for Explorer, mail"), Run = (p, m) =>
        {
            string file = Shot.Store(p);
            Clipboard.SetDataObject(new DataObject(DataFormats.FileDrop, new[] { file }), true, 10, 50);
            LayoutToast.Tell(Lang.X("Screenshot copied"), Path.GetFileName(file));
        } });
        list.Add(new Choice { Text = Lang.X("Copy its path"), Note = Lang.X("for a terminal, an agent"), Run = (p, m) =>
        {
            string file = Shot.Store(p);
            Clipboard.SetDataObject(file, true, 10, 50);
            LayoutToast.Tell(Lang.X("Path copied"), Path.GetFileName(file));
        } });
        list.Add(new Choice { Text = Lang.X("Show in the folder"), Run = (p, m) => { using (Process.Start("explorer.exe", "/select,\"" + Shot.Store(p) + "\"")) { } } });
        return list;
    }

    static void Paste(Bitmap p, string name, Action open)
    {
        Shot.Copy(p);
        open();
        LayoutToast.Tell(Lang.X("Screenshot copied"), Lang.X("Ctrl+V puts it into {0}").Replace("{0}", name));
    }

    // mail programs that take a file for a new mail on their command line
    static string Mail(string name)
    {
        string exe = name == "Thunderbird" ? "thunderbird.exe" : name == "Outlook" ? "OUTLOOK.EXE" : null;
        if (exe == null) return null;
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
            using (var k = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\" + exe))
            {
                string f = k == null ? null : (Convert.ToString(k.GetValue("")) ?? "").Trim('"');
                if (!string.IsNullOrEmpty(f) && File.Exists(f)) return f;
            }
        return null;
    }

    static void NewMail(string name, string exe, string file)
    {
        string a = name == "Outlook" ? "/a " + LocalSend.Quote(file) : "-compose \"attachment='" + new Uri(file).AbsoluteUri.Replace("'", "%27") + "'\"";
        using (Process.Start(new ProcessStartInfo(exe, a) { UseShellExecute = false })) { }
    }

    // ---------------------------------------------------------------- Windows' share window
    [ComImport, Guid("3A3DCD6C-3EAB-43DC-BCDE-45671CE800C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDataTransferManagerInterop
    {
        [return: MarshalAs(UnmanagedType.IInspectable)] object GetForWindow(IntPtr h, [In] ref Guid riid);
        void ShowShareUIForWindow(IntPtr h);
    }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);

    static Type Rt(string name, string file) { return Type.GetType(name + ", " + file + ", ContentType=WindowsRuntime", true); }

    // A WinRT event's handler. The classes are only known while it runs, so the delegate is made for them.
    sealed class Handler
    {
        readonly Action<object> act;
        Handler(Action<object> a) { act = a; }
        public void On<S, A>(S sender, A args) { act(args); }
        public static void Add(object to, Type type, string name, Action<object> a)
        {
            var kind = type.GetEvent(name).EventHandlerType;
            var m = typeof(Handler).GetMethod("On").MakeGenericMethod(kind.GetGenericArguments());
            type.GetMethod("add_" + name).Invoke(to, new object[] { Delegate.CreateDelegate(kind, new Handler(a), m) });
        }
    }

    static object StorageFile(string file)
    {
        var op = Rt("Windows.Storage.StorageFile", "Windows.Storage").GetMethod("GetFileFromPathAsync").Invoke(null, new object[] { file });
        var status = Rt("Windows.Foundation.IAsyncInfo", "Windows.Foundation").GetProperty("Status");
        for (int i = 0; i < 500 && Convert.ToInt32(status.GetValue(op, null)) == 0; i++) Thread.Sleep(10);
        return Rt("Windows.Foundation.IAsyncOperation`1", "Windows.Foundation").MakeGenericType(Rt("Windows.Storage.StorageFile", "Windows.Storage")).GetMethod("GetResults").Invoke(op, null);
    }

    static void ShareWindow(string file, Rectangle monitor)
    {
        const string ns = "Windows.ApplicationModel.DataTransfer.", dll = "Windows.ApplicationModel.DataTransfer";
        var manager = Rt(ns + "DataTransferManager", dll);
        var item = Rt("Windows.Storage.IStorageItem", "Windows.Storage");
        var items = Array.CreateInstance(item, 1);
        items.SetValue(StorageFile(file), 0);
        using (var host = new Host(monitor))
        using (var end = new System.Windows.Forms.Timer { Interval = 250 })
        {
            bool chosen = false, seen = false;
            bool esc = false;
            int ticks = 0, gone = 0;
            IntPtr share = IntPtr.Zero;
            host.Escape = delegate { PostMessage(share, 0x10 /* WM_CLOSE */, IntPtr.Zero, IntPtr.Zero); };
            Action close = delegate { try { host.BeginInvoke(new Action(host.Close)); } catch { } };
            // Windows does not say it when the window is closed without a choice: then it is not in front any more
            end.Tick += delegate
            {
                IntPtr front = GetForegroundWindow();
                var c = new StringBuilder(64);
                GetClassName(front, c, 64);
                bool open = c.ToString() == "ApplicationFrameWindow";
                if (open && !seen) share = front;
                seen |= open;
                // Windows' share window does not know Esc: it is ours while that window is in front, and only then
                bool want = share != IntPtr.Zero && front == share;
                if (want != esc) { if (want) RegisterHotKey(host.Handle, 1, 0, 0x1B); else UnregisterHotKey(host.Handle, 1); esc = want; }
                gone = open || chosen || !seen ? 0 : gone + 1;
                if (gone >= 12 || ++ticks >= 2400 /* ten minutes */) host.Close();
            };
            var interop = (IDataTransferManagerInterop)WindowsRuntimeMarshal.GetActivationFactory(manager);
            var iid = new Guid("a5caee9b-8708-49d1-8d36-67d25a8da00c");                    // IDataTransferManager
            object m = interop.GetForWindow(host.Handle, ref iid);
            Handler.Add(m, manager, "TargetApplicationChosen", a => chosen = true);
            Handler.Add(m, manager, "DataRequested", a =>
            {
                var request = a.GetType().GetProperty("Request").GetValue(a, null);
                var data = request.GetType().GetProperty("Data").GetValue(request, null);
                var type = Rt(ns + "DataPackage", dll);
                var props = type.GetProperty("Properties").GetValue(data, null);
                props.GetType().GetProperty("Title").SetValue(props, Path.GetFileName(file), null);
                type.GetMethod("SetStorageItems", new[] { typeof(IEnumerable<>).MakeGenericType(item) }).Invoke(data, new object[] { items });
                Handler.Add(data, type, "ShareCompleted", x => close());
                Handler.Add(data, type, "ShareCanceled", x => close());
            });
            end.Start();
            interop.ShowShareUIForWindow(host.Handle);
            Application.Run(host);
        }
    }

    // ---------------------------------------------------------------- save to
    public static void SaveTo(Bitmap p, Rectangle monitor)
    {
        var s = HelperSettings.Load();
        string last = Json.Get(s, "shot_folder") as string;
        using (var host = new Host(monitor))
        using (var d = new SaveFileDialog
        {
            Title = Lang.X("Save to"), FileName = Shot.NewName(), DefaultExt = "png", AddExtension = true, OverwritePrompt = true, RestoreDirectory = true,
            Filter = "PNG|*.png|JPEG|*.jpg;*.jpeg|BMP|*.bmp", InitialDirectory = !string.IsNullOrEmpty(last) && Directory.Exists(last) ? last : Shot.Folder
        })
        {
            if (d.ShowDialog(host) != DialogResult.OK) return;
            string ext = Path.GetExtension(d.FileName).ToLowerInvariant();
            if (ext == ".jpg" || ext == ".jpeg")
                using (var q = new EncoderParameters(1))
                {
                    q.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
                    p.Save(d.FileName, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), q);
                }
            else p.Save(d.FileName, ext == ".bmp" ? ImageFormat.Bmp : ImageFormat.Png);
            string dir = Path.GetDirectoryName(d.FileName);
            if (dir != last) { s = HelperSettings.Load(); s["shot_folder"] = dir; HelperSettings.Save(s); }
            LayoutToast.Tell(Lang.X("Screenshot saved"), Path.GetFileName(d.FileName));
        }
    }

    // a window one cannot see, in the middle of the monitor: Windows' dialogs open there, and with the keyboard
    sealed class Host : Form
    {
        public Action Escape = delegate { };
        protected override void WndProc(ref Message m) { if (m.Msg == 0x312 /* WM_HOTKEY */) Escape(); else base.WndProc(ref m); }
        public Host(Rectangle monitor)
        {
            Text = "madomakase screenshot target"; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; Bounds = new Rectangle(monitor.X + monitor.Width / 2, monitor.Y + monitor.Height / 2, 1, 1); Opacity = 0;
            Show();
            Shot.TakeKeyboard(Handle);
        }
        protected override CreateParams CreateParams { get { var c = base.CreateParams; c.ExStyle |= 0x80; return c; } }       // no taskbar button, GlazeWM leaves it alone
    }
}

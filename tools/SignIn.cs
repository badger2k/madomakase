// SignIn: a wallpaper as the picture of Windows' sign-in screen (Settings > Wallpaper, "mado wallpaper sign-in"). Windows shows the
// picture of the lock screen there, so that is what is set, with Windows' own call for it (LockScreen.SetImageFileAsync): for this
// user only, without admin rights. Windows makes a copy, so the file may go afterwards.
//
// What was there before the first time is kept until madomakase is removed: the picture (signin-before next to settings.json) and
// whether Windows Spotlight chose it. settings.json "signin": "file" the one that was set, "spotlight".
//
//   MadomakaseHelper.exe --sign-in restore      the one from before, for the uninstaller; not if somebody changed it since
// Shared by MadomakaseHelper and MadomakaseSettings. C# 5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

public static class SignIn
{
    const string Key = "signin", Spotlight = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager", Rotating = "RotatingLockScreenEnabled";
    static string Folder { get { return Path.GetDirectoryName(HelperSettings.FilePath); } }
    static string Kept { get { return Directory.Exists(Folder) ? Directory.GetFiles(Folder, "signin-before.*").FirstOrDefault() : null; } }

    // the wallpaper that was set from here; null: none, or Windows has another one by now
    public static string Chosen
    {
        get
        {
            string f = Json.Get(Json.Get(HelperSettings.Load(), Key), "file") as string;
            try { return f != null && string.Equals(Now, f, StringComparison.OrdinalIgnoreCase) ? f : null; } catch { return null; }
        }
    }

    // Windows can be told to show a plain colour there. null: it shows the picture
    public static string Hidden
    {
        get
        {
            try
            {
                string sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
                bool off = 1.Equals(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Policies\Microsoft\Windows\System", "DisableLogonBackgroundImage", 0))
                    || 1.Equals(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\SystemProtectedUserData\" + sid + @"\AnyoneRead\LockScreen", "HideLogonBackgroundImage", 0));
                return off ? "Windows shows no picture there now. On: Windows Settings > Personalization > Lock screen" : null;
            }
            catch { return null; }
        }
    }

    // ---------------------------------------------------------------- Windows' side (WinRT, its classes are only known while it runs)
    static Type Rt(string name, string file) { return Type.GetType(name + ", " + file + ", ContentType=WindowsRuntime", true); }
    static Type Screen { get { return Rt("Windows.System.UserProfile.LockScreen", "Windows.System.UserProfile"); } }

    static void Wait(object operation)
    {
        var info = Rt("Windows.Foundation.IAsyncInfo", "Windows.Foundation");
        var status = info.GetProperty("Status");
        for (int i = 0; i < 1500 && Convert.ToInt32(status.GetValue(operation, null)) == 0; i++) Thread.Sleep(10);
        int s = Convert.ToInt32(status.GetValue(operation, null));
        if (s == 1) return;
        var e = info.GetProperty("ErrorCode").GetValue(operation, null) as Exception;
        throw new InvalidOperationException(s == 0 ? "Windows did not answer" : e != null ? e.Message : "Windows did not take the picture");
    }

    static string Now { get { var u = Screen.GetProperty("OriginalImageFile").GetValue(null, null) as Uri; return u != null && u.IsFile ? u.LocalPath : null; } }

    static void Take(string file)
    {
        var storage = Rt("Windows.Storage.StorageFile", "Windows.Storage");
        object op = storage.GetMethod("GetFileFromPathAsync").Invoke(null, new object[] { file });
        Wait(op);
        object f = Rt("Windows.Foundation.IAsyncOperation`1", "Windows.Foundation").MakeGenericType(storage).GetMethod("GetResults").Invoke(op, null);
        Wait(Screen.GetMethod("SetImageFileAsync").Invoke(null, new[] { f }));
    }

    // Windows' copy of the picture there is now
    static void Keep()
    {
        object winrt = Screen.GetMethod("GetImageStream").Invoke(null, null);
        if (winrt == null) return;
        var bridge = Type.GetType("System.IO.WindowsRuntimeStreamExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089", true);
        var read = bridge.GetMethods().First(m => m.Name == "AsStreamForRead" && m.GetParameters().Length == 1);
        byte[] all;
        using (var s = (Stream)read.Invoke(null, new[] { winrt })) using (var m = new MemoryStream()) { s.CopyTo(m); all = m.ToArray(); }
        if (all.Length < 100) return;
        string ext = all[0] == 0x89 && all[1] == 0x50 ? ".png" : all[0] == 0x42 && all[1] == 0x4D ? ".bmp" : ".jpg";
        foreach (string old in Directory.GetFiles(Folder, "signin-before.*")) File.Delete(old);
        File.WriteAllBytes(Path.Combine(Folder, "signin-before" + ext), all);
    }

    static T Plain<T>(Func<T> what)
    {
        try { return what(); }
        catch (TargetInvocationException e) { throw e.InnerException is System.Runtime.InteropServices.COMException || e.InnerException is ArgumentException ? new InvalidOperationException("Windows did not take the picture") : e.InnerException; }
    }

    // ---------------------------------------------------------------- setting it, and back. Takes a moment: not on the thread of a window
    public static void Set(string file)
    {
        Plain(() =>
        {
            var s = HelperSettings.Load();
            var mine = Json.Obj(Json.Get(s, Key));
            bool rotating;
            using (var k = Registry.CurrentUser.OpenSubKey(Spotlight)) rotating = k != null && 1.Equals(k.GetValue(Rotating));
            if (mine == null) { mine = new Dictionary<string, object> { { "spotlight", rotating } }; try { Keep(); } catch { if (!rotating) throw; } }
            Take(file);
            // Spotlight would put its own picture there again
            if (rotating) using (var k = Registry.CurrentUser.OpenSubKey(Spotlight, true)) if (k != null) k.SetValue(Rotating, 0, RegistryValueKind.DWord);
            s = HelperSettings.Load();
            mine["file"] = file;
            s[Key] = mine;
            HelperSettings.Save(s);
            return true;
        });
    }

    public static bool CanRestore { get { return Json.Obj(Json.Get(HelperSettings.Load(), Key)) != null; } }

    // unless: leave a picture alone that somebody chose in Windows meanwhile
    public static bool Restore(bool unless)
    {
        return Plain(() =>
        {
            var mine = Json.Obj(Json.Get(HelperSettings.Load(), Key));
            if (mine == null || unless && Chosen == null) return false;
            string kept = Kept;
            if (kept != null) Take(kept);
            if (Json.Bool(Json.Get(mine, "spotlight"), false)) using (var k = Registry.CurrentUser.CreateSubKey(Spotlight)) k.SetValue(Rotating, 1, RegistryValueKind.DWord);
            else if (kept == null) return false;
            var s = HelperSettings.Load();
            s.Remove(Key);
            HelperSettings.Save(s);
            return true;
        });
    }
}

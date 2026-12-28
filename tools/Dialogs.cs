// Dialogs: Windows' own dialogs and the clipboard, from the helper, which has no window of its own. They need a thread of a certain
// kind (STA), and a dialog without an owner would open behind the others.
// Part of MadomakaseHelper. C# 5, ASCII only.
using System;
using System.Threading;
using System.Windows.Forms;

static class Dialogs
{
    // waits for it; what goes wrong there comes out here
    public static void OnSta(ThreadStart what)
    {
        Exception error = null;
        var t = new Thread(delegate() { try { what(); } catch (Exception e) { error = e; } });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw error;
    }

    // with an owner that nobody sees, in front and where the mouse is
    public static void InFront(Action<Form> show)
    {
        OnSta(delegate
        {
            using (var owner = new Form { TopMost = true, ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, Opacity = 0, Size = new System.Drawing.Size(1, 1), StartPosition = FormStartPosition.Manual, Location = Cursor.Position })
            {
                owner.Show();
                owner.Activate();
                show(owner);
            }
        });
    }
}

// GlazeIpc: talks to GlazeWM over its WebSocket IPC server (ws://127.0.0.1:6123), the same way the
// glazewm CLI and the bar do. A message is the CLI's arguments as text ("query monitors",
// "command focus --workspace 1", "sub -e window_managed"); GlazeWM answers with JSON:
//   { "messageType": "client_response", "clientMessage": ..., "success": ..., "data": ..., "error": ... }
//   { "messageType": "event_subscription", "subscriptionId": ..., "data": { "eventType": ..., ... } }
// Shared by MadomakaseHelper and MadomakaseSettings. C# 5 / .NET Framework 4.5, ASCII only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;

public static class GlazeIpc
{
    public static readonly Uri Address = new Uri("ws://127.0.0.1:6123");   // GlazeWM listens on IPv4 only

    // Programs of this user's session: with several users signed in, those of the others do not count.
    public static readonly int Session = System.Diagnostics.Process.GetCurrentProcess().SessionId;

    public static List<System.Diagnostics.Process> Mine(string name)
    {
        var mine = new List<System.Diagnostics.Process>();
        foreach (var p in System.Diagnostics.Process.GetProcessesByName(name)) if (p.SessionId == Session) mine.Add(p); else p.Dispose();
        return mine;
    }

    public static bool Running(string name)
    {
        var mine = Mine(name);
        foreach (var p in mine) p.Dispose();
        return mine.Count > 0;
    }

    // the windows in a monitor, a workspace or a split of GlazeWM's answer, at whatever depth
    public static IEnumerable<object> Windows(object container)
    {
        foreach (var c in Json.List(Json.Get(container, "children")))
            if (Json.Get(c, "type") as string == "window") yield return c; else foreach (var w in Windows(c)) yield return w;
    }

    // Sends one message and returns the "data" of GlazeWM's answer (null if GlazeWM is not running or the
    // command failed; error says why).
    public static object Request(string message, out string error)
    {
        error = null;
        try
        {
            using (var ws = NewSocket())
            using (var cts = new CancellationTokenSource(5000))
            {
                ws.ConnectAsync(Address, cts.Token).Wait();
                Send(ws, message, cts.Token);
                while (true)
                {
                    string text = Receive(ws, cts.Token);
                    if (text == null) { error = "GlazeWM closed the connection"; return null; }
                    var msg = Json.Parse(text);
                    if (Json.Get(msg, "messageType") as string != "client_response") continue;
                    if (Json.Get(msg, "clientMessage") as string != message) continue;
                    if (!Json.Bool(Json.Get(msg, "success"), false)) { error = Json.Get(msg, "error") as string ?? "failed"; return null; }
                    ws.Abort();                                            // done: no close handshake to wait for
                    return Json.Get(msg, "data") ?? new Dictionary<string, object>();
                }
            }
        }
        catch (Exception e)
        {
            var inner = e is AggregateException && e.InnerException != null ? e.InnerException : e;
            error = inner.Message;
            return null;
        }
    }

    public static object Request(string message) { string error; return Request(message, out error); }

    // "command <...>" for each command, in order; stops at the first one that fails.
    public static bool Command(params string[] commands)
    {
        foreach (var c in commands)
        {
            string error;
            if (Request("command " + c, out error) == null) return false;
        }
        return true;
    }

    // Monitors, left to right in GlazeWM's own order (the index "focus --monitor" takes).
    public static List<object> Monitors()
    {
        return Json.List(Json.Get(Request("query monitors"), "monitors"));
    }

    // no proxy: .NET would otherwise look for one (WPAD) on every connection, which takes about a second
    static ClientWebSocket NewSocket()
    {
        var ws = new ClientWebSocket();
        ws.Options.Proxy = null;
        return ws;
    }

    static void Send(ClientWebSocket ws, string text, CancellationToken token)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token).Wait();
    }

    static string Receive(ClientWebSocket ws, CancellationToken token)
    {
        var buffer = new byte[16384];
        using (var ms = new MemoryStream())
        {
            while (true)
            {
                var r = ws.ReceiveAsync(new ArraySegment<byte>(buffer), token).Result;
                if (r.MessageType == WebSocketMessageType.Close) return null;
                ms.Write(buffer, 0, r.Count);
                if (r.EndOfMessage) break;
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }
    }

    // ------------------------------------------------------------------ events
    // Subscribes to events on a background thread and calls back with each event's "data" (an object
    // with "eventType"). Reconnects every few seconds while GlazeWM is not running.
    public sealed class Subscription
    {
        readonly string events;
        readonly Action<Dictionary<string, object>> onEvent;
        readonly Action<string> log;
        volatile bool stopped;

        public Subscription(string events, Action<Dictionary<string, object>> onEvent, Action<string> log)
        {
            this.events = events; this.onEvent = onEvent; this.log = log ?? delegate { };
            var t = new Thread(Loop) { IsBackground = true, Name = "GlazeIpc events" };
            t.Start();
        }

        public void Stop() { stopped = true; }

        void Loop()
        {
            bool announced = false;
            while (!stopped)
            {
                try
                {
                    using (var ws = NewSocket())
                    {
                        using (var cts = new CancellationTokenSource(3000)) ws.ConnectAsync(Address, cts.Token).Wait();
                        Send(ws, "sub -e " + events, CancellationToken.None);
                        log("glazewm: subscribed to " + events);
                        announced = false;
                        // (re)connected, e.g. GlazeWM restarted: let the handler look at the state afresh
                        try { onEvent(new Dictionary<string, object> { { "eventType", "subscribed" } }); } catch (Exception e) { log(ErrorLog.Add("glazewm event handler", e)); }
                        while (!stopped)
                        {
                            string text = Receive(ws, CancellationToken.None);
                            if (text == null) break;
                            var msg = Json.Parse(text);
                            if (Json.Get(msg, "messageType") as string != "event_subscription") continue;
                            var data = Json.Obj(Json.Get(msg, "data"));
                            if (data == null) continue;
                            try { onEvent(data); } catch (Exception e) { log(ErrorLog.Add("glazewm event handler", e)); }
                        }
                    }
                }
                catch (Exception e)
                {
                    if (!announced) { log("glazewm: not reachable (" + (e.InnerException != null ? e.InnerException.Message : e.Message) + "), retrying"); announced = true; }
                }
                Thread.Sleep(3000);
            }
        }
    }
}

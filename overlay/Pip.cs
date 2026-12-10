// Pip (Bolt): the floating desktop robot of the pocket-pet mod.
// pip.ps1 compiles this file once (C# 5, .NET Framework WPF) and runs Program.Run.
// Each Claude Code chat writes <data>/chats/<id>.json; Pip shows the most urgent
// chat on its screen and gives every chat a hand in that chat's mood colour.
// Keep this file ASCII and C# 5: no $"", ?., nameof, => members or out var.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace PocketPet
{
    public static class Program
    {
        public static void Run(string dataDir)
        {
            // Drawing without the GPU was lighter here (measured: ~1-4% of one core,
            // ~125 MB, against ~150 MB on the GPU). PIP_RENDER=gpu switches it back.
            if (Environment.GetEnvironmentVariable("PIP_RENDER") != "gpu")
                System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            var window = new PipWindow(dataDir);
            window.ShowDialog();
        }
    }

    // ------------------------------------------------------------ data -----

    public class Chat
    {
        public string Id = "";
        public string HostId = "";
        public string Folder = "";
        public string Kind = "idle";
        public string Tool = "";
        public string Line = "";
        public double Updated;
        public double Heartbeat;
        public double BusySince;
        public int Helpers;
        public int TasksDone, Snacks, Pats;
        public string Title = "";
        public bool IsLegacy;
        public int Order;
    }

    // Dark glass like Pip's screen: tinted base, a glow from the left, faint scan lines, gloss and a bright rim.
    public class Glass
    {
        public Grid Root; public Border Base, Glow, Lines, Host, Gloss, Rim; public string TintKey = "";
    }

    public class Pill
    {
        public Glass G; public TextBlock Title, Line; public string ChatId = "", Kind = "";
    }

    public static class GlassKit
    {
        static Color C(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        static Color A(Color c, byte a) { return Color.FromArgb(a, c.R, c.G, c.B); }

        static LinearGradientBrush Stops(System.Windows.Point a, System.Windows.Point b, params object[] pairs)
        {
            var g = new LinearGradientBrush { StartPoint = a, EndPoint = b };
            for (int i = 0; i < pairs.Length; i += 2) g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(int)pairs[i], 255, 255, 255), (double)pairs[i + 1]));
            g.Freeze();
            return g;
        }

        static readonly Brush ScanLines = MakeLines();
        static Brush MakeLines()
        {
            var g = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new System.Windows.Point(0, 0), EndPoint = new System.Windows.Point(0, 7), SpreadMethod = GradientSpreadMethod.Repeat };
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0x10, 255, 255, 255), 0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0x10, 255, 255, 255), 0.14));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.15));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 255, 255), 1));
            g.Freeze();
            return g;
        }
        static readonly Brush GlossBrush = Stops(new System.Windows.Point(0, 0), new System.Windows.Point(0.2, 1), 0x40, 0.0, 0x14, 0.42, 0x00, 0.45, 0x00, 0.85, 0x0D, 1.0);
        static readonly Brush RimBrush = Stops(new System.Windows.Point(0, 0), new System.Windows.Point(0, 1), 0x80, 0.0, 0x00, 0.45, 0x00, 0.85, 0x26, 1.0);
        static readonly Brush EdgeBrush = MakeEdge();
        static Brush MakeEdge() { var b = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0)); b.Freeze(); return b; }

        public static Glass Make(UIElement content, Thickness pad)
        {
            var g = new Glass { Root = new Grid() };
            g.Base = new Border { BorderBrush = EdgeBrush, BorderThickness = new Thickness(1) };
            g.Glow = new Border { IsHitTestVisible = false };
            g.Lines = new Border { Background = ScanLines, IsHitTestVisible = false };
            g.Host = new Border { Padding = pad, Child = content };
            g.Gloss = new Border { Background = GlossBrush, IsHitTestVisible = false };
            g.Rim = new Border { BorderBrush = RimBrush, BorderThickness = new Thickness(1), Margin = new Thickness(1), IsHitTestVisible = false };
            foreach (var b in new[] { g.Base, g.Glow, g.Lines, g.Host, g.Gloss, g.Rim }) g.Root.Children.Add(b);
            g.Root.SizeChanged += delegate
            {
                // A pill: fully rounded ends, capped so tall pills stay soft rectangles.
                var r = Math.Min(g.Root.ActualHeight / 2, 22);
                foreach (var b in new[] { g.Base, g.Glow, g.Lines, g.Gloss }) b.CornerRadius = new CornerRadius(r);
                g.Rim.CornerRadius = new CornerRadius(Math.Max(0, r - 1));
            };
            return g;
        }

        public static void Tint(Glass g, string accent, string dark)
        {
            var key = accent + dark;
            if (g.TintKey == key) return;
            g.TintKey = key;
            g.Base.Background = new SolidColorBrush(A(C(dark), 0xF0));
            var ac = C(accent);
            var glow = new RadialGradientBrush { GradientOrigin = new System.Windows.Point(0.5, 0.5), Center = new System.Windows.Point(0.5, 0.5), RadiusX = 0.7, RadiusY = 1.2 };
            glow.GradientStops.Add(new GradientStop(A(ac, 0x46), 0));
            glow.GradientStops.Add(new GradientStop(A(ac, 0), 1));
            g.Glow.Background = glow;
        }

        public static Pill MakePill()
        {
            var p = new Pill();
            // No dot: the pill's own tint says the state.
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            p.Title = new TextBlock { FontFamily = new FontFamily("Segoe UI"), FontSize = 10, Foreground = new SolidColorBrush(Color.FromArgb(0xA0, 255, 255, 255)), TextTrimming = TextTrimming.CharacterEllipsis };
            p.Line = new TextBlock { FontFamily = new FontFamily("Segoe UI"), FontSize = 12, Foreground = new SolidColorBrush(C("#F4F2EC")), TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis };
            text.Children.Add(p.Title); text.Children.Add(p.Line);
            p.G = Make(text, new Thickness(16, 6, 16, 7));
            p.G.Root.Width = 206;
            return p;
        }

        public static void FillPill(Pill p, string kind, string title, string line)
        {
            if (!Pictos.Moods.ContainsKey(kind)) kind = "idle";
            if (p.Kind != kind)
            {
                p.Kind = kind;
                var m = Pictos.Moods[kind];
                Tint(p.G, m[0], m[1]);
            }
            if (p.Title.Text != title) p.Title.Text = title;
            var tv = title.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (p.Title.Visibility != tv) p.Title.Visibility = tv;
            if (p.Line.Text != line) p.Line.Text = line;
            // One line under a title, two without: the pill keeps to its row.
            var mh = title.Length > 0 ? 17.0 : 33.0;
            if (p.Line.MaxHeight != mh) p.Line.MaxHeight = mh;
        }
    }

    public class Settings
    {
        public static readonly Dictionary<string, object> Defaults = new Dictionary<string, object>
        {
            { "size", 1.0 }, { "look", "glass" },
            { "showText", true }, { "fadeText", true }, { "workTimer", true }, { "hoverCard", true },
            { "helperBots", false }, { "seasonalHat", true }, { "spotify", false },
            { "followPointer", true }, { "transitions", true }, { "focusMode", false },
            { "chime", false }, { "freezeIdle", false }, { "wander", false },
            { "rimColor", "" }, { "feetColor", "" }, { "pillsTucked", false },
        };

        readonly string path;
        Dictionary<string, object> values = new Dictionary<string, object>();
        public DateTime LastWrite = DateTime.MinValue;

        public Settings(string path) { this.path = path; Load(); }

        public void Load()
        {
            values = new Dictionary<string, object>();
            try
            {
                if (File.Exists(path))
                {
                    var text = File.ReadAllText(path).TrimStart('\uFEFF');
                    var parsed = new JavaScriptSerializer().DeserializeObject(text) as Dictionary<string, object>;
                    if (parsed != null) values = parsed;
                    LastWrite = File.GetLastWriteTimeUtc(path);
                }
            }
            catch { }
        }

        public void Save()
        {
            try
            {
                var all = new Dictionary<string, object>(values);
                File.WriteAllText(path, new JavaScriptSerializer().Serialize(all));
                LastWrite = File.GetLastWriteTimeUtc(path);
            }
            catch { }
        }

        public bool Flag(string key)
        {
            object v;
            if (values.TryGetValue(key, out v) && v is bool) return (bool)v;
            return (bool)Defaults[key];
        }

        public double Number(string key)
        {
            object v;
            if (values.TryGetValue(key, out v))
            {
                try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { }
            }
            return Convert.ToDouble(Defaults[key], CultureInfo.InvariantCulture);
        }

        public string Text(string key)
        {
            object v;
            if (values.TryGetValue(key, out v) && v is string) return (string)v;
            return (string)Defaults[key];
        }

        public void Set(string key, object value) { values[key] = value; Save(); }
    }

    // --------------------------------------------------------- pictures ----

    public static class Pictos
    {
        public static readonly Dictionary<string, string[]> Moods = new Dictionary<string, string[]>
        {
            { "idle",       new[] { "#5DCAA5", "#1F2B28" } },
            { "thinking",   new[] { "#AFA9EC", "#24223A" } },
            { "working",    new[] { "#FAC775", "#2E2718" } },
            { "compacting", new[] { "#FAC775", "#2E2718" } },
            { "waiting",    new[] { "#ED93B1", "#33202A" } },
            { "question",   new[] { "#85B7EB", "#1C2634" } },
            { "happy",      new[] { "#97C459", "#202A16" } },
            { "petted",     new[] { "#ED93B1", "#33202A" } },
            { "oops",       new[] { "#F09595", "#361C1C" } },
            { "sleepy",     new[] { "#8C8B85", "#1E1E1D" } },
        };

        static string F(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        static string Stroke(string d, string c, double w, double op = 1)
        {
            return "<Path Data=\"" + d + "\" Stroke=\"" + c + "\" StrokeThickness=\"" + F(w) + "\" Opacity=\"" + F(op) +
                   "\" StrokeStartLineCap=\"Round\" StrokeEndLineCap=\"Round\" StrokeLineJoin=\"Round\"/>";
        }
        static string Fill(string d, string c, double op = 1)
        {
            return "<Path Data=\"" + d + "\" Fill=\"" + c + "\" Opacity=\"" + F(op) + "\"/>";
        }
        static string Dot(double x, double y, double r, string c, double op = 1)
        {
            return "<Path Fill=\"" + c + "\" Opacity=\"" + F(op) + "\"><Path.Data><EllipseGeometry Center=\"" + F(x) + "," + F(y) +
                   "\" RadiusX=\"" + F(r) + "\" RadiusY=\"" + F(r) + "\"/></Path.Data></Path>";
        }
        static string Ring(double x, double y, double rx, double ry, string c, double w)
        {
            return "<Path Stroke=\"" + c + "\" StrokeThickness=\"" + F(w) + "\"><Path.Data><EllipseGeometry Center=\"" + F(x) + "," + F(y) +
                   "\" RadiusX=\"" + F(rx) + "\" RadiusY=\"" + F(ry) + "\"/></Path.Data></Path>";
        }
        static string Rect(double x, double y, double w, double h, double r, string c, double op = 1)
        {
            return "<Path Fill=\"" + c + "\" Opacity=\"" + F(op) + "\"><Path.Data><RectangleGeometry Rect=\"" + F(x) + "," + F(y) + "," + F(w) + "," + F(h) +
                   "\" RadiusX=\"" + F(r) + "\" RadiusY=\"" + F(r) + "\"/></Path.Data></Path>";
        }
        static string Text(string t, double x, double y, double size, string c)
        {
            return "<TextBlock Text=\"" + t + "\" Canvas.Left=\"" + F(x) + "\" Canvas.Top=\"" + F(y) + "\" FontSize=\"" + F(size) +
                   "\" FontFamily=\"Segoe UI\" FontWeight=\"Bold\" Foreground=\"" + c + "\"/>";
        }
        static string Group(string name, string inner) { return "<Canvas x:Name=\"" + name + "\">" + inner + "</Canvas>"; }
        static string Turn(double deg, string inner)
        {
            return "<Canvas><Canvas.RenderTransform><RotateTransform Angle=\"" + F(deg) + "\"/></Canvas.RenderTransform>" + inner + "</Canvas>";
        }
        static string Star(double x, double y, double s, string c)
        {
            double a = s, b = s * 0.28;
            return Fill("M" + F(x) + "," + F(y - a) + " L" + F(x + b) + "," + F(y - b) + " L" + F(x + a) + "," + F(y) + " L" + F(x + b) + "," + F(y + b) +
                        " L" + F(x) + "," + F(y + a) + " L" + F(x - b) + "," + F(y + b) + " L" + F(x - a) + "," + F(y) + " L" + F(x - b) + "," + F(y - b) + " Z", c);
        }

        public static string Build(string key, string c, string bg)
        {
            switch (key)
            {
                case "idle":
                    return Group("A1", Rect(-21, -13, 13, 18, 6.5, c) + Dot(-17, -8, 2.4, "#FFFFFF", 0.85)) +
                           Group("A2", Rect(8, -13, 13, 18, 6.5, c) + Dot(12, -8, 2.4, "#FFFFFF", 0.85)) +
                           Stroke("M-7,12 Q0,18 7,12", c, 3.2);
                case "thinking":
                    return Group("A1", Dot(-18, 0, 6.5, c)) + Group("A2", Dot(0, 0, 6.5, c)) + Group("A3", Dot(18, 0, 6.5, c));
                case "waiting":
                    return Group("A1", Rect(-13, -6, 26, 22, 5, c) + Stroke("M-8,-6 L-8,-12 A8,8 0 0 1 8,-12 L8,-6", c, 4.5) +
                                       Dot(0, 3, 3.2, bg) + Rect(-1.5, 4, 3, 7, 1.5, bg));
                case "question":
                    return Group("A1", Stroke("M-12,-10 Q-12,-24 0,-24 Q13,-24 13,-12 Q13,-3 3,1 Q0,3 0,9", c, 6.5) + Dot(0, 20, 4.2, c));
                case "happy":
                    return Group("A1", Stroke("M-19,0 L-6,13 L20,-14", c, 7)) + Group("A2", Star(-25, -20, 5, c)) + Group("A3", Star(25, 19, 4, c));
                case "petted":
                    return Group("A1", Fill("M0,20 C-26,2 -22,-22 -6,-18 Q-1,-17 0,-10 Q1,-17 6,-18 C22,-22 26,2 0,20 Z", c) + Dot(-10, -10, 3, "#FFFFFF", 0.5));
                case "oops":
                    return Group("A1", Stroke("M-15,-15 L15,15 M15,-15 L-15,15", c, 7)) + Group("A2", Rect(-32, -22, 18, 3, 0, c, 0.35)) +
                           Group("A3", Rect(14, 18, 20, 3, 0, c, 0.35));
                case "sleepy":
                    return Group("A1", Fill("M-2,-17 A16,16 0 1 0 14,6 A12,12 0 1 1 -2,-17 Z", c)) + Group("A2", Text("z", 10, -14, 10, c)) +
                           Group("A3", Text("Z", 17, -24, 14, c));
                case "compacting":
                    // A hammer pounding a stack of pages.
                    return Group("A2", Rect(-24, 16, 34, 5, 1.5, c, 0.55) + Rect(-21, 10, 34, 5, 1.5, c, 0.75) + Rect(-25, 4, 34, 5, 1.5, c)) +
                           Group("A3", Stroke("M-30,-2 L-34,-7 M14,-2 L18,-7", c, 2.2, 0.9)) +
                           Group("A1", Stroke("M2,-6 L29,-6", c, 4.5) + Rect(-17, -13, 19, 13, 3, c) + Rect(-17, -13, 4, 13, 1.5, bg, 0.35));
                case "terminal":
                    return Fill("M-22,-18 L26,-18 L20,18 L-28,18 Z", c) + Stroke("M-15,-8 L-6,0 L-17,8", bg, 4) + Group("A1", Stroke("M-2,9 L10,9", bg, 4));
                case "edit":
                    return Group("A2", Stroke("M-22,20 L4,20", c, 3, 0.5)) +
                           Group("A1", Turn(45, Rect(-6, -24, 12, 34, 2, c) + Fill("M-6,10 L0,22 L6,10 Z", c) + Rect(-6, -24, 12, 6, 2, "#ED93B1")));
                case "read":
                    return Fill("M-14,-22 L6,-22 L14,-14 L14,22 L-14,22 Z", c) + Fill("M6,-22 L6,-14 L14,-14 Z", bg, 0.35) +
                           Stroke("M-7,-8 L7,-8 M-7,0 L7,0 M-7,8 L3,8", bg, 3) + Group("A1", Rect(-10, -10, 20, 4, 2, bg, 0.35));
                case "search":
                    return Group("A1", Ring(-5, -5, 13, 13, c, 5.5) + Stroke("M5,5 L18,18", c, 7));
                case "web":
                    return Ring(0, 0, 20, 20, c, 4) + Group("A1", Ring(0, 0, 8, 20, c, 3)) + Stroke("M-20,0 L20,0 M-17,-10 L17,-10 M-17,10 L17,10", c, 3);
                case "agent":
                    return Group("A1", Rect(-26, -12, 22, 20, 6, c) + Dot(-19, -3, 2.5, bg) + Dot(-11, -3, 2.5, bg)) +
                           Group("A2", Rect(4, -12, 22, 20, 6, c) + Dot(11, -3, 2.5, bg) + Dot(19, -3, 2.5, bg));
                case "code":
                    return Stroke("M-10,-14 L-24,0 L-10,14", c, 5) + Stroke("M10,-14 L24,0 L10,14", c, 5) + Group("A1", Stroke("M4,-18 L-4,18", c, 4));
                default: // gear
                    var teeth = new StringBuilder();
                    for (int a = 0; a < 360; a += 45) teeth.Append(Turn(a, Rect(-4, -24, 8, 10, 2, c)));
                    return Group("A1", teeth + Dot(0, 0, 15, c) + Dot(0, 0, 6, bg));
            }
        }

        public static string ToolPicto(string tool)
        {
            if (Regex.IsMatch(tool, "^(Bash|PowerShell|BashOutput|KillShell|Monitor)$")) return "terminal";
            if (Regex.IsMatch(tool, "^(Edit|Write|MultiEdit|NotebookEdit)$")) return "edit";
            if (tool == "Read") return "read";
            if (Regex.IsMatch(tool, "^(Grep|Glob|ToolSearch|LS)$")) return "search";
            if (Regex.IsMatch(tool, "^(WebFetch|WebSearch)$|Browser|chrome|navigate")) return "web";
            if (Regex.IsMatch(tool, "^(Agent|Task|SendMessage|Workflow)$")) return "agent";
            if (Regex.IsMatch(tool, "javascript|python|exec|repl|run_")) return "code";
            return "gear";
        }

        public static readonly Dictionary<string, string> ToolWords = new Dictionary<string, string>
        {
            { "terminal", "the terminal" }, { "edit", "the editor" }, { "read", "a file" }, { "search", "search" },
            { "web", "the web" }, { "agent", "a helper" }, { "code", "code" }, { "gear", "a tool" },
        };
    }

    // ------------------------------------------------------------ win32 ----

    static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO { public int Size; public RECT Monitor; public RECT Work; public uint Flags; }

        [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO info);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    }

    // --------------------------------------------------- spotify volume ----

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        int GetAudioSessionControl(IntPtr groupingParam, int streamFlags, out IntPtr sessionControl);
        int GetSimpleAudioVolume(IntPtr groupingParam, int streamFlags, out IntPtr audioVolume);
        int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        int GetCount(out int count);
        int GetSession(int index, out IAudioSessionControl2 session);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        int GetState(out int state);
        int GetDisplayName(out IntPtr name);
        int SetDisplayName(IntPtr name, IntPtr ctx);
        int GetIconPath(out IntPtr path);
        int SetIconPath(IntPtr path, IntPtr ctx);
        int GetGroupingParam(out Guid param);
        int SetGroupingParam(IntPtr param, IntPtr ctx);
        int RegisterAudioSessionNotification(IntPtr client);
        int UnregisterAudioSessionNotification(IntPtr client);
        int GetSessionIdentifier(out IntPtr id);
        int GetSessionInstanceIdentifier(out IntPtr id);
        int GetProcessId(out uint pid);
        int IsSystemSoundsSession();
        int SetDuckingPreference(bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        int SetMasterVolume(float level, ref Guid ctx);
        int GetMasterVolume(out float level);
        int SetMute(bool mute, ref Guid ctx);
        int GetMute(out bool mute);
    }

    static class Spotify
    {
        const int WM_APPCOMMAND = 0x319;

        public static Process[] Processes() { return Process.GetProcessesByName("Spotify"); }

        public static Process MainProcess()
        {
            return Processes().FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero);
        }

        // "Artist - Song" while playing; Spotify's own name while paused.
        public static string NowPlaying(out bool isPlaying, out bool isRunning)
        {
            var procs = Processes();
            isRunning = procs.Length > 0;
            isPlaying = false;
            var main = procs.FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrEmpty(p.MainWindowTitle));
            if (main == null) return isRunning ? "Spotify" : "";
            var title = main.MainWindowTitle;
            if (title.StartsWith("Spotify", StringComparison.Ordinal)) return "Paused";
            isPlaying = true;
            return title;
        }

        // 14 play/pause, 11 next, 12 previous.
        public static void Command(int appCommand, byte mediaKey)
        {
            var main = MainProcess();
            if (main != null)
            {
                Native.SendMessage(main.MainWindowHandle, WM_APPCOMMAND, main.MainWindowHandle, (IntPtr)(appCommand << 16));
                return;
            }
            Native.keybd_event(mediaKey, 0, 0, UIntPtr.Zero);
            Native.keybd_event(mediaKey, 0, 2, UIntPtr.Zero);
        }

        static List<ISimpleAudioVolume> Volumes()
        {
            var result = new List<ISimpleAudioVolume>();
            var ids = new HashSet<uint>(Processes().Select(p => (uint)p.Id));
            if (ids.Count == 0) return result;
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            IMMDevice device;
            if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device == null) return result;
            var iid = typeof(IAudioSessionManager2).GUID;
            object o;
            if (device.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return result;
            var manager = (IAudioSessionManager2)o;
            IAudioSessionEnumerator sessions;
            if (manager.GetSessionEnumerator(out sessions) != 0) return result;
            int count;
            sessions.GetCount(out count);
            for (int i = 0; i < count; i++)
            {
                IAudioSessionControl2 control;
                if (sessions.GetSession(i, out control) != 0 || control == null) continue;
                uint pid;
                control.GetProcessId(out pid);
                if (ids.Contains(pid))
                {
                    var volume = control as ISimpleAudioVolume;
                    if (volume != null) result.Add(volume);
                }
            }
            return result;
        }

        public static double GetVolume()
        {
            try
            {
                foreach (var v in Volumes()) { float level; v.GetMasterVolume(out level); return level; }
            }
            catch { }
            return -1;
        }

        public static void SetVolume(double level)
        {
            try
            {
                var ctx = Guid.Empty;
                foreach (var v in Volumes()) v.SetMasterVolume((float)Math.Max(0, Math.Min(1, level)), ref ctx);
            }
            catch { }
        }
    }

    // ------------------------------------------------------------ window ---

    public class PipWindow : Window
    {
        class Part { public FrameworkElement El; public ScaleTransform S; public RotateTransform R; public TranslateTransform T; }
        class Hand
        {
            public Canvas Root; public Ellipse Halo; public Ellipse Body; public TranslateTransform Move;
            public string ChatId = ""; public double X, Y; public bool IsNew = true; public string DrawnFor = "-";
        }

        const double BaseW = 230, PetH = 182, TextH = 48, StripH = 52;
        static readonly double[][] Slots =
        {
            new double[] { -52, 16 }, new double[] { 52, 16 }, new double[] { -60, -14 }, new double[] { 60, -14 },
            new double[] { -46, 42 }, new double[] { 46, 42 }, new double[] { -64, -40 }, new double[] { 64, -40 },
        };
        static readonly string[] Urgency = { "waiting", "question", "oops", "compacting", "working", "thinking", "happy", "idle", "sleepy" };
        static readonly HashSet<string> Busy = new HashSet<string> { "thinking", "working", "compacting" };

        readonly string dataDir, chatsDir, legacyFile, posFile;
        readonly Settings settings;
        readonly Dictionary<string, Chat> chats = new Dictionary<string, Chat>();
        readonly Dictionary<string, DateTime> seenWrite = new Dictionary<string, DateTime>();
        readonly Dictionary<string, string> titleFiles = new Dictionary<string, string>();
        readonly List<Hand> hands = new List<Hand>();
        readonly Stopwatch clock = Stopwatch.StartNew();
        int nextOrder;
        volatile bool dirty = true, settingsDirty;
        DateTime lastFullScan = DateTime.MinValue;
        FileSystemWatcher watcher;

        // Elements from the XAML.
        Grid root; RowDefinition textRow; ScaleTransform zoom; Canvas pet, handsLayer, bots, headCanvas, pictoHost, hat;
        ScaleTransform pictoScale; RotateTransform headRot; TranslateTransform headMove, footL, footR;
        Rectangle screen, backlight, flash, shell, footLShape, footRShape; Border bubble, strip, card; TextBlock songText, playGlyph;
        StackPanel rolloutStack; ScaleTransform rolloutZoom; List<Pill> rolloutPills = new List<Pill>(); Pill bubblePill; Glass stripGlass;
        Grid tuck; RotateTransform tuckTurn; bool rolloutCoversBubble, rolloutDown; int rolloutVersion;
        // Room the rolled-out pills take under Pip, so the Spotify pill moves down below them.
        double rowExtra;
        // Always on top: among always-on-top windows the last one activated wins, so Pip
        // takes the top back every 2 s (without taking focus) unless his own UI is open.
        double lastTopmost; bool colorsOpen;
        // Pip's own drag (the system one shows only an outline when Windows is set that way).
        bool dragging, dragMoved; System.Windows.Point dragFrom; double dragLeft, dragTop; Hand dragHand;
        // The text pill faded away when idle: its row folds up so the Spotify pill moves up.
        bool textFaded, textFolding; double fadeTarget = 1;
        // Rolling out above the head: the text pill slid up behind Pip meanwhile.
        bool rolloutTextUp; Rectangle volFill; Ellipse volThumb; Grid volTrack; Popup cardPopup;

        Dictionary<string, Part> parts = new Dictionary<string, Part>();
        string shownKind = "", shownPicto = "", shownChatId = "";
        double since, hopAt = -10, lookX, lookY;
        DateTime pattedUntil = DateTime.MinValue, lostUntil = DateTime.MinValue;
        bool transitioning;
        string pendingKind, pendingPicto;
        HashSet<string> urgentBefore = new HashSet<string>();
        double calmSince;
        DispatcherTimer anim, poll, hoverTimer;
        double lastFrame;

        // Wandering (easter egg).
        int wanderMode; // 0 home, 1 walking, 2 pausing, 3 going home
        double homeLeft, homeTop, wanderDir = 1, wanderUntil;
        Random random = new Random();

        // Spotify.
        bool volDragging; double lastSpotifyPoll = -10;

        public PipWindow(string dataDir)
        {
            this.dataDir = dataDir;
            chatsDir = System.IO.Path.Combine(dataDir, "chats");
            legacyFile = System.IO.Path.Combine(dataDir, "state.json");
            posFile = System.IO.Path.Combine(dataDir, "position.json");
            Directory.CreateDirectory(chatsDir);
            settings = new Settings(System.IO.Path.Combine(dataDir, "settings.json"));

            Title = "Pip";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;

            Content = BuildContent();
            ApplySize(settings.Number("size"), false, true);
            PlaceAtStart();
            ApplyLook();
            ApplyColors(settings.Text("rimColor"), settings.Text("feetColor"));
            BuildMenu();
            WireMouse();
            WatchFiles();

            poll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            poll.Tick += delegate { SafeRun(Poll); };
            anim = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
            anim.Tick += delegate { SafeRun(Frame); };
            Closed += delegate { poll.Stop(); anim.Stop(); if (watcher != null) watcher.Dispose(); };

            Poll();
            poll.Start();
            anim.Start();

            // Test switch: PIP_OPEN=menu or PIP_OPEN=colors shows that UI on start.
            var open = Environment.GetEnvironmentVariable("PIP_OPEN");
            if (open == "menu" || open == "menu-behaviour")
            {
                var later = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
                later.Tick += delegate
                {
                    later.Stop(); Activate();
                    ContextMenu.PlacementTarget = this; ContextMenu.Placement = PlacementMode.Left; ContextMenu.IsOpen = true;
                    var sub = (MenuItem)ContextMenu.Items[open == "menu" ? 3 : 4];
                    var again = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
                    again.Tick += delegate { again.Stop(); sub.IsSubmenuOpen = true; };
                    again.Start();
                };
                later.Start();
            }
            if (open == "colors") Loaded += delegate { OpenColors(); };
            if (open == "rollout")
            {
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Environment.GetEnvironmentVariable("PIP_OPEN_CLOSE") != null ? 5 : 3) };
                int ticks = 0;
                t.Tick += delegate { ticks++; if (ticks == 1) { OpenRollout(); if (Environment.GetEnvironmentVariable("PIP_OPEN_CLOSE") == null) t.Stop(); } else { t.Stop(); CloseRollout(); } };
                t.Start();
            }
            if (open == "tuck")
            {
                int clicks = 0;
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                t.Tick += delegate
                {
                    clicks++;
                    tuck.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent, Source = tuck });
                    if (clicks == 2) t.Stop();
                };
                t.Start();
            }
        }

        static void SafeRun(Action a)
        {
            try { a(); }
            catch (Exception e)
            {
                if (Environment.GetEnvironmentVariable("PIP_DEBUG") != null) Console.Error.WriteLine(e);
            }
        }

        double Now { get { return clock.Elapsed.TotalSeconds; } }
        static double EpochMs { get { return (DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; } }

        // -------------------------------------------------------- build ----

        UIElement BuildContent()
        {
            const string xaml = @"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
      x:Name='Root' Width='230' VerticalAlignment='Top' HorizontalAlignment='Left'>
  <Grid.LayoutTransform><ScaleTransform x:Name='Zoom' ScaleX='1' ScaleY='1'/></Grid.LayoutTransform>
  <Grid.RowDefinitions><RowDefinition Height='182'/><RowDefinition x:Name='TextRow' Height='48'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
  <Canvas x:Name='Pet' Width='124' Height='112' VerticalAlignment='Top' HorizontalAlignment='Center' Margin='0,30,0,0'>
    <Canvas.LayoutTransform><ScaleTransform ScaleX='1.3' ScaleY='1.3'/></Canvas.LayoutTransform>
    <Canvas>
      <Canvas.RenderTransform><TranslateTransform X='62' Y='52'/></Canvas.RenderTransform>
      <Rectangle x:Name='FootLShape' Canvas.Left='-31' Canvas.Top='46' Width='18' Height='8' RadiusX='4' RadiusY='4' Stroke='#A9A79F' StrokeThickness='1.2'>
        <Rectangle.Fill><LinearGradientBrush StartPoint='0,0' EndPoint='0,1'><GradientStop Color='#FBFAF6' Offset='0'/><GradientStop Color='#DAD8CF' Offset='1'/></LinearGradientBrush></Rectangle.Fill>
        <Rectangle.RenderTransform><TranslateTransform x:Name='FootL'/></Rectangle.RenderTransform>
      </Rectangle>
      <Rectangle x:Name='FootRShape' Canvas.Left='13' Canvas.Top='46' Width='18' Height='8' RadiusX='4' RadiusY='4' Stroke='#A9A79F' StrokeThickness='1.2'>
        <Rectangle.Fill><LinearGradientBrush StartPoint='0,0' EndPoint='0,1'><GradientStop Color='#FBFAF6' Offset='0'/><GradientStop Color='#DAD8CF' Offset='1'/></LinearGradientBrush></Rectangle.Fill>
        <Rectangle.RenderTransform><TranslateTransform x:Name='FootR'/></Rectangle.RenderTransform>
      </Rectangle>
      <Grid x:Name='Tuck' Canvas.Left='-9' Canvas.Top='44' Width='18' Height='12' Background='#02FFFFFF' Cursor='Hand' Opacity='0.7'>
        <Path Data='M1,5 L5,1 L9,5' Width='10' Height='6' Stroke='#A9A79F' StrokeThickness='1.6' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'
              HorizontalAlignment='Center' VerticalAlignment='Center' RenderTransformOrigin='0.5,0.5'>
          <Path.RenderTransform><RotateTransform x:Name='TuckTurn'/></Path.RenderTransform>
        </Path>
      </Grid>
      <Canvas x:Name='Bots'/>
      <Canvas x:Name='Hands'/>
      <Canvas x:Name='Head'>
        <Canvas.RenderTransform><TransformGroup><RotateTransform x:Name='HeadRot'/><TranslateTransform x:Name='HeadMove'/></TransformGroup></Canvas.RenderTransform>
        <Rectangle x:Name='Shell' Canvas.Left='-44' Canvas.Top='-42' Width='88' Height='80' RadiusX='24' RadiusY='24' Stroke='#A9A79F' StrokeThickness='1.4'>
          <Rectangle.Fill><LinearGradientBrush StartPoint='0,0' EndPoint='0,1'><GradientStop Color='#FDFCF9' Offset='0'/><GradientStop Color='#EAE8E0' Offset='0.6'/><GradientStop Color='#DCDAD1' Offset='1'/></LinearGradientBrush></Rectangle.Fill>
        </Rectangle>
        <Rectangle x:Name='Screen' Canvas.Left='-37' Canvas.Top='-35' Width='74' Height='66' RadiusX='17' RadiusY='17' Fill='#1F2B28' Stroke='#55000000' StrokeThickness='1'/>
        <Rectangle x:Name='Backlight' Canvas.Left='-37' Canvas.Top='-35' Width='74' Height='66' RadiusX='17' RadiusY='17'/>
        <Canvas Opacity='0.06'>
          <Rectangle Canvas.Left='-35' Canvas.Top='-27' Width='70' Height='1' Fill='White'/>
          <Rectangle Canvas.Left='-36' Canvas.Top='-17' Width='72' Height='1' Fill='White'/>
          <Rectangle Canvas.Left='-37' Canvas.Top='-7' Width='74' Height='1' Fill='White'/>
          <Rectangle Canvas.Left='-37' Canvas.Top='3' Width='74' Height='1' Fill='White'/>
          <Rectangle Canvas.Left='-36' Canvas.Top='13' Width='72' Height='1' Fill='White'/>
          <Rectangle Canvas.Left='-35' Canvas.Top='23' Width='70' Height='1' Fill='White'/>
        </Canvas>
        <Canvas>
          <Canvas.Clip><RectangleGeometry Rect='-37,-35,74,66' RadiusX='17' RadiusY='17'/></Canvas.Clip>
          <Canvas x:Name='PictoHost'>
            <Canvas.RenderTransform><TransformGroup><ScaleTransform x:Name='PictoScale' CenterY='-2'/><TranslateTransform Y='-2'/></TransformGroup></Canvas.RenderTransform>
          </Canvas>
          <Rectangle x:Name='Flash' Canvas.Left='-37' Canvas.Top='-35' Width='74' Height='66' Fill='White' Opacity='0'/>
        </Canvas>
        <Rectangle Canvas.Left='-37' Canvas.Top='-35' Width='74' Height='66' RadiusX='17' RadiusY='17' IsHitTestVisible='False'>
          <Rectangle.Fill>
            <LinearGradientBrush StartPoint='0,0' EndPoint='0.55,1'>
              <GradientStop Color='#4DFFFFFF' Offset='0'/><GradientStop Color='#1AFFFFFF' Offset='0.34'/><GradientStop Color='#00FFFFFF' Offset='0.36'/>
              <GradientStop Color='#00FFFFFF' Offset='0.82'/><GradientStop Color='#0DFFFFFF' Offset='1'/>
            </LinearGradientBrush>
          </Rectangle.Fill>
        </Rectangle>
        <Rectangle Canvas.Left='-36.4' Canvas.Top='-34.4' Width='72.8' Height='64.8' RadiusX='16.5' RadiusY='16.5' StrokeThickness='1.1' IsHitTestVisible='False'>
          <Rectangle.Stroke>
            <LinearGradientBrush StartPoint='0,0' EndPoint='0,1'>
              <GradientStop Color='#80FFFFFF' Offset='0'/><GradientStop Color='#00FFFFFF' Offset='0.45'/><GradientStop Color='#00FFFFFF' Offset='0.85'/><GradientStop Color='#26FFFFFF' Offset='1'/>
            </LinearGradientBrush>
          </Rectangle.Stroke>
        </Rectangle>
        <Canvas x:Name='Hat' Visibility='Collapsed' IsHitTestVisible='False'>
          <Path Data='M-31,-46 C-27,-64 -12,-72 2,-71 C17,-70 31,-63 39,-54 L33,-50 C27,-56 19,-59 12,-57 C16,-54 18,-50 18,-47 Z' Stroke='#8E2424' StrokeThickness='1'>
            <Path.Fill><LinearGradientBrush StartPoint='0,0' EndPoint='1,1'><GradientStop Color='#F05454' Offset='0'/><GradientStop Color='#C42F2F' Offset='1'/></LinearGradientBrush></Path.Fill>
          </Path>
          <Rectangle Canvas.Left='-36' Canvas.Top='-51' Width='58' Height='10' RadiusX='5' RadiusY='5' Fill='#FBFAF6' Stroke='#D5D2C8' StrokeThickness='1'>
            <Rectangle.RenderTransform><RotateTransform Angle='-4' CenterX='29' CenterY='5'/></Rectangle.RenderTransform>
          </Rectangle>
          <Ellipse Canvas.Left='32' Canvas.Top='-58' Width='12' Height='12' Fill='#FBFAF6' Stroke='#D5D2C8' StrokeThickness='1'/>
        </Canvas>
      </Canvas>
    </Canvas>
  </Canvas>
  <Border x:Name='Bubble' Grid.Row='1' Panel.ZIndex='-1' VerticalAlignment='Top' HorizontalAlignment='Center' Width='206'/>
  <Border x:Name='Strip' Grid.Row='2' Width='206' Height='46' Margin='0,0,0,4' Visibility='Collapsed'>
    <Grid>
      <Grid.RowDefinitions><RowDefinition Height='16'/><RowDefinition Height='*'/></Grid.RowDefinitions>
      <TextBlock x:Name='SongText' FontFamily='Segoe UI' FontSize='11' Foreground='#E8E6DE' TextTrimming='CharacterEllipsis' VerticalAlignment='Center'/>
      <StackPanel Grid.Row='1' Orientation='Horizontal' VerticalAlignment='Center'>
        <TextBlock x:Name='PrevBtn' Text='&#xE892;' FontFamily='Segoe MDL2 Assets' FontSize='13' Foreground='#E8E6DE' Margin='0,0,10,0' Cursor='Hand' VerticalAlignment='Center' Background='Transparent'/>
        <TextBlock x:Name='PlayBtn' Text='&#xE768;' FontFamily='Segoe MDL2 Assets' FontSize='15' Foreground='#1DB954' Margin='0,0,10,0' Cursor='Hand' VerticalAlignment='Center' Background='Transparent'/>
        <TextBlock x:Name='NextBtn' Text='&#xE893;' FontFamily='Segoe MDL2 Assets' FontSize='13' Foreground='#E8E6DE' Margin='0,0,12,0' Cursor='Hand' VerticalAlignment='Center' Background='Transparent'/>
        <TextBlock Text='&#xE767;' FontFamily='Segoe MDL2 Assets' FontSize='12' Foreground='#9C9A92' Margin='0,0,6,0' VerticalAlignment='Center'/>
        <Grid x:Name='VolTrack' Width='86' Height='14' Background='Transparent' Cursor='Hand' VerticalAlignment='Center'>
          <Rectangle Height='4' RadiusX='2' RadiusY='2' Fill='#4DFFFFFF' VerticalAlignment='Center'/>
          <Rectangle x:Name='VolFill' Height='4' RadiusX='2' RadiusY='2' Fill='#1DB954' VerticalAlignment='Center' HorizontalAlignment='Left' Width='40'/>
          <Ellipse x:Name='VolThumb' Width='10' Height='10' Fill='#FFFFFF' HorizontalAlignment='Left' VerticalAlignment='Center' Margin='35,0,0,0'/>
        </Grid>
      </StackPanel>
    </Grid>
  </Border>
</Grid>";
            root = (Grid)XamlReader.Parse(xaml);
            zoom = (ScaleTransform)root.FindName("Zoom");
            textRow = (RowDefinition)root.FindName("TextRow");
            pet = (Canvas)root.FindName("Pet");
            handsLayer = (Canvas)root.FindName("Hands");
            bots = (Canvas)root.FindName("Bots");
            headCanvas = (Canvas)root.FindName("Head");
            pictoHost = (Canvas)root.FindName("PictoHost");
            pictoScale = (ScaleTransform)root.FindName("PictoScale");
            hat = (Canvas)root.FindName("Hat");
            headRot = (RotateTransform)root.FindName("HeadRot");
            headMove = (TranslateTransform)root.FindName("HeadMove");
            footL = (TranslateTransform)root.FindName("FootL");
            footR = (TranslateTransform)root.FindName("FootR");
            screen = (Rectangle)root.FindName("Screen");
            shell = (Rectangle)root.FindName("Shell");
            footLShape = (Rectangle)root.FindName("FootLShape");
            footRShape = (Rectangle)root.FindName("FootRShape");
            backlight = (Rectangle)root.FindName("Backlight");
            flash = (Rectangle)root.FindName("Flash");
            bubble = (Border)root.FindName("Bubble");
            bubblePill = GlassKit.MakePill();
            bubble.Child = bubblePill.G.Root;
            tuck = (Grid)root.FindName("Tuck");
            tuckTurn = (RotateTransform)root.FindName("TuckTurn");
            strip = (Border)root.FindName("Strip");
            var stripInner = (UIElement)strip.Child;
            strip.Child = null;
            stripGlass = GlassKit.Make(stripInner, new Thickness(16, 4, 16, 4));
            GlassKit.Tint(stripGlass, "#1DB954", "#161B18");
            strip.Child = stripGlass.Root;
            songText = (TextBlock)root.FindName("SongText");
            playGlyph = (TextBlock)root.FindName("PlayBtn");
            volTrack = (Grid)root.FindName("VolTrack");
            volFill = (Rectangle)root.FindName("VolFill");
            volThumb = (Ellipse)root.FindName("VolThumb");

            WireSpotify((TextBlock)root.FindName("PrevBtn"), (TextBlock)root.FindName("NextBtn"));
            BuildCard();
            return root;
        }

        static Color ColorOf(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        static Color Mix(Color a, Color b, double t)
        {
            return Color.FromArgb(255, (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        // --------------------------------------------------------- size ----

        double Size { get { return zoom.ScaleX; } }
        // With the text off its row goes too, so the Spotify strip sits right under Pip.
        double BaseH { get { return PetH + (TextShown ? TextH : 0) + rowExtra + (StripOn ? StripH : 0); } }
        // The arrow between the feet tucks the pills away (and the hover pills with them).
        bool Tucked { get { return settings.Flag("pillsTucked"); } }
        bool TextOn { get { return settings.Flag("showText") && !Tucked; } }
        bool StripOn { get { return settings.Flag("spotify") && !Tucked; } }
        bool TextShown { get { return TextOn && !textFaded; } }

        void ApplySize(double s, bool save, bool initial)
        {
            s = Math.Round(Math.Min(2.0, Math.Max(0.6, s)), 2);
            double oldW = Width, oldH = Height;
            zoom.ScaleX = s; zoom.ScaleY = s;
            textRow.Height = new GridLength((TextShown ? TextH : 0) + rowExtra);
            Width = BaseW * s; Height = BaseH * s;
            if (!initial && !double.IsNaN(oldW))
            {
                // Grow around the feet: the bottom of the pet area stays put.
                double oldPetBottom = Top + PetH * (oldW / BaseW);
                Left = Left + (oldW - Width) / 2;
                Top = oldPetBottom - PetH * s;
                KeepOnScreen();
            }
            if (save) { settings.Set("size", s); SavePosition(); }
        }

        void KeepOnScreen()
        {
            double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
            double vr = vl + SystemParameters.VirtualScreenWidth, vb = vt + SystemParameters.VirtualScreenHeight;
            Left = Math.Min(Math.Max(Left, vl), vr - Width);
            Top = Math.Min(Math.Max(Top, vt), vb - Height);
        }

        void PlaceAtStart()
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - Width - 16;
            Top = area.Bottom - Height - 4;
            try
            {
                if (File.Exists(posFile))
                {
                    var p = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(posFile).TrimStart('\uFEFF')) as Dictionary<string, object>;
                    double l = Convert.ToDouble(p["left"], CultureInfo.InvariantCulture), t = Convert.ToDouble(p["top"], CultureInfo.InvariantCulture);
                    double vl = SystemParameters.VirtualScreenLeft, vt = SystemParameters.VirtualScreenTop;
                    if (l >= vl && t >= vt && l + Width <= vl + SystemParameters.VirtualScreenWidth && t + Height <= vt + SystemParameters.VirtualScreenHeight)
                    {
                        Left = l; Top = t;
                    }
                }
            }
            catch { }
        }

        void SavePosition()
        {
            try
            {
                File.WriteAllText(posFile, "{\"left\":" + Left.ToString(CultureInfo.InvariantCulture) + ",\"top\":" + Top.ToString(CultureInfo.InvariantCulture) + "}");
            }
            catch { }
        }

        // Pixel look: Pip drawn at a low resolution and scaled up without smoothing.
        void ApplyLook()
        {
            if (settings.Text("look") == "pixel")
            {
                pet.CacheMode = new BitmapCache(0.3) { SnapsToDevicePixels = true };
                RenderOptions.SetBitmapScalingMode(pet, BitmapScalingMode.NearestNeighbor);
            }
            else
            {
                pet.CacheMode = null;
                RenderOptions.SetBitmapScalingMode(pet, BitmapScalingMode.Unspecified);
            }
        }

        // ------------------------------------------------------ colours ----

        public static readonly string[][] ColorPresets =
        {
            new[] { "Bolt", "" }, new[] { "Graphite", "#4A4A50" }, new[] { "Mint", "#A8DCC8" }, new[] { "Sky", "#A9C8EC" },
            new[] { "Blush", "#F2B8C6" }, new[] { "Butter", "#F3DC8C" }, new[] { "Coral", "#F29E86" }, new[] { "Lilac", "#C4B5EC" },
        };

        public static bool IsHex(string hex) { return hex != null && Regex.IsMatch(hex, "^#[0-9A-Fa-f]{6}$"); }

        // Rim (the head's shell) and feet: Bolt's ivory unless the person picked a colour.
        public void ApplyColors(string rim, string feet)
        {
            shell.Fill = IsHex(rim) ? Shade(ColorOf(rim), 0.55, 0.14, true) : Original("#FDFCF9", "#EAE8E0", "#DCDAD1");
            shell.Stroke = new SolidColorBrush(IsHex(rim) ? Mix(ColorOf(rim), Colors.Black, 0.32) : ColorOf("#A9A79F"));
            var feetFill = IsHex(feet) ? Shade(ColorOf(feet), 0.45, 0.16, false) : Original("#FBFAF6", null, "#DAD8CF");
            var feetStroke = new SolidColorBrush(IsHex(feet) ? Mix(ColorOf(feet), Colors.Black, 0.32) : ColorOf("#A9A79F"));
            footLShape.Fill = feetFill; footRShape.Fill = feetFill;
            footLShape.Stroke = feetStroke; footRShape.Stroke = feetStroke;
        }

        static Brush Original(string top, string mid, string bottom)
        {
            var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            b.GradientStops.Add(new GradientStop(ColorOf(top), 0));
            if (mid != null) b.GradientStops.Add(new GradientStop(ColorOf(mid), 0.6));
            b.GradientStops.Add(new GradientStop(ColorOf(bottom), 1));
            return b;
        }

        // A soft top-lit gradient from one base colour, matching the ivory original.
        static Brush Shade(Color c, double light, double dark, bool hasMid)
        {
            var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            b.GradientStops.Add(new GradientStop(Mix(c, Colors.White, light), 0));
            if (hasMid) b.GradientStops.Add(new GradientStop(c, 0.6));
            b.GradientStops.Add(new GradientStop(Mix(c, Colors.Black, dark), 1));
            return b;
        }

        void OpenColors()
        {
            var dialog = new ColorsWindow(this, settings);
            colorsOpen = true;
            dialog.Closed += delegate { colorsOpen = false; };
            dialog.Show();
        }

        // -------------------------------------------------------- files ----

        void WatchFiles()
        {
            try
            {
                watcher = new FileSystemWatcher(dataDir, "*.json") { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName };
                FileSystemEventHandler changed = delegate(object s, FileSystemEventArgs e)
                {
                    if (e.Name.EndsWith("settings.json", StringComparison.OrdinalIgnoreCase)) settingsDirty = true; else dirty = true;
                };
                watcher.Changed += changed; watcher.Created += changed; watcher.Deleted += changed;
                watcher.Renamed += delegate { dirty = true; };
                watcher.EnableRaisingEvents = true;
            }
            catch { }
        }

        static Dictionary<string, object> ReadJson(string path)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var reader = new StreamReader(fs, Encoding.UTF8))
                    {
                        return new JavaScriptSerializer().DeserializeObject(reader.ReadToEnd()) as Dictionary<string, object>;
                    }
                }
                catch { System.Threading.Thread.Sleep(15); }
            }
            return null;
        }

        static string Str(Dictionary<string, object> d, string k)
        {
            object v; return d.TryGetValue(k, out v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
        }
        static double Num(Dictionary<string, object> d, string k)
        {
            object v;
            if (!d.TryGetValue(k, out v) || v == null) return 0;
            try { return Convert.ToDouble(v, CultureInfo.InvariantCulture); } catch { return 0; }
        }

        void ScanChats()
        {
            var now = EpochMs;
            var alive = new HashSet<string>();
            foreach (var file in Directory.GetFiles(chatsDir, "*.json"))
            {
                var info = new FileInfo(file);
                // Crashed chats leave files behind: clear them out after a day.
                if ((DateTime.UtcNow - info.LastWriteTimeUtc).TotalDays > 1) { try { File.Delete(file); } catch { } continue; }
                if ((DateTime.UtcNow - info.LastWriteTimeUtc).TotalSeconds > 90) continue; // No heartbeat: gone.
                var id = System.IO.Path.GetFileNameWithoutExtension(file);
                alive.Add(id);
                DateTime seen;
                if (seenWrite.TryGetValue(file, out seen) && seen == info.LastWriteTimeUtc && chats.ContainsKey(id)) continue;
                var d = ReadJson(file);
                if (d == null) continue;
                seenWrite[file] = info.LastWriteTimeUtc;
                Chat c;
                if (!chats.TryGetValue(id, out c)) { c = new Chat { Id = id, Order = nextOrder++ }; chats[id] = c; }
                Fill(c, d);
            }

            // A chat still on an older version of the mod writes state.json.
            if (File.Exists(legacyFile) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(legacyFile)).TotalMinutes < 3)
            {
                var d = ReadJson(legacyFile);
                if (d != null)
                {
                    Chat c;
                    if (!chats.TryGetValue("legacy", out c)) { c = new Chat { Id = "legacy", Order = nextOrder++, IsLegacy = true }; chats["legacy"] = c; }
                    Fill(c, d);
                    alive.Add("legacy");
                }
            }

            foreach (var gone in chats.Keys.Where(k => !alive.Contains(k)).ToList()) chats.Remove(gone);
            foreach (var c in chats.Values) if (string.IsNullOrEmpty(c.Title)) c.Title = FindTitle(c);
        }

        static void Fill(Chat c, Dictionary<string, object> d)
        {
            c.HostId = Str(d, "hostId");
            c.Folder = Str(d, "folder");
            c.Kind = Str(d, "kind");
            if (!Pictos.Moods.ContainsKey(c.Kind)) c.Kind = "idle";
            c.Tool = Str(d, "tool");
            c.Line = Str(d, "line");
            c.Updated = Num(d, "updated");
            c.Heartbeat = Num(d, "heartbeat");
            c.BusySince = Num(d, "busySince");
            c.Helpers = (int)Num(d, "helpers");
            object stats;
            if (d.TryGetValue("stats", out stats) && stats is Dictionary<string, object>)
            {
                var s = (Dictionary<string, object>)stats;
                c.TasksDone = (int)Num(s, "tasksDone"); c.Snacks = (int)Num(s, "snacks"); c.Pats = (int)Num(s, "pats");
            }
        }

        // The app keeps each chat's title in its session file, named by the host id.
        string FindTitle(Chat c)
        {
            if (string.IsNullOrEmpty(c.HostId)) return string.IsNullOrEmpty(c.Folder) ? "" : c.Folder;
            try
            {
                string file;
                if (!titleFiles.TryGetValue(c.HostId, out file))
                {
                    file = null;
                    var rootDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Claude-Data");
                    if (Directory.Exists(rootDir))
                    {
                        foreach (var account in Directory.GetDirectories(rootDir))
                        {
                            var sessions = System.IO.Path.Combine(account, "claude-code-sessions");
                            if (!Directory.Exists(sessions)) continue;
                            file = Directory.EnumerateFiles(sessions, c.HostId + ".json", SearchOption.AllDirectories).FirstOrDefault();
                            if (file != null) break;
                        }
                    }
                    titleFiles[c.HostId] = file;
                }
                if (file != null)
                {
                    var d = ReadJson(file);
                    if (d != null && Str(d, "title").Length > 0) return Str(d, "title");
                }
            }
            catch { }
            return c.Folder;
        }

        // ---------------------------------------------------------- poll ---

        void Poll()
        {
            if (Now - lastTopmost > 2 && IsVisible && !dragging && !cardPopup.IsOpen && !colorsOpen && (ContextMenu == null || !ContextMenu.IsOpen))
            {
                lastTopmost = Now;
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                // HWND_TOPMOST; SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER
                if (hwnd != IntPtr.Zero) Native.SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
            }
            if (settingsDirty)
            {
                settingsDirty = false;
                var before = settings.Number("size");
                var wasSpotify = settings.Flag("spotify");
                var wasText = settings.Flag("showText");
                var wasTucked = Tucked;
                var stamp = File.Exists(System.IO.Path.Combine(dataDir, "settings.json")) ? File.GetLastWriteTimeUtc(System.IO.Path.Combine(dataDir, "settings.json")) : DateTime.MinValue;
                if (stamp != settings.LastWrite)
                {
                    settings.Load();
                    if (Math.Abs(settings.Number("size") - before) > 0.001 || settings.Flag("spotify") != wasSpotify || settings.Flag("showText") != wasText || Tucked != wasTucked) { ApplySize(settings.Number("size"), false, false); SavePosition(); }
                    ApplyLook();
                    ApplyColors(settings.Text("rimColor"), settings.Text("feetColor"));
                }
            }
            if (dirty || (DateTime.UtcNow - lastFullScan).TotalSeconds > 5)
            {
                dirty = false;
                lastFullScan = DateTime.UtcNow;
                ScanChats();
                RefreshRollout();
            }
            UpdateMood();
            if (StripOn && Now - lastSpotifyPoll > 1.5) { lastSpotifyPoll = Now; UpdateSpotify(); }
        }

        Chat ShownChat()
        {
            Chat best = null; int bestRank = 99;
            foreach (var c in chats.Values.OrderBy(x => x.Order))
            {
                var kind = c.Kind;
                if (settings.Flag("focusMode") && Busy.Contains(kind)) kind = "idle";
                int rank = Array.IndexOf(Urgency, kind);
                if (rank < 0) rank = 50;
                // Among equals, the chat that changed last.
                if (rank < bestRank || (rank == bestRank && best != null && c.Updated > best.Updated)) { best = c; bestRank = rank; }
            }
            return best;
        }

        void UpdateMood()
        {
            var shown = ShownChat();
            string kind = "sleepy", line = "No chats open. Napping.", tool = "", title = "";
            if (shown != null)
            {
                Describe(shown, out kind, out line); tool = shown.Tool; title = ChatTitle(shown);
            }
            if (DateTime.UtcNow < pattedUntil) { kind = "petted"; line = "Here you go!"; }
            if (DateTime.UtcNow < lostUntil) { kind = "oops"; line = "I cannot find the Claude app."; }
            if (string.IsNullOrEmpty(line)) line = kind == "working" ? "Using " + Pictos.ToolWords[Pictos.ToolPicto(tool)] + "..." : DefaultLine(kind);

            shownChatId = shown == null ? "" : shown.Id;
            var picto = kind == "working" ? Pictos.ToolPicto(tool) : kind;
            if (kind != shownKind || picto != shownPicto) ChangeScreen(kind, picto);

            // Chime when a chat newly needs you.
            var urgent = new HashSet<string>(chats.Values.Where(c => c.Kind == "waiting" || c.Kind == "question").Select(c => c.Id + ":" + c.Kind));
            if (settings.Flag("chime") && urgent.Any(u => !urgentBefore.Contains(u))) Chime();
            urgentBefore = urgent;

            // Text under Pip.
            GlassKit.FillPill(bubblePill, kind, chats.Count > 1 ? title : "", line);
            bool show = line.Length > 0;
            var bv = !TextShown ? Visibility.Collapsed : (show && !rolloutCoversBubble) ? Visibility.Visible : Visibility.Hidden;
            if (bubble.Visibility != bv) bubble.Visibility = bv;
            bool calm = kind == "idle" || kind == "sleepy";
            double target = settings.Flag("fadeText") && calm && Now - since > 6 && !IsMouseOver && !cardPopup.IsOpen ? 0 : 1;
            // A real animation (the 4-a-second poll made it step); once faded out, the text row
            // folds so the Spotify pill moves up, and unfolds when the text comes back.
            if (target != fadeTarget)
            {
                fadeTarget = target;
                var fade = new DoubleAnimation(target, new Duration(TimeSpan.FromMilliseconds(target == 0 ? 600 : 200)));
                if (target == 0) fade.Completed += delegate { if (fadeTarget == 0 && TextOn && !textFaded && !textFolding) FoldText(true); };
                bubblePill.G.Root.BeginAnimation(OpacityProperty, fade);
            }
            if (!TextOn) textFaded = false;
            else if (!textFolding && textFaded && target == 1) FoldText(false);

            var tv = settings.Flag("showText") || settings.Flag("spotify") ? Visibility.Visible : Visibility.Collapsed;
            if (tuck.Visibility != tv) tuck.Visibility = tv;
            double turn = Tucked ? 180 : 0;
            if (tuckTurn.Angle != turn) { tuckTurn.Angle = turn; tuck.ToolTip = Tucked ? "Show the pills" : "Tuck the pills away"; }
            if (tuck.ToolTip == null) tuck.ToolTip = "Tuck the pills away";

            hat.Visibility = settings.Flag("seasonalHat") && DateTime.Now.Month == 12 ? Visibility.Visible : Visibility.Collapsed;
            var sv = StripOn ? Visibility.Visible : Visibility.Collapsed;
            if (strip.Visibility != sv) strip.Visibility = sv;

            bool anyBusy = chats.Values.Any(c => Busy.Contains(c.Kind) || c.Kind == "waiting" || c.Kind == "question");
            if (anyBusy) calmSince = Now;

            SyncHands();
            SyncBots();

            // Freeze: nothing to show and the setting asks for stillness.
            bool frozen = settings.Flag("freezeIdle") && chats.Count == 0 && wanderMode == 0;
            if (frozen && anim.IsEnabled) { anim.Stop(); }
            if (!frozen && !anim.IsEnabled) anim.Start();
            bool lively = anyBusy || wanderMode != 0 || transitioning || Now - hopAt < 0.6 || kind == "happy" || kind == "petted" || kind == "oops";
            var interval = TimeSpan.FromMilliseconds(lively ? 42 : 66);
            if (anim.Interval != interval) anim.Interval = interval;
        }

        void Describe(Chat c, out string kind, out string line)
        {
            kind = c.Kind; line = c.Line;
            if (string.IsNullOrEmpty(line)) line = kind == "working" ? "Using " + Pictos.ToolWords[Pictos.ToolPicto(c.Tool)] + "..." : DefaultLine(kind);
            if (settings.Flag("focusMode") && Busy.Contains(kind)) { kind = "idle"; line = "Claude is on it."; }
            if (settings.Flag("workTimer") && Busy.Contains(c.Kind) && c.BusySince > 0)
                line = line.TrimEnd('.', (char)0x2026, ' ') + " " + (char)0xB7 + " " + Elapsed(EpochMs - c.BusySince);
        }

        static string ChatTitle(Chat c)
        {
            return c.Title.Length > 0 ? c.Title : (c.IsLegacy ? "A chat (not reloaded yet)" : "Chat");
        }

        static string DefaultLine(string kind)
        {
            switch (kind)
            {
                case "thinking": return "Thinking it over...";
                case "compacting": return "Tidying up the conversation...";
                case "waiting": return "Needs your OK.";
                case "question": return "Claude has a question for you.";
                case "happy": return "Done! That went well.";
                case "oops": return "Ouch, something failed.";
                case "sleepy": return "Napping. Wake me with a task.";
                default: return "Hanging out.";
            }
        }

        static string Elapsed(double ms)
        {
            var s = (int)Math.Max(0, ms / 1000);
            if (s < 60) return s + "s";
            if (s < 3600) return (s / 60) + "m";
            return (s / 3600) + "h " + (s % 3600 / 60) + "m";
        }

        // ------------------------------------------------------- screen ----

        void ChangeScreen(string kind, string picto)
        {
            if (shownKind == "" || !settings.Flag("transitions")) { SetPicto(kind, picto); return; }
            pendingKind = kind; pendingPicto = picto;
            if (transitioning) return;
            transitioning = true;
            // A quick CRT-style switch: squeeze to a line, flash, open again.
            var squeeze = new DoubleAnimation(0.06, TimeSpan.FromMilliseconds(90)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
            squeeze.Completed += delegate
            {
                SetPicto(pendingKind, pendingPicto);
                flash.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 0, TimeSpan.FromMilliseconds(220)));
                var open = new DoubleAnimation(1, TimeSpan.FromMilliseconds(150)) { EasingFunction = new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut } };
                open.Completed += delegate
                {
                    transitioning = false;
                    if (pendingKind != shownKind || pendingPicto != shownPicto) ChangeScreen(pendingKind, pendingPicto);
                };
                pictoScale.BeginAnimation(ScaleTransform.ScaleYProperty, open);
            };
            pictoScale.BeginAnimation(ScaleTransform.ScaleYProperty, squeeze);
        }

        void SetPicto(string kind, string picto)
        {
            shownKind = kind; shownPicto = picto; since = Now;
            var m = Pictos.Moods[kind];
            screen.Fill = new SolidColorBrush(ColorOf(m[1]));
            var cc = ColorOf(m[0]);
            var glow = new RadialGradientBrush { GradientOrigin = new Point(0.5, 0.45), Center = new Point(0.5, 0.45) };
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x30, cc.R, cc.G, cc.B), 0));
            glow.GradientStops.Add(new GradientStop(Color.FromArgb(0, cc.R, cc.G, cc.B), 1));
            backlight.Fill = glow;

            var inner = Pictos.Build(picto, m[0], m[1]);
            var canvas = (Canvas)XamlReader.Parse("<Canvas xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>" + inner + "</Canvas>");
            parts = new Dictionary<string, Part>();
            foreach (var n in new[] { "A1", "A2", "A3" })
            {
                var el = canvas.FindName(n) as FrameworkElement;
                if (el == null) continue;
                var p = new Part { El = el, S = new ScaleTransform(), R = new RotateTransform(), T = new TranslateTransform() };
                var g = new TransformGroup(); g.Children.Add(p.S); g.Children.Add(p.R); g.Children.Add(p.T);
                el.RenderTransform = g;
                parts[n] = p;
            }
            pictoHost.Children.Clear();
            pictoHost.Children.Add(canvas);
        }

        Part P(string n) { Part p; return parts.TryGetValue(n, out p) ? p : new Part { El = new Canvas(), S = new ScaleTransform(), R = new RotateTransform(), T = new TranslateTransform() }; }

        // -------------------------------------------------------- hands ----

        void SyncHands()
        {
            var ordered = chats.Values.OrderBy(c => c.Order).Take(Slots.Length).ToList();
            int count = Math.Max(2, ordered.Count);
            while (hands.Count < count) hands.Add(NewHand());
            while (hands.Count > count) { handsLayer.Children.Remove(hands[hands.Count - 1].Root); hands.RemoveAt(hands.Count - 1); }
            for (int i = 0; i < hands.Count; i++)
            {
                var h = hands[i];
                var chat = i < ordered.Count ? ordered[i] : null;
                h.ChatId = chat == null ? "" : chat.Id;
                var key = chat == null ? "" : chat.Id + "|" + chat.Kind + "|" + chat.Title + "|" + chat.Line;
                if (key == h.DrawnFor) continue;
                h.DrawnFor = key;
                if (chat == null)
                {
                    var neutral = new RadialGradientBrush { GradientOrigin = new Point(0.35, 0.3) };
                    neutral.GradientStops.Add(new GradientStop(Colors.White, 0));
                    neutral.GradientStops.Add(new GradientStop(ColorOf("#DAD8CF"), 1));
                    h.Body.Fill = neutral; h.Body.Stroke = new SolidColorBrush(ColorOf("#A9A79F"));
                    h.Root.Opacity = 0.55; h.Root.ToolTip = null; h.Root.Cursor = null;
                    h.Halo.Visibility = Visibility.Collapsed;
                }
                else
                {
                    var c = ColorOf(Pictos.Moods[chat.Kind][0]);
                    var fill = new RadialGradientBrush { GradientOrigin = new Point(0.35, 0.3) };
                    fill.GradientStops.Add(new GradientStop(Mix(c, Colors.White, 0.6), 0));
                    fill.GradientStops.Add(new GradientStop(c, 1));
                    h.Body.Fill = fill;
                    h.Body.Stroke = new SolidColorBrush(Mix(c, Colors.Black, 0.3));
                    h.Halo.Fill = new SolidColorBrush(Color.FromArgb(0x55, c.R, c.G, c.B));
                    h.Halo.Visibility = chat.Kind == "waiting" || chat.Kind == "question" || chat.Kind == "oops" ? Visibility.Visible : Visibility.Collapsed;
                    h.Root.Opacity = 1;
                    h.Root.Cursor = Cursors.Hand;
                    h.Root.ToolTip = (chat.Title.Length > 0 ? chat.Title : "Chat") + "\n" + chat.Line;
                }
            }
        }

        Hand NewHand()
        {
            var h = new Hand { Root = new Canvas(), Move = new TranslateTransform(), Halo = new Ellipse(), Body = new Ellipse() };
            h.Halo.Width = 22; h.Halo.Height = 22; Canvas.SetLeft(h.Halo, -11); Canvas.SetTop(h.Halo, -11);
            h.Halo.RenderTransform = new ScaleTransform(1, 1);
            h.Halo.RenderTransformOrigin = new Point(0.5, 0.5);
            h.Body.Width = 13; h.Body.Height = 13; Canvas.SetLeft(h.Body, -6.5); Canvas.SetTop(h.Body, -6.5);
            h.Body.StrokeThickness = 1.2;
            h.Root.Children.Add(h.Halo); h.Root.Children.Add(h.Body);
            h.Root.RenderTransform = h.Move;
            h.Root.Tag = h;
            ToolTipService.SetInitialShowDelay(h.Root, 250);
            handsLayer.Children.Add(h.Root);
            return h;
        }

        void SyncBots()
        {
            int helpers = settings.Flag("helperBots") ? Math.Min(3, chats.Values.Sum(c => c.Helpers)) : 0;
            while (bots.Children.Count < helpers)
            {
                var bot = (Canvas)XamlReader.Parse(@"<Canvas xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>
  <Rectangle Canvas.Left='-9' Canvas.Top='-8' Width='18' Height='16' RadiusX='5' RadiusY='5' Fill='#F4F2EC' Stroke='#A9A79F' StrokeThickness='1'/>
  <Rectangle Canvas.Left='-6.5' Canvas.Top='-5.5' Width='13' Height='11' RadiusX='3.5' RadiusY='3.5' Fill='#2E2718'/>
  <Ellipse Canvas.Left='-4' Canvas.Top='-2' Width='3' Height='3.5' Fill='#FAC775'/>
  <Ellipse Canvas.Left='1' Canvas.Top='-2' Width='3' Height='3.5' Fill='#FAC775'/>
</Canvas>");
                bot.RenderTransform = new TranslateTransform();
                bots.Children.Add(bot);
            }
            while (bots.Children.Count > helpers) bots.Children.RemoveAt(bots.Children.Count - 1);
        }

        // -------------------------------------------------------- frame ----

        void Frame()
        {
            double t = Now, age = t - since, dt = Math.Min(0.1, t - lastFrame);
            lastFrame = t;
            var k = shownKind;

            double hy = 0, hx = 0, rot = 0;
            switch (k)
            {
                case "happy": hy = -Math.Abs(Math.Sin(t * 6)) * 5; break;
                case "petted": hy = -Math.Abs(Math.Sin(t * 7)) * 4; break;
                case "working": case "compacting": hy = Math.Sin(t * 9) * 1.2; break;
                case "oops": if (age % 2.5 < 0.5) hx = Math.Sin(t * 55) * 2.5; break;
                case "question": rot = -7 + Math.Sin(t * 1.6) * 1.5; hy = Math.Sin(t * 2) * 1.5; break;
                case "sleepy": rot = 5; hy = Math.Sin(t * 1.1) * 1.5; break;
                default: hy = Math.Sin(t * 2.2) * 2; break;
            }
            double hop = t - hopAt;
            if (hop < 0.45) hy -= Math.Sin(Math.PI * hop / 0.45) * 7;
            bool walking = wanderMode == 1 || wanderMode == 3;
            if (walking) rot = wanderDir * 3;
            headMove.X = hx; headMove.Y = hy;
            headRot.Angle += (rot - headRot.Angle) * 0.15;
            if (walking)
            {
                footL.Y = -Math.Max(0, Math.Sin(t * 10)) * 3 + hy * 0.4;
                footR.Y = -Math.Max(0, -Math.Sin(t * 10)) * 3 + hy * 0.4;
            }
            else { footL.Y = hy * 0.4; footR.Y = hy * 0.4; }

            AnimateHands(t);
            AnimateBots(t);
            AnimatePicto(t, age);
            Wander(t, dt);
        }

        void AnimateHands(double t)
        {
            var byId = chats;
            for (int i = 0; i < hands.Count; i++)
            {
                var h = hands[i];
                var slot = Slots[i];
                if (h.IsNew) { h.X = slot[0] * 0.6; h.Y = slot[1]; h.IsNew = false; }
                h.X += (slot[0] - h.X) * 0.15; h.Y += (slot[1] - h.Y) * 0.15;
                Chat chat;
                string kind = h.ChatId.Length > 0 && byId.TryGetValue(h.ChatId, out chat) ? chat.Kind : "";
                double dx = 0, dy = 0, ph = i * 0.9;
                switch (kind)
                {
                    case "working": case "compacting": dy = Math.Sin(t * 14 + ph) * 2.5; break;
                    case "thinking": dy = Math.Sin(t * 3 + ph) * 1.5; break;
                    case "waiting": case "question": dy = -3 + Math.Sin(t * 2 + ph); dx = Math.Sin(t * 7 + ph) * 2.5; break;
                    case "happy": dy = -Math.Abs(Math.Sin(t * 6 + ph)) * 4; break;
                    case "oops": dx = Math.Sin(t * 40 + ph); break;
                    case "sleepy": dy = 4 + Math.Sin(t * 1.1 + ph); break;
                    case "": dy = 3 + Math.Sin(t * 1.4 + ph) * 1.2; break;
                    default: dy = Math.Sin(t * 2.2 + ph) * 2; break;
                }
                h.Move.X = h.X + dx; h.Move.Y = h.Y + dy;
                if (h.Halo.Visibility == Visibility.Visible)
                {
                    var pulse = 0.5 + 0.5 * Math.Sin(t * 4 + ph);
                    h.Halo.Opacity = 0.35 + 0.65 * pulse;
                    var st = (ScaleTransform)h.Halo.RenderTransform; st.ScaleX = st.ScaleY = 0.8 + 0.35 * pulse;
                }
            }
        }

        void AnimateBots(double t)
        {
            double[][] spots = { new double[] { 74, -44 }, new double[] { -74, -44 }, new double[] { 70, -70 } };
            for (int i = 0; i < bots.Children.Count; i++)
            {
                var tr = (TranslateTransform)((Canvas)bots.Children[i]).RenderTransform;
                tr.X = spots[i][0]; tr.Y = spots[i][1] + Math.Sin(t * 3 + i * 1.7) * 2.5;
            }
        }

        void AnimatePicto(double t, double age)
        {
            switch (shownPicto)
            {
                case "idle":
                {
                    bool blink = t % 4.2 < 0.14;
                    double tx = Math.Sin(t * 0.45) * 2.5, ty = 0;
                    Native.POINT cur;
                    if (settings.Flag("followPointer") && Native.GetCursorPos(out cur) && IsLoaded)
                    {
                        var center = pet.PointToScreen(new Point(62, 50));
                        double dx = cur.X - center.X, dy = cur.Y - center.Y;
                        if (Math.Sqrt(dx * dx + dy * dy) < 900) { tx = Clamp(dx / 50, -3.5, 3.5); ty = Clamp(dy / 60, -2.5, 2.5); }
                    }
                    lookX += (tx - lookX) * 0.2; lookY += (ty - lookY) * 0.2;
                    foreach (var n in new[] { "A1", "A2" })
                    {
                        var p = P(n); p.S.CenterY = -4; p.S.ScaleY = blink ? 0.12 : 1; p.T.X = lookX; p.T.Y = lookY;
                    }
                    break;
                }
                case "thinking":
                {
                    int i = 0;
                    foreach (var n in new[] { "A1", "A2", "A3" })
                    {
                        var p = P(n); var v = Math.Abs(Math.Sin(t * 4 - i * 0.7));
                        p.T.Y = -v * 6; p.El.Opacity = 0.45 + 0.55 * v; i++;
                    }
                    break;
                }
                case "waiting":
                {
                    var p = P("A1"); p.R.CenterY = -10;
                    p.R.Angle = t % 2 < 0.45 ? Math.Sin(t * 35) * 7 : 0;
                    p.S.CenterY = 4; p.S.ScaleX = p.S.ScaleY = 1 + 0.04 * Math.Sin(t * 3);
                    break;
                }
                case "question":
                {
                    var p = P("A1"); p.R.CenterY = 18; p.R.Angle = Math.Sin(t * 2.6) * 10; p.T.Y = Math.Sin(t * 5.2);
                    break;
                }
                case "happy":
                {
                    var p = P("A1"); var pop = Math.Min(1, age * 3);
                    p.S.ScaleX = p.S.ScaleY = pop * (1 + 0.05 * Math.Sin(t * 4));
                    var a = P("A2"); a.S.CenterX = -25; a.S.CenterY = -20; a.S.ScaleX = a.S.ScaleY = 0.4 + 0.8 * Math.Abs(Math.Sin(t * 3));
                    var b = P("A3"); b.S.CenterX = 25; b.S.CenterY = 19; b.S.ScaleX = b.S.ScaleY = 0.4 + 0.8 * Math.Abs(Math.Sin(t * 3 + 1.3));
                    break;
                }
                case "petted":
                {
                    var beat = Math.Max(0, Math.Sin(t * 9));
                    var p = P("A1"); p.S.ScaleX = p.S.ScaleY = 1 + 0.12 * beat * beat;
                    break;
                }
                case "oops":
                {
                    bool glitch = age % 1.7 < 0.25;
                    P("A1").T.X = glitch ? random.Next(-3, 4) : 0;
                    P("A2").T.X = glitch ? random.Next(-6, 12) : Math.Sin(t * 2) * 3;
                    P("A3").T.X = glitch ? random.Next(-12, 6) : -Math.Sin(t * 2) * 3;
                    break;
                }
                case "sleepy":
                {
                    var p = P("A1"); p.S.CenterY = -2; p.S.ScaleX = p.S.ScaleY = 1 + 0.03 * Math.Sin(t * 1.1);
                    int i = 0;
                    foreach (var n in new[] { "A2", "A3" })
                    {
                        var q = P(n); var ph = (t * 0.35 + i * 0.5) % 1;
                        q.T.Y = -ph * 10; q.T.X = ph * 3; q.El.Opacity = Math.Sin(ph * Math.PI); i++;
                    }
                    break;
                }
                case "compacting":
                {
                    // Raise slowly, strike fast; the stack squashes and sparks fly on each hit.
                    var cycle = (t % 0.9) / 0.9;
                    double angle = cycle < 0.7 ? 38 * Math.Sin(cycle / 0.7 * Math.PI / 2) : 38 * Math.Pow(1 - (cycle - 0.7) / 0.3, 2);
                    var hammer = P("A1"); hammer.R.CenterX = 29; hammer.R.CenterY = -6; hammer.R.Angle = angle;
                    var hit = Math.Max(0, 1 - cycle / 0.18);
                    var stack = P("A2"); stack.S.CenterY = 21; stack.S.ScaleY = 1 - 0.14 * hit; stack.S.ScaleX = 1 + 0.05 * hit;
                    P("A3").El.Opacity = hit;
                    break;
                }
                case "terminal": P("A1").El.Opacity = t % 1 < 0.55 ? 1 : 0; break;
                case "edit":
                {
                    var p = P("A1"); p.T.X = Math.Sin(t * 4) * 6; p.T.Y = -Math.Abs(Math.Cos(t * 12)) * 1.5;
                    var q = P("A2"); q.S.CenterX = -22; q.S.ScaleX = 0.6 + 0.4 * (0.5 + 0.5 * Math.Sin(t * 4));
                    break;
                }
                case "read": P("A1").T.Y = Math.Floor((t * 1.4) % 3) * 8; break;
                case "search": { var p = P("A1"); p.T.X = Math.Cos(t * 2.4) * 4; p.T.Y = Math.Sin(t * 2.4) * 4; break; }
                case "web": P("A1").S.ScaleX = Math.Cos(t * 2.2); break;
                case "agent":
                {
                    var v = 0.5 + 0.5 * Math.Sin(t * 3);
                    P("A1").El.Opacity = 0.45 + 0.55 * v; P("A2").El.Opacity = 1 - 0.55 * v;
                    P("A1").T.Y = -2 * v; P("A2").T.Y = -2 * (1 - v);
                    break;
                }
                case "code": P("A1").El.Opacity = 0.35 + 0.65 * Math.Abs(Math.Sin(t * 3)); break;
                case "gear": P("A1").R.Angle = (t * 70) % 360; break;
            }
        }

        static double Clamp(double v, double lo, double hi) { return Math.Max(lo, Math.Min(hi, v)); }

        // ------------------------------------------------------- wander ----

        void Wander(double t, double dt)
        {
            if (dragging) return;
            bool enabled = settings.Flag("wander");
            bool calm = Now - calmSince > 60 && chats.Values.All(c => !Busy.Contains(c.Kind) && c.Kind != "waiting" && c.Kind != "question");
            if (wanderMode == 0)
            {
                if (enabled && calm && !IsMouseOver) { homeLeft = Left; homeTop = Top; wanderMode = 1; wanderUntil = t + 6 + random.NextDouble() * 8; }
                return;
            }
            if (!enabled || !calm || IsMouseOver && wanderMode != 3) { wanderMode = 3; }
            if (wanderMode == 3)
            {
                double dx = homeLeft - Left;
                wanderDir = Math.Sign(dx) == 0 ? 1 : Math.Sign(dx);
                if (Math.Abs(dx) < 4) { Left = homeLeft; Top = homeTop; wanderMode = 0; return; }
                Left += wanderDir * Math.Min(Math.Abs(dx), 180 * dt);
                return;
            }
            if (t > wanderUntil)
            {
                if (wanderMode == 1) { wanderMode = 2; wanderUntil = t + 2 + random.NextDouble() * 4; }
                else { wanderMode = 1; wanderUntil = t + 6 + random.NextDouble() * 8; if (random.NextDouble() < 0.4) wanderDir = -wanderDir; }
            }
            if (wanderMode != 1) return;
            var area = WorkAreaHere();
            var next = Left + wanderDir * 35 * dt;
            if (next < area.Left || next + Width > area.Right) { wanderDir = -wanderDir; return; }
            Left = next;
        }

        Rect WorkAreaHere()
        {
            var info = new Native.MONITORINFO { Size = Marshal.SizeOf(typeof(Native.MONITORINFO)) };
            var p = new Native.POINT { X = (int)(Left + Width / 2), Y = (int)(Top + Height / 2) };
            var m = Native.MonitorFromPoint(p, 2);
            if (m != IntPtr.Zero && Native.GetMonitorInfo(m, ref info))
            {
                var source = PresentationSource.FromVisual(this);
                var tl = new Point(info.Work.Left, info.Work.Top); var br = new Point(info.Work.Right, info.Work.Bottom);
                if (source != null && source.CompositionTarget != null)
                {
                    tl = source.CompositionTarget.TransformFromDevice.Transform(tl);
                    br = source.CompositionTarget.TransformFromDevice.Transform(br);
                }
                return new Rect(tl, br);
            }
            return SystemParameters.WorkArea;
        }

        // ------------------------------------------------------- chime -----

        static byte[] chimeWav;
        static void Chime()
        {
            try
            {
                if (chimeWav == null) chimeWav = MakeChime();
                new SoundPlayer(new MemoryStream(chimeWav)).Play();
            }
            catch { }
        }

        // Two soft sine notes, made on the fly so Pip ships no sound files.
        static byte[] MakeChime()
        {
            const int rate = 22050;
            var samples = new List<short>();
            foreach (var note in new[] { new double[] { 880, 0.16 }, new double[] { 1318.5, 0.32 } })
            {
                int n = (int)(rate * note[1]);
                for (int i = 0; i < n; i++)
                {
                    double tt = (double)i / rate;
                    double env = Math.Min(1, tt / 0.01) * Math.Exp(-tt * 9);
                    samples.Add((short)(Math.Sin(2 * Math.PI * note[0] * tt) * env * 0.22 * short.MaxValue));
                }
            }
            var ms = new MemoryStream();
            var w = new BinaryWriter(ms);
            int bytes = samples.Count * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            foreach (var s in samples) w.Write(s);
            return ms.ToArray();
        }

        // ------------------------------------------------------- mouse -----

        void WireMouse()
        {
            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                if (IsInStrip(e.OriginalSource as DependencyObject)) return;
                CloseRollout();
                hoverTimer.Stop();
                dragHand = HandFrom(e.OriginalSource as DependencyObject);
                dragging = true; dragMoved = false;
                dragFrom = CursorDip(); dragLeft = Left; dragTop = Top;
                CaptureMouse();
                e.Handled = true;
            };
            MouseMove += delegate
            {
                if (!dragging) return;
                var c = CursorDip();
                double dx = c.X - dragFrom.X, dy = c.Y - dragFrom.Y;
                if (!dragMoved && Math.Abs(dx) + Math.Abs(dy) < 3) return;
                dragMoved = true;
                Left = dragLeft + dx; Top = dragTop + dy;
            };
            MouseLeftButtonUp += delegate
            {
                if (!dragging) return;
                dragging = false;
                ReleaseMouseCapture();
                if (dragMoved) { SavePosition(); if (wanderMode != 0) { homeLeft = Left; homeTop = Top; } return; }
                Chat target = null;
                if (dragHand != null && dragHand.ChatId.Length > 0) chats.TryGetValue(dragHand.ChatId, out target);
                if (target == null && shownChatId.Length > 0) chats.TryGetValue(shownChatId, out target);
                OpenChat(target);
            };
            LostMouseCapture += delegate
            {
                if (!dragging) return;
                dragging = false;
                if (dragMoved) SavePosition();
            };
            MouseEnter += delegate
            {
                if (settings.Flag("followPointer") && Now - hopAt > 1.2) hopAt = Now;
                if (settings.Flag("hoverCard")) hoverTimer.Start();
            };
            // The Spotify strip is for music: no chat list over it.
            strip.MouseEnter += delegate { hoverTimer.Stop(); CloseRollout(); };
            tuck.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { e.Handled = true; ToggleTuck(); };
            tuck.MouseEnter += delegate { tuck.Opacity = 1; };
            tuck.MouseLeave += delegate { tuck.Opacity = 0.7; };
            strip.MouseLeave += delegate { if (IsMouseOver && settings.Flag("hoverCard")) { hoverTimer.Stop(); hoverTimer.Start(); } };
            MouseLeave += delegate
            {
                hoverTimer.Stop();
                CloseRolloutSoon();
            };
            PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
                ApplySize(Size * (e.Delta > 0 ? 1.1 : 1 / 1.1), true, false);
                e.Handled = true;
            };
        }

        static Hand HandFrom(DependencyObject d)
        {
            while (d != null)
            {
                var fe = d as FrameworkElement;
                if (fe != null && fe.Tag is Hand) return (Hand)fe.Tag;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        bool IsInStrip(DependencyObject d)
        {
            while (d != null)
            {
                if (d == strip) return true;
                d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            }
            return false;
        }

        // Opens the chat in the Claude app, then brings the app forward.
        void OpenChat(Chat chat)
        {
            pattedUntil = DateTime.UtcNow.AddSeconds(1.5);
            try
            {
                if (chat != null && chat.HostId.Length > 0)
                {
                    Process.Start(new ProcessStartInfo("claude://claude.ai/epitaxy/" + chat.HostId) { UseShellExecute = true });
                }
            }
            catch { }
            if (!RaiseApp()) { pattedUntil = DateTime.MinValue; lostUntil = DateTime.UtcNow.AddSeconds(4); }
        }

        static bool RaiseApp()
        {
            var app = Process.GetProcessesByName("claude").FirstOrDefault(p =>
            {
                try { return p.MainWindowHandle != IntPtr.Zero && p.MainModule.FileName.IndexOf("\\WindowsApps\\Claude_", StringComparison.OrdinalIgnoreCase) >= 0; }
                catch { return false; }
            });
            if (app == null) return false;
            if (Native.IsIconic(app.MainWindowHandle)) Native.ShowWindowAsync(app.MainWindowHandle, 9);
            Native.SetForegroundWindow(app.MainWindowHandle);
            return true;
        }

        // --------------------------------------------------------- card ----

        void BuildCard()
        {
            rolloutStack = new StackPanel();
            rolloutZoom = new ScaleTransform(1, 1);
            // Alpha 1, not transparent: the gaps between pills still count as hovering them.
            card = new Border { Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)), Child = rolloutStack, LayoutTransform = rolloutZoom, Width = 206 };
            cardPopup = new Popup { Child = card, AllowsTransparency = true, Placement = PlacementMode.Relative, PlacementTarget = this, StaysOpen = true };
            card.MouseLeave += delegate { CloseRolloutSoon(); };
            hoverTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            hoverTimer.Tick += delegate
            {
                hoverTimer.Stop();
                if (dragging || !IsMouseOver || strip.IsMouseOver || tuck.IsMouseOver || Tucked || !settings.Flag("hoverCard")) return;
                OpenRollout();
            };
        }

        List<Chat> RolloutChats()
        {
            var list = chats.Values.OrderBy(c => c.Order).ToList();
            Chat shown;
            if (shownChatId.Length > 0 && chats.TryGetValue(shownChatId, out shown)) { list.Remove(shown); list.Insert(0, shown); }
            return list;
        }

        void FillChatPill(Pill p, Chat c)
        {
            string kind, line;
            Describe(c, out kind, out line);
            GlassKit.FillPill(p, kind, ChatTitle(c), line);
        }

        System.Windows.Point CursorDip()
        {
            Native.POINT p;
            Native.GetCursorPos(out p);
            var pt = new System.Windows.Point(p.X, p.Y);
            var src = PresentationSource.FromVisual(this);
            return src != null ? src.CompositionTarget.TransformFromDevice.Transform(pt) : pt;
        }

        double WorkBottom()
        {
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                var wa = System.Windows.Forms.Screen.FromHandle(hwnd).WorkingArea;
                var src = PresentationSource.FromVisual(this);
                if (src != null) return src.CompositionTarget.TransformFromDevice.Transform(new System.Windows.Point(0, wa.Bottom)).Y;
            }
            catch { }
            return SystemParameters.WorkArea.Bottom;
        }

        // The pills unpack from the text pill (or from under the feet) downwards, one per chat,
        // or above Pip's head when the screen ends below him.
        void OpenRollout()
        {
            var list = RolloutChats();
            bool fromText = TextShown && bubble.Visibility == Visibility.Visible;
            if (fromText && list.Count < 2) return; // the text pill already says it all
            rolloutVersion++;

            rolloutStack.Children.Clear();
            rolloutPills = new List<Pill>();
            var items = new List<FrameworkElement>();
            if (list.Count == 0)
            {
                var none = GlassKit.MakePill();
                GlassKit.FillPill(none, "sleepy", "", "No chats open.");
                items.Add(none.G.Root);
            }
            foreach (var c in list)
            {
                var chat = c;
                var p = GlassKit.MakePill();
                p.ChatId = c.Id;
                FillChatPill(p, c);
                p.G.Root.Cursor = Cursors.Hand;
                p.G.Root.MouseLeftButtonUp += delegate { CloseRollout(); OpenChat(chat); };
                rolloutPills.Add(p);
                items.Add(p.G.Root);
            }
            foreach (var it in items) { it.Margin = new Thickness(0, 0, 0, 6); rolloutStack.Children.Add(it); }

            double s = Size;
            rolloutZoom.ScaleX = s; rolloutZoom.ScaleY = s;
            card.BeginAnimation(OpacityProperty, null); card.Opacity = 1;
            card.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            double h = card.DesiredSize.Height;
            double anchor = PetH * s;
            // Downwards the window grows so the Spotify pill sits below the pills: that must fit too.
            double rowNeed = Math.Max(0, h / s - (TextShown ? TextH : 0));
            double below = Top + anchor + Math.Max(h, TextShown ? TextH * s : 0) + (StripOn ? StripH * s : 0);
            rolloutDown = below <= WorkBottom() + 1;
            if (!rolloutDown)
            {
                // Above the head: the shown chat sits nearest Pip, at the bottom.
                items.Reverse();
                rolloutStack.Children.Clear();
                foreach (var it in items) rolloutStack.Children.Add(it);
                card.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            }
            cardPopup.HorizontalOffset = (Width - 206 * s) / 2;
            cardPopup.VerticalOffset = rolloutDown ? anchor : -h + 6 * s;

            // Roll out: every pill starts behind the one nearest Pip and slides to its place.
            double y = 0; var tops = new List<double>();
            foreach (var it in items) { tops.Add(y); y += it.DesiredSize.Height; }
            int n = items.Count;
            bool seamless = fromText && rolloutDown;
            // Above the head: the text pill first slides up behind Pip (no copy left below), and
            // the Spotify pill moves up into its place; then the pills roll out.
            double delay = 0;
            if (fromText && !rolloutDown)
            {
                rolloutTextUp = true;
                delay = 150;
                var dur = new Duration(TimeSpan.FromMilliseconds(180));
                var ttr = new TranslateTransform();
                bubble.RenderTransform = ttr;
                ttr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -36, dur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
                bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(0, dur));
                if (StripOn)
                {
                    var str = new TranslateTransform();
                    strip.RenderTransform = str;
                    str.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -TextH, new Duration(TimeSpan.FromMilliseconds(240))) { BeginTime = TimeSpan.FromMilliseconds(60), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
                }
            }
            for (int i = 0; i < n; i++)
            {
                var it = items[i];
                int step = rolloutDown ? i : n - 1 - i;
                Panel.SetZIndex(it, n - step);
                bool first = step == 0;
                double from = rolloutDown ? -tops[i] : tops[n - 1] - tops[i];
                if (first) from = seamless ? 0 : (rolloutDown ? -8 : 8);
                var tr = new TranslateTransform(0, from);
                it.RenderTransform = tr;
                var begin = TimeSpan.FromMilliseconds(delay + 35 * step);
                tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from, 0, new Duration(TimeSpan.FromMilliseconds(220))) { BeginTime = begin, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                if (!(first && seamless))
                {
                    it.Opacity = 0;
                    it.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(160))) { BeginTime = begin });
                }
            }
            if (seamless) { rolloutCoversBubble = true; bubble.Visibility = Visibility.Hidden; }
            if (rolloutDown && StripOn && rowNeed > 0)
            {
                rowExtra = rowNeed;
                ApplySize(Size, false, false);
                var tr = new TranslateTransform(0, -rowNeed);
                strip.RenderTransform = tr;
                tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-rowNeed, 0, new Duration(TimeSpan.FromMilliseconds(220))) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
            }
            cardPopup.IsOpen = true;
        }

        void RefreshRollout()
        {
            if (!cardPopup.IsOpen) return;
            var ids = new HashSet<string>(chats.Keys);
            if (rolloutPills.Count != ids.Count || rolloutPills.Any(p => !ids.Contains(p.ChatId))) { CloseRollout(); return; }
            foreach (var p in rolloutPills) FillChatPill(p, chats[p.ChatId]);
        }

        void CloseRollout()
        {
            if (rolloutCoversBubble) { rolloutCoversBubble = false; if (TextShown) bubble.Visibility = Visibility.Visible; }
            if (rolloutTextUp)
            {
                // The text pill comes back down from behind Pip, the Spotify pill makes room.
                rolloutTextUp = false;
                var bdur = new Duration(TimeSpan.FromMilliseconds(220));
                var btr = new TranslateTransform(0, -36);
                bubble.RenderTransform = btr;
                btr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-36, 0, bdur) { BeginTime = TimeSpan.FromMilliseconds(80), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                bubble.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, bdur) { FillBehavior = FillBehavior.Stop });
                if (StripOn)
                {
                    var str = new TranslateTransform(0, -TextH);
                    strip.RenderTransform = str;
                    str.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-TextH, 0, bdur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
                }
            }
            if (!cardPopup.IsOpen) return;
            int v = ++rolloutVersion;
            var dur = new Duration(TimeSpan.FromMilliseconds(150));
            var extra = rowExtra;
            if (extra > 0 && StripOn)
            {
                // The Spotify pill slides back up while the chat pills fade.
                var tr = new TranslateTransform();
                strip.RenderTransform = tr;
                tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -extra, dur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
            }
            var fade = new DoubleAnimation(0, dur);
            fade.Completed += delegate
            {
                if (v != rolloutVersion) return;
                cardPopup.IsOpen = false;
                card.BeginAnimation(OpacityProperty, null); card.Opacity = 1;
                if (rowExtra > 0)
                {
                    rowExtra = 0;
                    strip.RenderTransform = Transform.Identity;
                    ApplySize(Size, false, false);
                }
            };
            card.BeginAnimation(OpacityProperty, fade);
        }

        void CloseRolloutSoon()
        {
            var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            t.Tick += delegate
            {
                t.Stop();
                if ((!IsMouseOver || strip.IsMouseOver) && !card.IsMouseOver) CloseRollout();
            };
            t.Start();
        }

        void FoldText(bool fold)
        {
            var dur = new Duration(TimeSpan.FromMilliseconds(220));
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
            if (fold)
            {
                if (!StripOn) { textFaded = true; ApplySize(Size, false, false); return; }
                textFolding = true;
                var tr = new TranslateTransform();
                strip.RenderTransform = tr;
                var up = new DoubleAnimation(0, -TextH, dur) { EasingFunction = ease };
                up.Completed += delegate
                {
                    textFolding = false;
                    textFaded = true;
                    strip.RenderTransform = Transform.Identity;
                    ApplySize(Size, false, false);
                    UpdateMood();
                };
                tr.BeginAnimation(TranslateTransform.YProperty, up);
            }
            else
            {
                textFaded = false;
                ApplySize(Size, false, false);
                if (!StripOn) return;
                var tr = new TranslateTransform(0, -TextH);
                strip.RenderTransform = tr;
                tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-TextH, 0, dur) { EasingFunction = ease });
            }
        }

        // --------------------------------------------------------- tuck ----

        void ToggleTuck()
        {
            hoverTimer.Stop();
            CloseRollout();
            var shown = new List<FrameworkElement>();
            if (bubble.Visibility == Visibility.Visible) shown.Add(bubble);
            if (strip.Visibility == Visibility.Visible) shown.Add(strip);
            if (Tucked) { FinishTuck(false); return; }
            if (shown.Count == 0) { FinishTuck(true); return; }
            // Slide the pills up under Pip, then shrink the window.
            var dur = new Duration(TimeSpan.FromMilliseconds(170));
            for (int i = 0; i < shown.Count; i++)
            {
                var el = shown[i];
                var tr = new TranslateTransform();
                el.RenderTransform = tr;
                tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, -14, dur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
                var fade = new DoubleAnimation(0, dur);
                if (i == shown.Count - 1) fade.Completed += delegate { FinishTuck(true); };
                el.BeginAnimation(OpacityProperty, fade);
            }
        }

        void FinishTuck(bool tuckAway)
        {
            settings.Set("pillsTucked", tuckAway);
            textFaded = false;
            foreach (var el in new FrameworkElement[] { bubble, strip }) { el.BeginAnimation(OpacityProperty, null); el.RenderTransform = Transform.Identity; }
            ApplySize(Size, false, false);
            SavePosition();
            lastSpotifyPoll = -10;
            UpdateMood();
            if (tuckAway) return;
            // Bring them back: drop down from under Pip.
            var dur = new Duration(TimeSpan.FromMilliseconds(200));
            foreach (var el in new FrameworkElement[] { bubble, strip })
            {
                if (el.Visibility != Visibility.Visible) continue;
                var tr = new TranslateTransform(0, -14);
                el.RenderTransform = tr;
                tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-14, 0, dur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
                el.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur) { FillBehavior = FillBehavior.Stop });
            }
        }

        // ------------------------------------------------------ spotify ----

        void WireSpotify(TextBlock prev, TextBlock next)
        {
            prev.MouseLeftButtonUp += delegate { Spotify.Command(12, 0xB1); lastSpotifyPoll = -10; };
            next.MouseLeftButtonUp += delegate { Spotify.Command(11, 0xB0); lastSpotifyPoll = -10; };
            playGlyph.MouseLeftButtonUp += delegate { Spotify.Command(14, 0xB3); lastSpotifyPoll = Now - 1.2; };
            volTrack.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                volDragging = true; volTrack.CaptureMouse(); SetVolumeFrom(e.GetPosition(volTrack).X); e.Handled = true;
            };
            volTrack.MouseMove += delegate(object s, MouseEventArgs e) { if (volDragging) SetVolumeFrom(e.GetPosition(volTrack).X); };
            volTrack.MouseLeftButtonUp += delegate { volDragging = false; volTrack.ReleaseMouseCapture(); };
        }

        void SetVolumeFrom(double x)
        {
            var level = Clamp(x / volTrack.ActualWidth, 0, 1);
            ShowVolume(level);
            Spotify.SetVolume(level);
        }

        void ShowVolume(double level)
        {
            var w = volTrack.ActualWidth > 0 ? volTrack.ActualWidth : 86;
            volFill.Width = Math.Max(0, w * level);
            volThumb.Margin = new Thickness(Math.Max(0, w * level - 5), 0, 0, 0);
        }

        void UpdateSpotify()
        {
            bool playing, running;
            var song = Spotify.NowPlaying(out playing, out running);
            songText.Text = running ? song : "Spotify isn't open";
            playGlyph.Text = playing ? "\uE769" : "\uE768";
            if (!volDragging && running)
            {
                var v = Spotify.GetVolume();
                if (v >= 0) ShowVolume(v);
            }
        }

        // -------------------------------------------------------- menu -----

        void BuildMenu()
        {
            var menu = new ContextMenu();

            var size = new MenuItem { Header = "Size" };
            foreach (var pair in new[] { new object[] { "Small", 0.75 }, new object[] { "Medium", 1.0 }, new object[] { "Large", 1.35 }, new object[] { "Huge", 1.75 } })
            {
                var value = (double)pair[1];
                var item = new MenuItem { Header = pair[0], IsCheckable = true, Tag = value };
                item.Click += delegate { ApplySize(value, true, false); };
                size.Items.Add(item);
            }
            size.Items.Add(new MenuItem { Header = "Tip: Ctrl + scroll on Pip", IsEnabled = false });

            var look = new MenuItem { Header = "Look" };
            foreach (var pair in new[] { new[] { "Glass", "glass" }, new[] { "Pixel", "pixel" } })
            {
                var value = pair[1];
                var item = new MenuItem { Header = pair[0], IsCheckable = true, Tag = value };
                item.Click += delegate { settings.Set("look", value); ApplyLook(); };
                look.Items.Add(item);
            }

            var show = new MenuItem { Header = "Show" };
            AddToggle(show, "showText", "Text under Pip");
            AddToggle(show, "fadeText", "Fade the text when idle");
            AddToggle(show, "workTimer", "Work timer");
            AddToggle(show, "hoverCard", "Chat pills on hover");
            AddToggle(show, "helperBots", "Mini-bots for helpers");
            AddToggle(show, "seasonalHat", "Seasonal hat");
            AddToggle(show, "spotify", "Spotify controls");

            var behave = new MenuItem { Header = "Behaviour" };
            AddToggle(behave, "followPointer", "Eyes follow the pointer, hop on hover");
            AddToggle(behave, "transitions", "Smooth screen changes");
            AddToggle(behave, "focusMode", "Focus mode: only what needs you");
            AddToggle(behave, "chime", "Chime when Claude needs you");
            AddToggle(behave, "freezeIdle", "Freeze when no chats are open");
            AddToggle(behave, "wander", "Wander around (easter egg)");

            var colors = new MenuItem { Header = "Colours..." };
            colors.Click += delegate { OpenColors(); };

            var hide = new MenuItem { Header = "Hide for 30 minutes" };
            hide.Click += delegate
            {
                Hide();
                var back = new DispatcherTimer { Interval = TimeSpan.FromMinutes(30) };
                back.Tick += delegate { back.Stop(); Show(); };
                back.Start();
            };
            var quit = new MenuItem { Header = "Close Pip" };
            quit.Click += delegate { Close(); };

            menu.Items.Add(size); menu.Items.Add(look); menu.Items.Add(colors); menu.Items.Add(show); menu.Items.Add(behave);
            menu.Items.Add(new Separator()); menu.Items.Add(hide); menu.Items.Add(quit);
            menu.Opened += delegate
            {
                foreach (MenuItem item in size.Items) if (item.Tag is double) item.IsChecked = Math.Abs((double)item.Tag - Size) < 0.01;
                foreach (MenuItem item in look.Items) item.IsChecked = (string)item.Tag == settings.Text("look");
                foreach (var group in new[] { show, behave })
                    foreach (MenuItem item in group.Items) item.IsChecked = settings.Flag((string)item.Tag);
            };
            ContextMenu = menu;
        }

        void AddToggle(MenuItem parent, string key, string label)
        {
            var item = new MenuItem { Header = label, IsCheckable = true, Tag = key };
            item.Click += delegate
            {
                settings.Set(key, item.IsChecked);
                if (key == "spotify" || key == "showText") { ApplySize(Size, true, false); lastSpotifyPoll = -10; }
                if (key == "freezeIdle" && !item.IsChecked && !anim.IsEnabled) anim.Start();
                UpdateMood();
            };
            parent.Items.Add(item);
        }
    }

    // Rim and feet colours: presets, HEX, the Windows colour picker, live preview.
    public class ColorsWindow : Window
    {
        readonly PipWindow pip;
        readonly Settings settings;
        readonly string savedRim, savedFeet;
        string rim, feet;
        bool done;
        readonly Dictionary<string, TextBox> hexBoxes = new Dictionary<string, TextBox>();
        readonly Dictionary<string, Border> previews = new Dictionary<string, Border>();

        public ColorsWindow(PipWindow pip, Settings settings)
        {
            this.pip = pip; this.settings = settings;
            savedRim = rim = settings.Text("rimColor");
            savedFeet = feet = settings.Text("feetColor");
            Title = "Pip's colours";
            Width = 392; SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize; WindowStyle = WindowStyle.ToolWindow; Topmost = true;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(0xFA, 0xF9, 0xF6));

            var stack = new StackPanel { Margin = new Thickness(16, 12, 16, 14) };
            stack.Children.Add(Section("rim", "Rim"));
            stack.Children.Add(Section("feet", "Feet"));

            var buttons = new DockPanel { Margin = new Thickness(0, 14, 0, 0), LastChildFill = false };
            var reset = MakeButton("Reset to Bolt");
            reset.Click += delegate { rim = ""; feet = ""; Refresh(); };
            DockPanel.SetDock(reset, Dock.Left);
            var ok = MakeButton("Done"); ok.IsDefault = true;
            ok.Click += delegate { done = true; settings.Set("rimColor", rim); settings.Set("feetColor", feet); Close(); };
            var cancel = MakeButton("Cancel"); cancel.IsCancel = true;
            cancel.Click += delegate { Close(); };
            DockPanel.SetDock(ok, Dock.Right); DockPanel.SetDock(cancel, Dock.Right);
            cancel.Margin = new Thickness(0, 0, 8, 0);
            buttons.Children.Add(reset); buttons.Children.Add(ok); buttons.Children.Add(cancel);
            stack.Children.Add(buttons);
            Content = stack;

            // Closing without Done puts the saved colours back.
            Closed += delegate { if (!done) pip.ApplyColors(savedRim, savedFeet); };
            Refresh();
        }

        static Button MakeButton(string text)
        {
            return new Button { Content = text, Padding = new Thickness(12, 4, 12, 4), MinWidth = 70 };
        }

        UIElement Section(string key, string label)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 4, 0, 8) };
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var preview = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), Margin = new Thickness(0, 0, 8, 0) };
            previews[key] = preview;
            head.Children.Add(preview);
            head.Children.Add(new TextBlock { Text = label, FontFamily = new FontFamily("Segoe UI"), FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            panel.Children.Add(head);

            var swatches = new WrapPanel();
            foreach (var preset in PipWindow.ColorPresets)
            {
                var hex = preset[1];
                var swatch = new Button
                {
                    Width = 34, Height = 26, Margin = new Thickness(0, 0, 6, 6), ToolTip = preset[0], Cursor = Cursors.Hand,
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex.Length > 0 ? hex : "#EAE8E0")),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0, 0, 0)),
                };
                swatch.Click += delegate { Set(key, hex); };
                swatches.Children.Add(swatch);
            }
            panel.Children.Add(swatches);

            var row = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
            row.Children.Add(new TextBlock { Text = "HEX", FontFamily = new FontFamily("Segoe UI"), FontSize = 12, Foreground = Brushes.Gray, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            var pick = MakeButton("Pick...");
            DockPanel.SetDock(pick, Dock.Right);
            pick.Click += delegate { PickNative(key); };
            row.Children.Add(pick);
            var box = new TextBox { FontFamily = new FontFamily("Consolas"), FontSize = 13, Padding = new Thickness(4, 2, 4, 2), Margin = new Thickness(0, 0, 8, 0), MaxLength = 7 };
            box.TextChanged += delegate
            {
                var text = box.Text.Trim();
                if (!text.StartsWith("#")) text = "#" + text;
                if (PipWindow.IsHex(text) && !string.Equals(text, Get(key), StringComparison.OrdinalIgnoreCase)) { SetValue(key, text.ToUpperInvariant()); Preview(); }
            };
            hexBoxes[key] = box;
            row.Children.Add(box);
            panel.Children.Add(row);
            return panel;
        }

        string Get(string key) { return key == "rim" ? rim : feet; }
        void SetValue(string key, string hex) { if (key == "rim") rim = hex; else feet = hex; }
        void Set(string key, string hex) { SetValue(key, hex); Refresh(); }

        void Preview() { pip.ApplyColors(rim, feet); UpdateSwatches(); }

        void Refresh()
        {
            foreach (var key in new[] { "rim", "feet" })
            {
                var value = Get(key);
                hexBoxes[key].Text = value.Length > 0 ? value : "#EAE8E0";
            }
            Preview();
        }

        void UpdateSwatches()
        {
            foreach (var key in new[] { "rim", "feet" })
            {
                var value = Get(key);
                previews[key].Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value.Length > 0 ? value : "#EAE8E0"));
            }
        }

        // The Windows colour picker, with the presets as its custom colours.
        void PickNative(string key)
        {
            using (var dialog = new System.Windows.Forms.ColorDialog { FullOpen = true, AnyColor = true })
            {
                var current = Get(key).Length > 0 ? Get(key) : "#EAE8E0";
                var c = (Color)ColorConverter.ConvertFromString(current);
                dialog.Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B);
                dialog.CustomColors = PipWindow.ColorPresets.Where(p => p[1].Length > 0).Select(p =>
                {
                    var pc = (Color)ColorConverter.ConvertFromString(p[1]);
                    return pc.R | (pc.G << 8) | (pc.B << 16);
                }).ToArray();
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    Set(key, "#" + dialog.Color.R.ToString("X2") + dialog.Color.G.ToString("X2") + dialog.Color.B.ToString("X2"));
                }
            }
        }
    }
}

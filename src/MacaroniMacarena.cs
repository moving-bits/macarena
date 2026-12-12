// Macaroni Macarena – Windows screensaver
// Dancing macaroni, in sync with a Macarena music file of your choice.
// Build: build.ps1 (uses the C# compiler of .NET Framework 4.x that ships with Windows)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MacaroniMacarena
{
    // ------------------------------------------------------------------
    // Entry point / command line
    // ------------------------------------------------------------------
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        static bool exiting;

        [STAThread]
        static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Windows passes: /s  |  /p <hwnd> or /p:<hwnd>  |  /c or /c:<hwnd>  |  (nothing = settings)
            // Own addition: /w = window/calibration mode
            string mode = "/c";
            IntPtr previewParent = IntPtr.Zero;
            if (args.Length > 0)
            {
                string a = args[0].Trim().ToLowerInvariant();
                mode = a.Length >= 2 ? a.Substring(0, 2) : a;
                if (mode == "/p")
                {
                    string h = a.Length > 3 ? a.Substring(3) : (args.Length > 1 ? args[1] : "");
                    long v;
                    if (long.TryParse(h.Trim(), out v)) previewParent = new IntPtr(v);
                }
            }

            Settings settings = Settings.Load();
            switch (mode)
            {
                case "/s":
                    RunFullScreen(settings);
                    break;
                case "/w":
                    using (BeatClock clock = new BeatClock(settings, true))
                        Application.Run(new SaverForm(settings, clock, SaverMode.Window, Rectangle.Empty, IntPtr.Zero));
                    break;
                case "/x": // Dev helper: contact sheet of all 16 steps as PNG
                    RenderSheet(args.Length > 1 ? args[1] : "sheet.png", args.Length > 2 ? args[2] : "0", args.Length > 3 ? args[3] : "7");
                    break;
                case "/p":
                    if (previewParent != IntPtr.Zero)
                        using (BeatClock clock = new BeatClock(settings, false))
                            Application.Run(new SaverForm(settings, clock, SaverMode.Preview, Rectangle.Empty, previewParent));
                    break;
                default:
                    Application.Run(new ConfigForm(settings));
                    break;
            }
        }

        static void RunFullScreen(Settings settings)
        {
            using (BeatClock clock = new BeatClock(settings, true))
            {
                foreach (Screen sc in Screen.AllScreens)
                {
                    SaverForm f = new SaverForm(settings, clock, SaverMode.FullScreen, sc.Bounds, IntPtr.Zero);
                    f.Show();
                }
                Application.Run();
            }
        }

        static void RenderSheet(string path, string phaseArg, string countArg)
        {
            double phase;
            double.TryParse(phaseArg, NumberStyles.Float, CultureInfo.InvariantCulture, out phase);
            int count;
            if (!int.TryParse(countArg, out count)) count = 7;
            const int cw = 480, ch = 270;
            Scene scene = new Scene(count, 7);
            using (Bitmap bmp = new Bitmap(cw * 4, ch * 4))
            using (Graphics g = Graphics.FromImage(bmp))
            using (Font f = new Font("Segoe UI", 14f, FontStyle.Bold))
            {
                for (int i = 0; i < 16; i++)
                {
                    GraphicsState st = g.Save();
                    g.TranslateTransform((i % 4) * cw, (i / 4) * ch);
                    g.SetClip(new Rectangle(0, 0, cw, ch));
                    double beat = 16 + i + phase;
                    scene.Render(g, cw, ch, beat * 60000 / 103.0, beat, true);
                    g.DrawString((i + 1).ToString(), f, Brushes.White, 6, 6);
                    g.Restore(st);
                }
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }

        public static void Quit()
        {
            if (exiting) return;
            exiting = true;
            Application.Exit();
        }
    }

    // ------------------------------------------------------------------
    // Settings (registry: HKCU\Software\MacaroniMacarenaSaver)
    // ------------------------------------------------------------------
    class Settings
    {
        const string KeyPath = @"Software\MacaroniMacarenaSaver";

        public string MusicPath = "";
        public double Bpm = 103.0;      // Macarena tempo (Bayside Boys Mix approx. 103 BPM)
        public int OffsetMs = 0;        // time from the start of the song to the first dance step
        public int Volume = 800;        // 0..1000
        public int Dancers = 7;         // 1..12
        public bool ShowText = true;
        public bool CalibrationKnown;   // Bpm/Offset come from a .cfg or a calibration

        // Take tempo/offset from <musicfile>.cfg, if present
        public bool ApplyCalibrationFile()
        {
            CalibrationResult r;
            CalibrationKnown = CalibrationFile.TryLoad(MusicPath, out r);
            if (CalibrationKnown) { Bpm = r.Bpm; OffsetMs = r.OffsetMs; }
            return CalibrationKnown;
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(KeyPath))
                {
                    if (k != null)
                    {
                        s.MusicPath = (k.GetValue("MusicPath") as string) ?? "";
                        double bpm;
                        if (double.TryParse(k.GetValue("Bpm", "103") as string, NumberStyles.Float, CultureInfo.InvariantCulture, out bpm))
                            s.Bpm = Math.Max(40, Math.Min(240, bpm));
                        s.OffsetMs = Convert.ToInt32(k.GetValue("OffsetMs", 0));
                        s.Volume = Math.Max(0, Math.Min(1000, Convert.ToInt32(k.GetValue("Volume", 800))));
                        s.Dancers = Math.Max(1, Math.Min(12, Convert.ToInt32(k.GetValue("Dancers", 7))));
                        s.ShowText = Convert.ToInt32(k.GetValue("ShowText", 1)) != 0;
                    }
                }
            }
            catch { }
            s.ApplyCalibrationFile();
            return s;
        }

        public void Save()
        {
            // Keep the values in the matching .cfg up to date (only if they are calibrated)
            if (CalibrationKnown && !string.IsNullOrEmpty(MusicPath) && File.Exists(MusicPath))
                CalibrationFile.UpdateManual(MusicPath, Bpm, OffsetMs);

            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(KeyPath))
            {
                k.SetValue("MusicPath", MusicPath ?? "");
                k.SetValue("Bpm", Bpm.ToString("0.###", CultureInfo.InvariantCulture));
                k.SetValue("OffsetMs", OffsetMs, RegistryValueKind.DWord);
                k.SetValue("Volume", Volume, RegistryValueKind.DWord);
                k.SetValue("Dancers", Dancers, RegistryValueKind.DWord);
                k.SetValue("ShowText", ShowText ? 1 : 0, RegistryValueKind.DWord);
            }
        }
    }

    // ------------------------------------------------------------------
    // Music playback via MCI (winmm.dll) – plays MP3/WAV/WMA without extra libraries
    // ------------------------------------------------------------------
    class Music : IDisposable
    {
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern int mciSendString(string command, StringBuilder ret, int retLen, IntPtr callback);

        const string Alias = "macaronimusic";
        bool isOpen;

        static int Send(string cmd) { return mciSendString(cmd, null, 0, IntPtr.Zero); }

        static string Query(string cmd)
        {
            StringBuilder sb = new StringBuilder(128);
            return mciSendString(cmd, sb, sb.Capacity, IntPtr.Zero) == 0 ? sb.ToString().Trim() : null;
        }

        public bool Open(string path, int volume)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            if (Send("open \"" + path + "\" type mpegvideo alias " + Alias) != 0) return false;
            isOpen = true;
            Send("set " + Alias + " time format milliseconds");
            Send("setaudio " + Alias + " volume to " + Math.Max(0, Math.Min(1000, volume)));
            Play();
            return true;
        }

        void Play()
        {
            if (Send("play " + Alias + " from 0 repeat") != 0) Send("play " + Alias + " from 0");
        }

        public bool TryGetPosition(out double ms)
        {
            ms = 0;
            if (!isOpen) return false;
            string r = Query("status " + Alias + " position");
            return r != null && double.TryParse(r, NumberStyles.Float, CultureInfo.InvariantCulture, out ms);
        }

        // In case "repeat" is not supported: restart at the end
        public void KeepPlaying()
        {
            if (!isOpen) return;
            string m = Query("status " + Alias + " mode");
            if (m == "stopped") Play();
        }

        public void Restart()
        {
            if (!isOpen) return;
            Send("stop " + Alias);
            Play();
        }

        public void Dispose()
        {
            if (!isOpen) return;
            Send("stop " + Alias);
            Send("close " + Alias);
            isOpen = false;
        }
    }

    // ------------------------------------------------------------------
    // Beat clock: follows the song position (drift-free), otherwise an internal clock
    // ------------------------------------------------------------------
    class BeatClock : IDisposable
    {
        readonly Settings s;
        readonly Music music;
        readonly Stopwatch sw = Stopwatch.StartNew();
        double t, lastNow = -1, lastKeep;
        volatile CalibrationResult pendingCalibration;
        volatile string calibrationStatus = "";

        public BeatClock(Settings s, bool withMusic)
        {
            this.s = s;
            if (withMusic)
            {
                Music m = new Music();
                if (m.Open(s.MusicPath, s.Volume)) music = m; else m.Dispose();
            }
            // No .cfg for the music yet: calibrate in the background, dance with default values until then
            if (music != null && !s.CalibrationKnown) StartBackgroundCalibration(s.MusicPath);
        }

        public string CalibrationStatus { get { return calibrationStatus; } }

        void StartBackgroundCalibration(string path)
        {
            calibrationStatus = "Automatic calibration running …";
            System.Threading.Thread th = new System.Threading.Thread(() =>
            {
                try
                {
                    bool fromFile;
                    string saveError;
                    CalibrationResult r = Calibrator.LoadOrRun(path, false,
                        (phase, p) => { calibrationStatus = "Automatic calibration: " + phase + " " + (int)(p * 100) + " %"; },
                        out fromFile, out saveError);
                    calibrationStatus = saveError == null
                        ? "Calibrated automatically and saved."
                        : "Calibrated automatically (.cfg not saved: " + saveError + ")";
                    pendingCalibration = r;
                }
                catch (Exception ex)
                {
                    calibrationStatus = "Automatic calibration failed: " + ex.Message;
                }
            });
            th.IsBackground = true;
            th.Priority = System.Threading.ThreadPriority.BelowNormal;
            th.Start();
        }

        public bool HasMusic { get { return music != null; } }

        public double TimeMs { get { Update(); return t; } }

        // Beats since the first dance step (negative = intro)
        public double Beat
        {
            get
            {
                double off = HasMusic ? s.OffsetMs : 0;
                return (TimeMs - off) * s.Bpm / 60000.0;
            }
        }

        void Update()
        {
            CalibrationResult cal = pendingCalibration;
            if (cal != null)
            {
                pendingCalibration = null;
                s.Bpm = cal.Bpm;
                s.OffsetMs = cal.OffsetMs;
                s.CalibrationKnown = true;
            }
            double now = sw.Elapsed.TotalMilliseconds;
            if (lastNow >= 0 && now - lastNow < 3) return;
            double dt = lastNow < 0 ? 0 : now - lastNow;
            lastNow = now;
            t += dt;
            if (music != null)
            {
                double m;
                if (music.TryGetPosition(out m))
                {
                    double diff = m - t;
                    if (Math.Abs(diff) > 150) t = m;      // jump (song start/loop)
                    else t += diff * 0.08;                // follow smoothly
                }
                if (now - lastKeep > 1000) { lastKeep = now; music.KeepPlaying(); }
            }
        }

        public void Restart()
        {
            if (music != null) music.Restart();
            t = 0;
        }

        // The current moment becomes "step 1" of a dance cycle
        public void SetCycleStartNow()
        {
            double now = TimeMs;
            double cycle = 16 * 60000.0 / s.Bpm;
            s.OffsetMs = (int)Math.Round(now - Math.Floor(now / cycle) * cycle);
        }

        public void Dispose()
        {
            if (music != null) music.Dispose();
        }
    }

    // ------------------------------------------------------------------
    // Math helpers
    // ------------------------------------------------------------------
    struct V3
    {
        public double X, Y, Z;
        public V3(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static V3 operator +(V3 a, V3 b) { return new V3(a.X + b.X, a.Y + b.Y, a.Z + b.Z); }
        public static V3 operator -(V3 a, V3 b) { return new V3(a.X - b.X, a.Y - b.Y, a.Z - b.Z); }
        public static V3 operator *(V3 a, double k) { return new V3(a.X * k, a.Y * k, a.Z * k); }
        public double Len() { return Math.Sqrt(X * X + Y * Y + Z * Z); }
        public V3 Norm() { double l = Len(); return l < 1e-9 ? new V3(0, 0, 0) : this * (1.0 / l); }
        public static double Dot(V3 a, V3 b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
        public static V3 Lerp(V3 a, V3 b, double t) { return a + (b - a) * t; }
    }

    static class MathX
    {
        public static double Clamp01(double v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }
        public static double Smooth(double t) { return t * t * (3 - 2 * t); }

        public static double Hash(int a)
        {
            uint x = (uint)a * 2654435761u;
            x ^= x >> 13;
            x *= 0x5bd1e995u;
            x ^= x >> 15;
            return (x & 0xFFFFFF) / (double)0x1000000;
        }

        public static Color Hsv(double h, double s, double v)
        {
            h = ((h % 360) + 360) % 360;
            double c = v * s, x = c * (1 - Math.Abs((h / 60) % 2 - 1)), m = v - c, r, g, b;
            if (h < 60) { r = c; g = x; b = 0; }
            else if (h < 120) { r = x; g = c; b = 0; }
            else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; }
            else if (h < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            return Color.FromArgb((int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
        }

        public static Color Lerp(Color a, Color b, double t)
        {
            t = Clamp01(t);
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        // Two-segment IK: returns the elbow/knee; target is shortened to the reach if necessary
        public static V3 Ik(V3 root, ref V3 target, double l1, double l2, V3 pole)
        {
            V3 d = target - root;
            double dist = d.Len();
            double max = (l1 + l2) * 0.999;
            if (dist > max) { target = root + d.Norm() * max; dist = max; }
            if (dist < 1e-3) dist = 1e-3;
            V3 dir = (target - root).Norm();
            double a = (l1 * l1 - l2 * l2 + dist * dist) / (2 * dist);
            double h = Math.Sqrt(Math.Max(0, l1 * l1 - a * a));
            V3 p = (pole - dir * V3.Dot(pole, dir)).Norm();
            if (p.Len() < 0.5) p = new V3(0, -1, 0);
            return root + dir * a + p * h;
        }
    }

    // ------------------------------------------------------------------
    // Choreography: the 16 counts of the Macarena
    // ------------------------------------------------------------------
    struct ArmKey
    {
        public V3 Hand, Pole;
        public double Palm; // 0 = back of the hand visible, 1 = palm visible

        public ArmKey(V3 hand, V3 pole, double palm) { Hand = hand; Pole = pole; Palm = palm; }

        public ArmKey Mirror()
        {
            return new ArmKey(new V3(-Hand.X, Hand.Y, Hand.Z), new V3(-Pole.X, Pole.Y, Pole.Z), Palm);
        }

        public static ArmKey Blend(ArmKey a, ArmKey b, double e)
        {
            ArmKey r = new ArmKey(V3.Lerp(a.Hand, b.Hand, e), V3.Lerp(a.Pole, b.Pole, e), a.Palm + (b.Palm - a.Palm) * e);
            if ((a.Hand - b.Hand).Len() > 1)
                r.Hand = r.Hand + r.Pole.Norm() * (Math.Sin(Math.PI * e) * 7); // arc instead of through the body
            r.Hand = KeepOutsideBody(r.Hand, r.Pole);
            return r;
        }

        // Push the hand (body coordinates relative to the axis) to at least 16 units from
        // the tube axis, so that it never sticks inside the noodle
        static V3 KeepOutsideBody(V3 h, V3 pole)
        {
            const double MinR = 16;
            if (h.Y < -6 || h.Y > 96) return h;
            double r = Math.Sqrt(h.X * h.X + h.Z * h.Z);
            if (r >= MinR) return h;
            double dx = h.X, dz = h.Z;
            if (r < 1)
            {
                dx = pole.X;
                dz = pole.Z;
                r = Math.Sqrt(dx * dx + dz * dz);
                if (r < 1e-6) { dx = 0; dz = 1; r = 1; }
            }
            return new V3(dx / r * MinR, h.Y, dz / r * MinR);
        }
    }

    class Pose
    {
        public ArmKey R, L;
        public double HipX, HipZ, Bob, Jump, Tuck, Turn, Callout;
        public bool Cheer;
    }

    static class Choreo
    {
        // Body coordinates (right arm, figure-right = -x): x sideways, y up (hip = 0), z towards the viewer
        static readonly ArmKey Neutral  = new ArmKey(new V3(-19, 16, 6),   new V3(-1, 0, -0.6),   0);
        static readonly ArmKey Out      = new ArmKey(new V3(-10, 50, 44),  new V3(-1, -0.5, 0),   0);
        static readonly ArmKey OutUp    = new ArmKey(new V3(-10, 50, 44),  new V3(-1, -0.5, 0),   1);
        static readonly ArmKey Shoulder = new ArmKey(new V3(12, 56, 13),   new V3(-0.3, -1, 1),   0);
        static readonly ArmKey Head     = new ArmKey(new V3(-6, 82, -16),  new V3(-1, 0.4, 0.2),  0);
        static readonly ArmKey Hip      = new ArmKey(new V3(11, 20, 13),   new V3(-1, -0.2, 0.6), 0);
        static readonly ArmKey Butt     = new ArmKey(new V3(-11, 16, -13), new V3(-1, 0, 0),      0);
        static readonly ArmKey Cheer    = new ArmKey(new V3(-26, 96, 6),   new V3(-1, 0, 0),      1);

        // 1-4 arms forward (back of the hand, then palm) · 5-6 shoulders · 7-8 back of the head
        // 9-10 front of the hips · 11-12 bottom · 13-14 hip circle · 15-16 jump with a quarter turn
        static readonly ArmKey[] RSeq = { Out, Out, OutUp, OutUp, Shoulder, Shoulder, Head, Head, Hip, Hip, Butt, Butt, Butt, Butt, Cheer, Cheer };
        static readonly ArmKey[] LSeq = { Neutral, Out, Out, OutUp, OutUp, Shoulder, Shoulder, Head, Head, Hip, Hip, Butt, Butt, Butt, Cheer, Cheer };

        public static Pose Compute(double beat)
        {
            Pose p = new Pose();
            if (beat < 0)
            {
                p.R = Neutral;
                p.L = Neutral.Mirror();
                p.Bob = 2.5 * (0.5 + 0.5 * Math.Cos(2 * Math.PI * beat));
                return p;
            }

            int cyc = (int)Math.Floor(beat / 16);
            double inC = beat - cyc * 16.0;
            int i = Math.Min(15, (int)Math.Floor(inC));
            double f = inC - i;
            int prev = (i + 15) % 16;
            double e = MathX.Smooth(MathX.Clamp01(f / 0.45));

            ArmKey rPrev = RSeq[prev], lPrev = LSeq[prev];
            if (cyc == 0 && i == 0) { rPrev = Neutral; lPrev = Neutral; }
            p.R = ArmKey.Blend(rPrev, RSeq[i], e);
            p.L = ArmKey.Blend(lPrev, LSeq[i], e).Mirror();

            p.Bob = 2.5 * (0.5 + 0.5 * Math.Cos(2 * Math.PI * inC));

            if (inC >= 12 && inC < 14)
            {
                double u = (inC - 12) / 2, env = Math.Sin(Math.PI * u), ph = 2 * Math.PI * (inC - 12);
                p.HipX = 8 * env * Math.Sin(ph);
                p.HipZ = 5 * env * Math.Cos(ph);
            }

            if (inC >= 14 && inC < 14.5)
                p.Bob = 2.5 + 5 * Math.Sin(Math.PI * (inC - 14) / 0.5);              // bend the knees
            else if (inC >= 14.5 && inC < 15.5)
            {
                double u = inC - 14.5;
                p.Bob = 2.5 * (1 - u);
                p.Jump = 26 * Math.Sin(Math.PI * u);
                p.Tuck = 8 * Math.Sin(Math.PI * u);
            }
            else if (inC >= 15.5)
                p.Bob = 2.5 * (inC - 15.5) / 0.5 + 6 * Math.Sin(Math.PI * (inC - 15.5) / 0.5); // landing

            p.Turn = (cyc + (inC >= 14.5 ? MathX.Smooth(MathX.Clamp01(inC - 14.5)) : 0)) * Math.PI / 2;
            p.Cheer = inC >= 14;
            p.Callout = MathX.Clamp01((inC - 14.3) / 0.2) * MathX.Clamp01((16 - inC) / 0.5);
            return p;
        }
    }

    // ------------------------------------------------------------------
    // Drawing a macaroni figure
    // ------------------------------------------------------------------
    class DancerInfo
    {
        public double X, Size, Yaw;
        public int Row, Seed;
        public Color Pasta, PastaDark, PastaLight, Shoe;
    }

    // A short piece of an arm or a hand, sorted individually in front of/behind the body
    class LimbPiece
    {
        public V3 A, B;
        public bool IsHand;
        public double Palm, Depth;
    }

    static class DancerRenderer
    {
        static readonly Color LimbColor = Color.FromArgb(70, 42, 18);
        static readonly Color Glove = Color.FromArgb(252, 252, 246);
        static readonly Color PalmColor = Color.FromArgb(242, 150, 155);

        static Pen MakePen(Color c, float w)
        {
            Pen p = new Pen(c, w);
            p.StartCap = LineCap.Round;
            p.EndCap = LineCap.Round;
            p.LineJoin = LineJoin.Round;
            return p;
        }

        public static void Draw(Graphics g, DancerInfo d, Pose pose, float x0, float gy, double sc, double tMs)
        {
            double yaw = d.Yaw + pose.Turn;
            double cs = Math.Cos(yaw), sn = Math.Sin(yaw);
            double lift = pose.Jump;

            // Body deformation: slight macaroni curve + hip circle + bobbing
            Func<V3, V3> body = p =>
            {
                double u = MathX.Clamp01(p.Y / 90.0);
                return new V3(p.X + 17 * Math.Sin(Math.PI * u) + pose.HipX * (1 - u), p.Y - pose.Bob, p.Z + pose.HipZ * (1 - u));
            };
            Func<V3, PointF> proj = p => new PointF((float)(x0 + (p.X * cs + p.Z * sn) * sc), (float)(gy - (p.Y + 37 + lift) * sc));
            Func<V3, double> depth = p => -p.X * sn + p.Z * cs;

            // Shadow
            double shrink = 1 - Math.Min(0.5, lift / 60);
            float shw = (float)(62 * sc * shrink), shh = (float)(11 * sc * shrink);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
                g.FillEllipse(b, x0 - shw / 2, gy - shh / 2, shw, shh);

            using (Pen limb = MakePen(LimbColor, (float)(5.2 * sc)))
            {
                // Legs
                using (Pen shoe = MakePen(d.Shoe, (float)(7.5 * sc)))
                {
                    V3[] hips = new V3[2], knees = new V3[2], feet = new V3[2];
                    for (int k = 0; k < 2; k++)
                    {
                        int side = k == 0 ? -1 : 1;
                        hips[k] = body(new V3(7 * side, 4, 0));
                        V3 foot = new V3(10 * side, -37 + pose.Tuck, 2);
                        knees[k] = MathX.Ik(hips[k], ref foot, 21, 21, new V3(0.3 * side, 0, 1));
                        feet[k] = foot;
                    }
                    int first = depth(feet[0]) < depth(feet[1]) ? 0 : 1;
                    for (int n = 0; n < 2; n++)
                    {
                        int k = n == 0 ? first : 1 - first;
                        g.DrawLines(limb, new[] { proj(hips[k]), proj(knees[k]), proj(feet[k]) });
                        g.DrawLine(shoe, proj(feet[k] + new V3(0, -1.5, -2.5)), proj(feet[k] + new V3(0, -1.5, 7)));
                    }
                }

                // Position of a point relative to the noodle tube (radius 13 around the curved axis):
                // inside = inside the tube (always hidden), depth > 0 = in front of the axis
                Func<V3, double, bool> inside = (p, radius) =>
                {
                    double yl = p.Y + pose.Bob;
                    if (yl < -6 || yl > 92) return false;
                    V3 c = body(new V3(0, yl, 0));
                    double dx = p.X - c.X, dz = p.Z - c.Z;
                    return dx * dx + dz * dz < radius * radius;
                };
                Func<V3, double> relDepth = p => depth(p) - depth(body(new V3(0, p.Y + pose.Bob, 0)));

                List<LimbPiece> back = new List<LimbPiece>(), front = new List<LimbPiece>();
                Action<LimbPiece, V3, double> sortIn = (piece, at, radius) =>
                {
                    piece.Depth = relDepth(at);
                    (inside(at, radius) || piece.Depth < 0 ? back : front).Add(piece);
                };

                const int Steps = 4;
                for (int k = 0; k < 2; k++)
                {
                    int side = k == 0 ? -1 : 1;
                    ArmKey key = k == 0 ? pose.R : pose.L;
                    V3 shoulder = body(new V3(12.5 * side, 58, 0));
                    V3 hand = body(key.Hand);
                    V3 elbow = MathX.Ik(shoulder, ref hand, 23, 23, key.Pole);

                    V3[][] segs = { new[] { shoulder, elbow }, new[] { elbow, hand } };
                    foreach (V3[] sg in segs)
                        for (int i = 0; i < Steps; i++)
                        {
                            LimbPiece piece = new LimbPiece();
                            piece.A = V3.Lerp(sg[0], sg[1], i / (double)Steps);
                            piece.B = V3.Lerp(sg[0], sg[1], (i + 1) / (double)Steps);
                            sortIn(piece, V3.Lerp(piece.A, piece.B, 0.5), 13);
                        }

                    LimbPiece h = new LimbPiece();
                    h.A = h.B = hand;
                    h.IsHand = true;
                    h.Palm = key.Palm;
                    sortIn(h, hand, 11);   // hands may touch the surface
                    h.Depth += 6;          // draw the hand after its own forearm
                }
                back.Sort((p, q) => p.Depth.CompareTo(q.Depth));
                front.Sort((p, q) => p.Depth.CompareTo(q.Depth));

                foreach (LimbPiece p in back) DrawPiece(g, p, proj, limb, sc);
                DrawBody(g, d, body, proj, sc);
                if (cs > 0.12) DrawFace(g, d, pose, body, proj, sc, cs, tMs);
                foreach (LimbPiece p in front) DrawPiece(g, p, proj, limb, sc);
            }
        }

        static void DrawPiece(Graphics g, LimbPiece s, Func<V3, PointF> proj, Pen limb, double sc)
        {
            if (!s.IsHand)
            {
                g.DrawLine(limb, proj(s.A), proj(s.B));
                return;
            }
            PointF h = proj(s.B);
            float r = (float)(5.8 * sc);
            using (SolidBrush b = new SolidBrush(MathX.Lerp(Glove, PalmColor, s.Palm)))
                g.FillEllipse(b, h.X - r, h.Y - r, 2 * r, 2 * r);
            using (Pen o = new Pen(LimbColor, (float)(1.3 * sc)))
                g.DrawEllipse(o, h.X - r, h.Y - r, 2 * r, 2 * r);
        }

        static PointF[] Offset(PointF[] pts, PointF[] nrm, float k, int from, int to)
        {
            PointF[] r = new PointF[to - from];
            for (int i = from; i < to; i++)
                r[i - from] = new PointF(pts[i].X + nrm[i].X * k, pts[i].Y + nrm[i].Y * k);
            return r;
        }

        static void DrawBody(Graphics g, DancerInfo d, Func<V3, V3> body, Func<V3, PointF> proj, double sc)
        {
            const int N = 18;
            PointF[] pts = new PointF[N];
            for (int i = 0; i < N; i++)
                pts[i] = proj(body(new V3(0, 92.0 * i / (N - 1), 0)));

            PointF[] nrm = new PointF[N];
            for (int i = 0; i < N; i++)
            {
                int a = Math.Max(0, i - 1), b = Math.Min(N - 1, i + 1);
                float tx = pts[b].X - pts[a].X, ty = pts[b].Y - pts[a].Y;
                float l = (float)Math.Sqrt(tx * tx + ty * ty);
                if (l < 1e-4f) { tx = 0; ty = -1; l = 1; }
                nrm[i] = new PointF(-ty / l, tx / l);
            }

            float ws = (float)(26 * sc), ow = ws + (float)(3 * sc);

            // Tube: outline, fill
            using (Pen o = MakePen(d.PastaDark, ow)) { o.EndCap = LineCap.Flat; g.DrawCurve(o, pts, 0.5f); }
            using (Pen f = MakePen(d.Pasta, ws)) { f.EndCap = LineCap.Flat; g.DrawCurve(f, pts, 0.5f); }

            // Ridges (macaroni rigate)
            float[] ks = { -0.66f, -0.22f, 0.22f, 0.66f };
            using (Pen rp = new Pen(Color.FromArgb(95, d.PastaDark), (float)(1.4 * sc)))
                foreach (float k in ks) g.DrawCurve(rp, Offset(pts, nrm, k * ws / 2, 1, N), 0.5f);

            // Highlight
            using (Pen hl = MakePen(Color.FromArgb(110, 255, 255, 235), (float)(3.5 * sc)))
                g.DrawCurve(hl, Offset(pts, nrm, -0.45f * ws / 2, 2, N - 2), 0.5f);

            // Open tube end at the top
            PointF top = pts[N - 1], tn = nrm[N - 1];
            float ang = (float)(Math.Atan2(tn.Y, tn.X) * 180 / Math.PI);
            GraphicsState st = g.Save();
            g.TranslateTransform(top.X, top.Y);
            g.RotateTransform(ang);
            float rh = (float)(9 * sc);
            using (SolidBrush b = new SolidBrush(d.PastaDark)) g.FillEllipse(b, -ow / 2, -rh / 2, ow, rh);
            using (SolidBrush b = new SolidBrush(d.PastaLight)) g.FillEllipse(b, -ws / 2, -rh * 0.4f, ws, rh * 0.8f);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(95, 55, 15))) g.FillEllipse(b, -ws * 0.36f, -rh * 0.27f, ws * 0.72f, rh * 0.54f);
            g.Restore(st);
        }

        static void DrawFace(Graphics g, DancerInfo d, Pose pose, Func<V3, V3> body, Func<V3, PointF> proj, double sc, double facing, double tMs)
        {
            float fx = (float)facing;
            Color ink = Color.FromArgb(45, 25, 10);

            // Cheeks
            using (SolidBrush cheek = new SolidBrush(Color.FromArgb(110, 240, 110, 120)))
                for (int side = -1; side <= 1; side += 2)
                {
                    PointF c = proj(body(new V3(9.5 * side, 70, 10.5)));
                    float cw = (float)(6 * sc) * fx, ch = (float)(4 * sc);
                    g.FillEllipse(cheek, c.X - cw / 2, c.Y - ch / 2, cw, ch);
                }

            // Eyes (with an occasional blink)
            bool blink = ((long)(tMs + d.Seed * 977) % 3900) < 140;
            float erx = (float)(3.8 * sc) * fx, ery = (float)(4.8 * sc);
            using (Pen line = MakePen(ink, (float)(1.5 * sc)))
            using (SolidBrush white = new SolidBrush(Color.White))
            using (SolidBrush black = new SolidBrush(Color.FromArgb(20, 15, 10)))
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    PointF e = proj(body(new V3(5.5 * side, 77, 12)));
                    if (blink)
                    {
                        g.DrawLine(line, e.X - erx, e.Y, e.X + erx, e.Y);
                        continue;
                    }
                    g.FillEllipse(white, e.X - erx, e.Y - ery, 2 * erx, 2 * ery);
                    g.DrawEllipse(line, e.X - erx, e.Y - ery, 2 * erx, 2 * ery);
                    float px = (float)(2.1 * sc) * fx, py = (float)(2.4 * sc), oy = (float)(0.8 * sc);
                    g.FillEllipse(black, e.X - px, e.Y - py + oy, 2 * px, 2 * py);
                    float gl = (float)(0.8 * sc);
                    g.FillEllipse(white, e.X - px * 0.4f - gl, e.Y - py * 0.4f + oy - gl, 2 * gl, 2 * gl);
                }

                // Mouth
                PointF m = proj(body(new V3(0, 67, 12.6)));
                float mw = (float)(12 * sc) * fx, mh = (float)(8 * sc);
                if (pose.Cheer)
                    using (SolidBrush mouth = new SolidBrush(Color.FromArgb(150, 30, 40)))
                        g.FillPie(mouth, m.X - mw / 2, m.Y - mh / 2, mw, mh, 0, 180);
                else
                    g.DrawArc(line, m.X - mw / 2, m.Y - mh / 2, mw, mh, 20, 140);
            }
        }
    }

    // ------------------------------------------------------------------
    // Scene: dance floor, lights, disco ball, dancers
    // ------------------------------------------------------------------
    class Scene
    {
        static readonly Color[][] Palettes =
        {
            new[] { Color.FromArgb(246, 200, 72),  Color.FromArgb(180, 122, 32) }, // classic
            new[] { Color.FromArgb(140, 196, 84),  Color.FromArgb(72, 122, 40) },  // spinach
            new[] { Color.FromArgb(236, 112, 72),  Color.FromArgb(160, 58, 34) },  // tomato
            new[] { Color.FromArgb(206, 152, 92),  Color.FromArgb(128, 84, 44) },  // whole wheat
            new[] { Color.FromArgb(190, 90, 150),  Color.FromArgb(118, 44, 90) },  // beetroot
        };
        static readonly Color[] Shoes =
        {
            Color.FromArgb(200, 40, 50), Color.FromArgb(35, 30, 40), Color.FromArgb(40, 90, 200),
            Color.FromArgb(30, 150, 80), Color.FromArgb(130, 50, 170),
        };

        readonly List<DancerInfo> dancers = new List<DancerInfo>();
        readonly int frontCount;
        readonly FontFamily family;

        public Scene(int count, int seed)
        {
            Random rnd = new Random(seed);
            count = Math.Max(1, Math.Min(12, count));
            frontCount = count <= 5 ? count : (count + 1) / 2;
            int back = count - frontCount;
            // Shuffled deck: classic appears twice, every other kind once → always a colourful mix
            List<int> deck = new List<int>();
            while (deck.Count < count)
            {
                List<int> round = new List<int> { 0, 0 };
                for (int p = 1; p < Palettes.Length; p++) round.Add(p);
                for (int i = round.Count - 1; i > 0; i--) { int j = rnd.Next(i + 1); int tmp = round[i]; round[i] = round[j]; round[j] = tmp; }
                deck.AddRange(round);
            }
            int di = 0;
            for (int i = 0; i < back; i++) dancers.Add(Make(rnd, 0.08 + 0.84 * (i + 1.0) / (back + 1), 1, rnd.Next(1000), deck[di++]));
            for (int i = 0; i < frontCount; i++) dancers.Add(Make(rnd, 0.08 + 0.84 * (i + 0.5) / frontCount, 0, rnd.Next(1000), deck[di++]));
            try { family = new FontFamily("Segoe UI"); } catch { family = FontFamily.GenericSansSerif; }
        }

        static DancerInfo Make(Random rnd, double x, int row, int seed, int palette)
        {
            Color[] pal = Palettes[palette];
            DancerInfo d = new DancerInfo();
            d.X = x;
            d.Row = row;
            d.Seed = seed;
            d.Size = 0.93 + rnd.NextDouble() * 0.14;
            d.Yaw = (rnd.Next(2) == 0 ? -1 : 1) * (0.3 + rnd.NextDouble() * 0.25);
            d.Pasta = pal[0];
            d.PastaDark = pal[1];
            d.PastaLight = MathX.Lerp(pal[0], Color.White, 0.35);
            d.Shoe = Shoes[rnd.Next(Shoes.Length)];
            return d;
        }

        public void Render(Graphics g, int w, int h, double tMs, double beat, bool showText)
        {
            if (w < 2 || h < 2) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            double frac = beat - Math.Floor(beat);
            double pulse = Math.Exp(-frac * 5) * (beat >= 0 ? 1 : 0.4);

            DrawBackground(g, w, h, tMs, beat, pulse);

            Pose pose = Choreo.Compute(beat);
            double frontScale = Math.Min(h * 0.6 / 150.0, w * 0.86 / (frontCount * 62.0));
            foreach (DancerInfo d in dancers)
            {
                bool backRow = d.Row == 1;
                float gy = (float)(h * (backRow ? 0.75 : 0.94));
                double sc = frontScale * d.Size * (backRow ? 0.62 : 1.0);
                DancerRenderer.Draw(g, d, pose, (float)(d.X * w), gy, sc, tMs);
            }

            if (showText) DrawCallout(g, w, h, pose.Callout, tMs);
        }

        void DrawBackground(Graphics g, int w, int h, double t, double beat, double pulse)
        {
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(18, 8, 40), Color.FromArgb(70, 18, 80), 90f))
                g.FillRectangle(bg, 0, 0, w, h);

            // Glowing dance floor in perspective
            float floorTop = h * 0.64f;
            using (LinearGradientBrush fb = new LinearGradientBrush(new RectangleF(0, floorTop - 1, w, h - floorTop + 2), Color.FromArgb(30, 12, 40), Color.FromArgb(10, 5, 15), 90f))
                g.FillRectangle(fb, 0, floorTop, w, h - floorTop);

            float vpY = floorTop - h * 0.45f;
            const int rows = 7, cols = 14;
            int bi = (int)Math.Floor(beat);
            using (Pen grid = new Pen(Color.FromArgb(70, 0, 0, 0), 1))
            {
                for (int r = 0; r < rows; r++)
                {
                    float y0 = floorTop + (h - floorTop) * (float)Math.Pow(r / (double)rows, 1.5);
                    float y1 = floorTop + (h - floorTop) * (float)Math.Pow((r + 1) / (double)rows, 1.5);
                    for (int c = 0; c < cols; c++)
                    {
                        float u0 = (float)((c - cols / 2.0) / cols * w * 2.2), u1 = (float)((c + 1 - cols / 2.0) / cols * w * 2.2);
                        PointF[] q =
                        {
                            new PointF(w / 2f + u0 * (y0 - vpY) / (h - vpY), y0),
                            new PointF(w / 2f + u1 * (y0 - vpY) / (h - vpY), y0),
                            new PointF(w / 2f + u1 * (y1 - vpY) / (h - vpY), y1),
                            new PointF(w / 2f + u0 * (y1 - vpY) / (h - vpY), y1),
                        };
                        bool lit = (((r + c + bi) % 3) + 3) % 3 == 0;
                        int alpha = lit ? (int)(50 + 110 * pulse) : 18;
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(alpha, MathX.Hsv((c * 37 + r * 53) % 360, 0.75, 1))))
                            g.FillPolygon(b, q);
                        g.DrawPolygon(grid, q);
                    }
                }
            }

            // Spotlights
            for (int i = 0; i < 4; i++)
            {
                float bx = w * (0.12f + 0.25f * i);
                double a = Math.Sin(t * 0.0006 + i * 1.9) * 0.55, ha = 0.12, len = h * 1.15;
                PointF[] tri =
                {
                    new PointF(bx, -10),
                    new PointF((float)(bx + Math.Sin(a - ha) * len), (float)(Math.Cos(a - ha) * len)),
                    new PointF((float)(bx + Math.Sin(a + ha) * len), (float)(Math.Cos(a + ha) * len)),
                };
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(22 + 35 * pulse), MathX.Hsv(i * 90 + t * 0.03, 0.7, 1))))
                    g.FillPolygon(b, tri);
            }

            // Disco ball
            float R = Math.Min(w, h) * 0.05f, cx = w / 2f, cy = R * 1.6f;
            using (Pen str = new Pen(Color.FromArgb(120, 200, 200, 200), Math.Max(1f, R * 0.04f)))
                g.DrawLine(str, cx, 0, cx, cy - R);
            using (GraphicsPath clip = new GraphicsPath())
            {
                clip.AddEllipse(cx - R, cy - R, 2 * R, 2 * R);
                GraphicsState st = g.Save();
                g.SetClip(clip);
                float f = R / 4.5f;
                int frame = (int)(t / 110);
                for (float yy = cy - R; yy < cy + R; yy += f)
                    for (float xx = cx - R; xx < cx + R; xx += f)
                    {
                        int ix = (int)Math.Floor((xx - cx) / f), iy = (int)Math.Floor((yy - cy) / f);
                        double hs = MathX.Hash(ix * 73856093 ^ iy * 19349663 ^ frame * 83492791);
                        double dx = (xx + f / 2 - cx) / R, dy = (yy + f / 2 - cy) / R;
                        double shade = Math.Max(0.25, 1 - (dx * dx + dy * dy) * 0.7);
                        int v = (int)((90 + 160 * hs) * shade);
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(v, v, Math.Min(255, v + 15))))
                            g.FillRectangle(b, xx + 0.5f, yy + 0.5f, f - 1, f - 1);
                    }
                g.Restore(st);
            }

            // Sparkles
            int frame2 = (int)(t / 180);
            using (Pen sp = new Pen(Color.FromArgb((int)(70 + 170 * pulse), 255, 255, 255), Math.Max(1f, R * 0.05f)))
                for (int k = 0; k < 10; k++)
                {
                    float x = (float)(MathX.Hash(k * 7 + frame2 * 131) * w);
                    float y = (float)(MathX.Hash(k * 13 + frame2 * 71 + 5) * floorTop);
                    float s = (float)(R * 0.25 * (0.5 + MathX.Hash(k + frame2 * 17)));
                    g.DrawLine(sp, x - s, y, x + s, y);
                    g.DrawLine(sp, x, y - s, x, y + s);
                }
        }

        void DrawCallout(Graphics g, int w, int h, double alpha, double tMs)
        {
            if (alpha <= 0.01) return;
            float em = h * 0.085f * (float)(1 + 0.25 * (1 - alpha));
            using (GraphicsPath p = new GraphicsPath())
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                p.AddString("¡Ey, Macarena!", family, (int)FontStyle.Bold, em, new PointF(w / 2f, h * 0.25f), sf);
                int a = (int)(255 * alpha);
                using (Pen pen = new Pen(Color.FromArgb(a, 40, 10, 60), em * 0.12f))
                {
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, p);
                }
                using (SolidBrush b = new SolidBrush(Color.FromArgb(a, MathX.Hsv(tMs * 0.2, 0.8, 1))))
                    g.FillPath(b, p);
            }
        }
    }

    // ------------------------------------------------------------------
    // Screensaver window (full screen, preview, calibration window)
    // ------------------------------------------------------------------
    enum SaverMode { FullScreen, Window, Preview }

    class SaverForm : Form
    {
        [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int index, int value);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hWnd);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
        const int GWL_STYLE = -16, WS_CHILD = 0x40000000;

        readonly Settings settings;
        readonly BeatClock clock;
        readonly SaverMode mode;
        readonly IntPtr previewParent;
        readonly Scene scene;
        readonly System.Windows.Forms.Timer timer;
        readonly Font overlayFont;
        Point? mouseStart;
        string status = "";
        DateTime statusUntil = DateTime.MinValue;

        public SaverForm(Settings settings, BeatClock clock, SaverMode mode, Rectangle bounds, IntPtr previewParent)
        {
            this.settings = settings;
            this.clock = clock;
            this.mode = mode;
            this.previewParent = previewParent;

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Black;
            overlayFont = new Font("Segoe UI", 10f);

            int dancers = mode == SaverMode.Preview ? Math.Min(settings.Dancers, 3) : settings.Dancers;
            // Different pasta kinds, shoes and poses at every start (different for each screen)
            scene = new Scene(dancers, unchecked(Environment.TickCount * 397 ^ Guid.NewGuid().GetHashCode() ^ (bounds.X * 31 + bounds.Y)));

            switch (mode)
            {
                case SaverMode.FullScreen:
                    FormBorderStyle = FormBorderStyle.None;
                    StartPosition = FormStartPosition.Manual;
                    Bounds = bounds;
                    TopMost = true;
                    ShowInTaskbar = false;
                    break;
                case SaverMode.Window:
                    Text = "Macaroni Macarena – Test & Calibrate";
                    StartPosition = FormStartPosition.CenterScreen;
                    ClientSize = new Size(1280, 720);
                    break;
                default:
                    FormBorderStyle = FormBorderStyle.None;
                    StartPosition = FormStartPosition.Manual;
                    ShowInTaskbar = false;
                    break;
            }

            timer = new System.Windows.Forms.Timer();
            timer.Interval = 15;
            timer.Tick += OnTick;
            timer.Start();
        }

        void OnTick(object sender, EventArgs e)
        {
            if (mode == SaverMode.Preview && !IsWindow(previewParent)) { Program.Quit(); return; }
            Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (mode != SaverMode.Preview) return;
            SetWindowLong(Handle, GWL_STYLE, GetWindowLong(Handle, GWL_STYLE) | WS_CHILD);
            SetParent(Handle, previewParent);
            RECT r;
            GetClientRect(previewParent, out r);
            Location = new Point(0, 0);
            Size = new Size(r.Right - r.Left, r.Bottom - r.Top);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (mode == SaverMode.FullScreen) { Cursor.Hide(); Activate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            double t = clock.TimeMs;
            double beat = clock.Beat;
            scene.Render(e.Graphics, ClientSize.Width, ClientSize.Height, t, beat, settings.ShowText && mode != SaverMode.Preview);
            if (mode == SaverMode.Window) DrawOverlay(e.Graphics, t, beat);
        }

        void DrawOverlay(Graphics g, double t, double beat)
        {
            string music = clock.HasMusic ? Path.GetFileName(settings.MusicPath) : "no music file – internal beat only";
            int step = beat < 0 ? 0 : ((int)Math.Floor(beat) % 16) + 1;
            string txt =
                "Calibration – " + music + "\n" +
                string.Format(CultureInfo.InvariantCulture, "Tempo: {0:0.0} BPM    Offset: {1} ms    Time: {2:0.0} s    Step: {3}/16",
                              settings.Bpm, settings.OffsetMs, t / 1000.0, step) + "\n" +
                "←/→ offset ±10 ms (Shift: ±100)    ↑/↓ tempo ±0.1 (Shift: ±1)\n" +
                "Space: now = step 1 (right arm forward)    R: restart music    S: save    Esc: close";
            if (clock.CalibrationStatus.Length > 0) txt += "\n" + clock.CalibrationStatus;
            else if (settings.CalibrationKnown) txt += "\nValues from " +Path.GetFileName(CalibrationFile.PathFor(settings.MusicPath));
            if (DateTime.Now < statusUntil) txt += "\n» " + status;

            SizeF sz = g.MeasureString(txt, overlayFont);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
                g.FillRectangle(bg, 8, 8, sz.Width + 16, sz.Height + 12);
            g.DrawString(txt, overlayFont, Brushes.White, 16, 14);
        }

        void Status(string s)
        {
            status = s;
            statusUntil = DateTime.Now.AddSeconds(2.5);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (mode != SaverMode.Window) return base.ProcessCmdKey(ref msg, keyData);
            bool shift = (keyData & Keys.Shift) != 0;
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Left: settings.OffsetMs -= shift ? 100 : 10; return true;
                case Keys.Right: settings.OffsetMs += shift ? 100 : 10; return true;
                case Keys.Up: settings.Bpm = Math.Min(240, Math.Round(settings.Bpm + (shift ? 1 : 0.1), 2)); return true;
                case Keys.Down: settings.Bpm = Math.Max(40, Math.Round(settings.Bpm - (shift ? 1 : 0.1), 2)); return true;
                case Keys.Space:
                    if (clock.HasMusic) { clock.SetCycleStartNow(); Status("Offset set: " + settings.OffsetMs + " ms"); }
                    else Status("Without a music file there is no offset.");
                    return true;
                case Keys.R: clock.Restart(); Status("Restarted"); return true;
                case Keys.S:
                    try
                    {
                        if (clock.HasMusic) settings.CalibrationKnown = true;
                        settings.Save();
                        Status(clock.HasMusic ? "Saved (also to " + Path.GetFileName(CalibrationFile.PathFor(settings.MusicPath)) + ")." : "Saved.");
                    }
                    catch (Exception ex) { Status("Saving failed: " + ex.Message); }
                    return true;
                case Keys.Escape: Close(); return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (mode != SaverMode.FullScreen) return;
            if (!mouseStart.HasValue) { mouseStart = e.Location; return; }
            if (Math.Abs(e.X - mouseStart.Value.X) > 12 || Math.Abs(e.Y - mouseStart.Value.Y) > 12) Program.Quit();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (mode == SaverMode.FullScreen) Program.Quit();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (mode == SaverMode.FullScreen) Program.Quit();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (mode == SaverMode.FullScreen) Program.Quit();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                overlayFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // ------------------------------------------------------------------
    // Settings dialog
    // ------------------------------------------------------------------
    class ConfigForm : Form
    {
        readonly Settings s;
        readonly TextBox txtMusic;
        readonly NumericUpDown numBpm, numOffset, numDancers;
        readonly TrackBar trkVol;
        readonly CheckBox chkText;
        readonly Label lblCalib;
        readonly Button btnRecalib, btnOk, btnTest;
        System.Threading.Thread calibThread;
        string checkedPath = "";
        bool calibrated;

        public ConfigForm(Settings s)
        {
            this.s = s;
            Text = "Macaroni Macarena – Settings";
            Font = SystemFonts.MessageBoxFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new Padding(12);

            float k;
            using (Graphics g = CreateGraphics()) k = g.DpiX / 96f;
            int wide = (int)(340 * k);

            TableLayoutPanel t = new TableLayoutPanel();
            t.ColumnCount = 3;
            t.AutoSize = true;
            t.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            t.Location = new Point(12, 12);

            txtMusic = new TextBox();
            txtMusic.Width = wide;
            Button browse = new Button();
            browse.Text = "Browse…";
            browse.AutoSize = true;
            browse.Click += OnBrowse;
            txtMusic.Leave += delegate { CheckCalibration(false); };
            AddRow(t, "Music file (MP3/WAV/WMA):", txtMusic, browse);

            lblCalib = new Label();
            lblCalib.AutoSize = true;
            lblCalib.MaximumSize = new Size(wide, 0);
            lblCalib.ForeColor = SystemColors.GrayText;
            btnRecalib = new Button();
            btnRecalib.Text = "Recalibrate";
            btnRecalib.AutoSize = true;
            btnRecalib.Click += delegate { CheckCalibration(true); };
            AddRow(t, "Calibration:", lblCalib, btnRecalib);

            numBpm = new NumericUpDown();
            numBpm.DecimalPlaces = 3;
            numBpm.Minimum = 40;
            numBpm.Maximum = 240;
            numBpm.Increment = 0.01m;
            AddRow(t, "Tempo (BPM):", numBpm, null);

            numOffset = new NumericUpDown();
            numOffset.Minimum = -10000;
            numOffset.Maximum = 120000;
            numOffset.Increment = 10;
            AddRow(t, "Offset to the first step (ms):", numOffset, null);

            trkVol = new TrackBar();
            trkVol.Minimum = 0;
            trkVol.Maximum = 1000;
            trkVol.TickFrequency = 100;
            trkVol.LargeChange = 100;
            trkVol.SmallChange = 20;
            trkVol.Width = wide;
            AddRow(t, "Volume:", trkVol, null);

            numDancers = new NumericUpDown();
            numDancers.Minimum = 1;
            numDancers.Maximum = 12;
            AddRow(t, "Number of dancers:", numDancers, null);

            chkText = new CheckBox();
            chkText.Text = "Show “¡Ey, Macarena!” on the jump";
            chkText.AutoSize = true;
            AddRow(t, "", chkText, null);

            Label info = new Label();
            info.AutoSize = true;
            info.MaximumSize = new Size((int)(560 * k), 0);
            info.Margin = new Padding(3, 10, 3, 10);
            info.Text = "The music is not included – choose your own Macarena file. " +
                        "Once it is selected, tempo and offset are detected automatically and saved in a .cfg file " +
                        "next to the music file; if that file already exists, it is simply loaded. " +
                        "“Test & Calibrate” lets you check the result live and fine-tune it with the arrow keys/Space (S saves).";
            t.Controls.Add(info, 0, t.RowCount);
            t.SetColumnSpan(info, 3);
            t.RowCount++;

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.AutoSize = true;
            buttons.Anchor = AnchorStyles.Right;
            btnOk = new Button(); btnOk.Text = "OK"; btnOk.AutoSize = true; btnOk.Click += OnOk;
            Button cancel = new Button(); cancel.Text = "Cancel"; cancel.AutoSize = true; cancel.Click += delegate { Close(); };
            btnTest = new Button(); btnTest.Text = "Test && Calibrate…"; btnTest.AutoSize = true; btnTest.Click += OnTest;
            buttons.Controls.Add(btnOk);
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(btnTest);
            t.Controls.Add(buttons, 0, t.RowCount);
            t.SetColumnSpan(buttons, 3);
            t.RowCount++;

            Controls.Add(t);
            AcceptButton = btnOk;
            CancelButton = cancel;
            LoadValues(s);
            Shown += delegate { CheckCalibration(false); };
        }

        string CurrentPath() { return txtMusic.Text.Trim().Trim('"'); }

        void Ui(MethodInvoker a)
        {
            if (IsHandleCreated && !IsDisposed) BeginInvoke(a);
        }

        void SetBusy(bool busy)
        {
            btnOk.Enabled = btnTest.Enabled = btnRecalib.Enabled = !busy;
            UseWaitCursor = busy;
        }

        static string Describe(CalibrationResult r)
        {
            string txt = string.Format(CultureInfo.InvariantCulture, "{0:0.000} BPM, first step after {1} ms", r.Bpm, r.OffsetMs);
            if (r.Method == "manual") txt += ", adjusted by hand";
            else if (r.Confidence >= 0) txt += string.Format(CultureInfo.InvariantCulture, ", beat grid fits {0:0} %", r.Confidence * 100);
            return txt;
        }

        void ShowResult(CalibrationResult r)
        {
            numBpm.Value = Clamp((decimal)Math.Round(r.Bpm, 3), numBpm);
            numOffset.Value = Clamp(r.OffsetMs, numOffset);
            calibrated = true;
        }

        // After a file is chosen: load the existing .cfg, otherwise calibrate automatically
        void CheckCalibration(bool force)
        {
            string path = CurrentPath();
            if (!force && path == checkedPath) return;
            if (calibThread != null) return;
            checkedPath = path;
            calibrated = false;
            if (path.Length == 0) { lblCalib.Text = "No music file selected – an internal beat is used."; return; }
            if (!File.Exists(path)) { lblCalib.Text = "The music file was not found."; return; }

            CalibrationResult loaded;
            if (!force && CalibrationFile.TryLoad(path, out loaded))
            {
                ShowResult(loaded);
                lblCalib.Text = "Loaded from “" + Path.GetFileName(CalibrationFile.PathFor(path)) + "”: " + Describe(loaded);
                return;
            }

            SetBusy(true);
            lblCalib.Text = "Automatic calibration running …";
            calibThread = new System.Threading.Thread(() =>
            {
                CalibrationResult res = null;
                string msg;
                try
                {
                    bool fromFile;
                    string saveError;
                    res = Calibrator.LoadOrRun(path, true,
                        (phase, p) => Ui(delegate { lblCalib.Text = phase + " … " + (int)(p * 100) + " %"; }),
                        out fromFile, out saveError);
                    msg = saveError == null
                        ? "Calibrated automatically, saved to “" + Path.GetFileName(CalibrationFile.PathFor(path)) + "”: " + Describe(res)
                        : "Calibrated automatically (" + Describe(res) + "), but the .cfg could not be saved: " + saveError;
                }
                catch (Exception ex)
                {
                    msg = "Automatic calibration failed: " + ex.Message;
                }
                Ui(delegate
                {
                    calibThread = null;
                    SetBusy(false);
                    if (res != null) ShowResult(res);
                    lblCalib.Text = msg;
                    if (CurrentPath() != path) CheckCalibration(false); // the file was changed in the meantime
                });
            });
            calibThread.IsBackground = true;
            calibThread.Start();
        }

        static void AddRow(TableLayoutPanel t, string label, Control c1, Control c2)
        {
            int row = t.RowCount;
            Label l = new Label();
            l.Text = label;
            l.AutoSize = true;
            l.Anchor = AnchorStyles.Left;
            t.Controls.Add(l, 0, row);
            c1.Anchor = AnchorStyles.Left;
            t.Controls.Add(c1, 1, row);
            if (c2 != null) t.Controls.Add(c2, 2, row);
            t.RowCount = row + 1;
        }

        static decimal Clamp(decimal v, NumericUpDown n) { return Math.Max(n.Minimum, Math.Min(n.Maximum, v)); }

        void LoadValues(Settings v)
        {
            txtMusic.Text = v.MusicPath;
            numBpm.Value = Clamp((decimal)Math.Round(v.Bpm, 3), numBpm);
            numOffset.Value = Clamp(v.OffsetMs, numOffset);
            trkVol.Value = Math.Max(0, Math.Min(1000, v.Volume));
            numDancers.Value = Clamp(v.Dancers, numDancers);
            chkText.Checked = v.ShowText;
        }

        void Apply()
        {
            s.MusicPath = txtMusic.Text.Trim().Trim('"');
            s.Bpm = (double)numBpm.Value;
            s.OffsetMs = (int)numOffset.Value;
            s.Volume = trkVol.Value;
            s.Dancers = (int)numDancers.Value;
            s.ShowText = chkText.Checked;
            s.CalibrationKnown = calibrated && CurrentPath() == checkedPath;
        }

        void OnBrowse(object sender, EventArgs e)
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Choose a Macarena music file";
                d.Filter = "Audio files (*.mp3;*.wav;*.wma;*.m4a)|*.mp3;*.wav;*.wma;*.m4a|All files (*.*)|*.*";
                if (File.Exists(txtMusic.Text)) d.FileName = txtMusic.Text;
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    txtMusic.Text = d.FileName;
                    CheckCalibration(false);
                }
            }
        }

        void OnOk(object sender, EventArgs e)
        {
            Apply();
            try { s.Save(); }
            catch (Exception ex) { MessageBox.Show(this, "Saving failed: " + ex.Message, Text); return; }
            Close();
        }

        void OnTest(object sender, EventArgs e)
        {
            Apply();
            try
            {
                s.Save();
                ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath, "/w");
                psi.UseShellExecute = false;
                Process p = Process.Start(psi);
                p.EnableRaisingEvents = true;
                p.Exited += delegate
                {
                    // Pick up values that were saved in the calibration window
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke(new MethodInvoker(delegate
                        {
                            LoadValues(Settings.Load());
                            checkedPath = "";
                            CheckCalibration(false);
                        }));
                };
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not start the test: " + ex.Message, Text);
            }
        }
    }
}

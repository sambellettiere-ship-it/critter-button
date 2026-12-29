// Critter Button: https://github.com/sambellettiere-ship-it/critter-button
// Kept to C# 5 so the compiler that comes with Windows can build it.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Critter Button")]
[assembly: System.Reflection.AssemblyProduct("Critter Button")]
[assembly: System.Reflection.AssemblyDescription("Listens for sound toys and uses them as buttons. https://github.com/sambellettiere-ship-it/critter-button")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

// ---------------------------------------------------------------- one toy
public class Toy
{
    public string Name = "My toy";
    public List<float[]> Templates = new List<float[]>();   // what it sounds like
    public float AutoThreshold = 0.75f;
    public int CooldownFrames = 60;                         // how long its sound lasts
    public string Action = "web", Url = "", Path = "", Key = "Play / Pause", Mods = "";
    public int Sens = 0;                                    // -5 strict .. 5 eager
    public long QuietUntil = 0;                             // don't count one press twice
    public bool Trained { get { return Templates.Count > 0; } }
    public float Threshold { get { return Math.Max(0.4f, Math.Min(0.95f, AutoThreshold - 0.03f * Sens)); } }
    public override string ToString() { return Name.Trim() == "" ? "(no name)" : Name; }
}

// ---------------------------------------------------------------- listening
// Turns sound into a small "fingerprint" and compares it with the ones it was
// taught. Sound is only ever held in memory; nothing is recorded or sent.
public class ToyEngine
{
    public const int Rate = 16000;
    const int N = 512, Hop = 256, Bands = 24, T = 22;
    public const int SamplesNeeded = 5;

    readonly float[] win = new float[N], buf = new float[N];
    readonly int[] edge = new int[Bands + 1];
    int fill = N - Hop;
    readonly List<float[]> hist = new List<float[]>();
    float floor = -50; int warm = 0;
    long frame = 0, lastHit = -1000, nearAt = 0;
    Toy near; float nearScore;

    public volatile Toy[] Toys = new Toy[0];     // replaced, never edited in place
    public volatile float Level = -90, Score = 0;
    public Action<Toy> Heard;
    public Action<Toy> Nearly;           // sounded a lot like this toy, but not quite enough
    public Action<int> SampleHeard;      // how many so far
    public Action<Toy, bool, Toy> LearnDone;   // toy, did it work, a toy it sounds just like
    Toy pupil;

    bool learning; int learnDelay, quiet, loudRun;
    List<float[]> cap; readonly List<List<float[]>> caps = new List<List<float[]>>();
    readonly object gate = new object();

    public ToyEngine()
    {
        for (int i = 0; i < N; i++) win[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / N));
        for (int b = 0; b <= Bands; b++)
            edge[b] = (int)Math.Round(700 * Math.Pow(10, (double)b / Bands) * N / Rate);
    }

    public bool Learning { get { return learning; } }

    public void StartLearning(Toy t)
    {
        lock (gate) { pupil = t; caps.Clear(); cap = null; learning = true; learnDelay = 60; quiet = 0; loudRun = 0; }
    }
    public void CancelLearning() { lock (gate) { learning = false; cap = null; } }

    public void Feed(short[] s, int n)
    {
        for (int i = 0; i < n; i++)
        {
            buf[fill++] = s[i] / 32768f;
            if (fill == N)
            {
                lock (gate) Frame();
                Array.Copy(buf, Hop, buf, 0, N - Hop);
                fill = N - Hop;
            }
        }
    }

    void Frame()
    {
        float[] re = new float[N], im = new float[N];
        for (int i = 0; i < N; i++) re[i] = buf[i] * win[i];
        Fft(re, im);
        float[] f = new float[Bands];
        double tot = 1e-9;
        for (int b = 0; b < Bands; b++)
        {
            double p = 1e-10;
            for (int k = edge[b]; k < Math.Max(edge[b + 1], edge[b] + 1); k++)
                p += (re[k] * re[k] + im[k] * im[k]) / (N * N / 16.0);
            tot += p;
            f[b] = (float)(10 * Math.Log10(p));
        }
        float loud = (float)(10 * Math.Log10(tot));
        Level = loud;
        if (warm < 30) { floor = warm == 0 ? loud : floor + (loud - floor) * 0.2f; warm++; }
        else if (cap == null) floor += (loud - floor) * (loud < floor ? 0.2f : 0.005f);
        if (floor < -75) floor = -75;

        hist.Add(f);
        if (hist.Count > T) hist.RemoveAt(0);

        if (learning) { Learn(f, loud); return; }
        frame++;
        if (near != null && frame - nearAt > 15)
        {
            Toy n = near; near = null; nearScore = 0;
            if (nearAt - lastHit > 40 && Nearly != null) Nearly(n);
        }
        if (hist.Count < T || warm < 30) return;

        float peak = -200;
        foreach (float[] h in hist) { float l = Loud(h); if (l > peak) peak = l; }
        if (peak < floor + 8) { Score = 0; return; }
        float[] now = Patch(hist, 0);
        Toy winner = null; float best = 0, top = 0;
        foreach (Toy toy in Toys)
        {
            float m = Match(now, toy);
            top = Math.Max(top, m);
            if (m >= toy.Threshold - 0.12f && m > nearScore && frame >= toy.QuietUntil) { near = toy; nearScore = m; nearAt = frame; }
            // A toy is ignored until its own sound is over, but the others still count.
            if (m >= toy.Threshold && m > best && frame >= toy.QuietUntil) { best = m; winner = toy; }
        }
        Score = top;
        if (winner == null) return;
        near = null; nearScore = 0; lastHit = frame;
        winner.QuietUntil = frame + winner.CooldownFrames;
        if (Heard != null) Heard(winner);
    }

    static float Match(float[] patch, Toy toy)
    {
        float best = 0;
        foreach (float[] t in toy.Templates) best = Math.Max(best, Dot(patch, t));
        return best;
    }

    void Learn(float[] f, float loud)
    {
        if (learnDelay > 0) { learnDelay--; return; }
        if (cap == null)
        {
            if (loud > floor + 10)
            {
                cap = new List<float[]>();
                for (int i = Math.Max(0, hist.Count - 3); i < hist.Count; i++) cap.Add(hist[i]);
                quiet = 0; loudRun = 1;
            }
            return;
        }
        cap.Add(f);
        if (loud < floor + 6) quiet++; else { quiet = 0; loudRun++; }
        if (quiet < 30 && cap.Count < 250) return;
        List<float[]> got = cap; cap = null;
        if (loudRun < 7 || got.Count < T) return;       // too short: a tap or a click
        caps.Add(got);
        int n = caps.Count;
        if (n >= SamplesNeeded) Finish();
        if (SampleHeard != null) SampleHeard(n);
    }

    void Finish()
    {
        learning = false;
        List<float[]> ts = new List<float[]>();
        List<int> lengths = new List<int>();
        foreach (List<float[]> c in caps) { ts.Add(Patch(c, 0)); lengths.Add(c.Count - 30); }
        // How well does each press match the others? Forgive one odd press.
        List<float> scores = new List<float>();
        for (int i = 0; i < ts.Count; i++)
        {
            float best = 0;
            for (int j = 0; j < ts.Count; j++)
            {
                if (i == j) continue;
                for (int o = 0; o + T <= caps[i].Count; o++) best = Math.Max(best, Dot(ts[j], Patch(caps[i], o)));
            }
            scores.Add(best);
        }
        List<float> sorted = new List<float>(scores); sorted.Sort(); lengths.Sort();
        bool ok = sorted[1] >= 0.6f;
        Toy twin = null;
        if (ok)
        {
            if (sorted[0] < 0.6f) ts.RemoveAt(scores.IndexOf(sorted[0]));
            foreach (Toy other in Toys)
            {
                if (other == pupil) continue;
                int same = 0;
                foreach (float[] t in ts) if (Match(t, other) >= other.Threshold) same++;
                if (same * 2 > ts.Count) twin = other;
            }
            pupil.Templates = ts;
            float low = sorted[0] < 0.6f ? sorted[1] : sorted[0];
            pupil.AutoThreshold = Math.Max(0.6f, Math.Min(0.82f, low - 0.1f));
            pupil.CooldownFrames = Math.Max(40, Math.Min(240, lengths[lengths.Count / 2] + 5));
            pupil.QuietUntil = frame + 40;
        }
        if (LearnDone != null) LearnDone(pupil, ok, twin);
    }

    static float Loud(float[] f)
    {
        double t = 1e-12;
        foreach (float x in f) t += Math.Pow(10, x / 10);
        return (float)(10 * Math.Log10(t));
    }

    static float[] Patch(List<float[]> fr, int start)
    {
        float[] p = new float[T * Bands];
        float max = -200; int k = 0;
        for (int t = 0; t < T; t++) for (int b = 0; b < Bands; b++) { p[k] = fr[start + t][b]; if (p[k] > max) max = p[k]; k++; }
        double mean = 0;
        for (k = 0; k < p.Length; k++) { p[k] = Math.Max(p[k], max - 30); mean += p[k]; }
        mean /= p.Length;
        double e = 1e-9;
        for (k = 0; k < p.Length; k++) { p[k] -= (float)mean; e += p[k] * p[k]; }
        float g = (float)(1 / Math.Sqrt(e));
        for (k = 0; k < p.Length; k++) p[k] *= g;
        return p;
    }

    static float Dot(float[] a, float[] b)
    {
        float s = 0;
        for (int i = 0; i < a.Length && i < b.Length; i++) s += a[i] * b[i];
        return s;
    }

    static void Fft(float[] re, float[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { float t = re[i]; re[i] = re[j]; re[j] = t; t = im[i]; im[i] = im[j]; im[j] = t; }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double a = -2 * Math.PI / len;
            for (int k = 0; k < len / 2; k++)
            {
                float wr = (float)Math.Cos(a * k), wi = (float)Math.Sin(a * k);
                for (int i = k; i < n; i += len)
                {
                    int m = i + len / 2;
                    float xr = re[m] * wr - im[m] * wi, xi = re[m] * wi + im[m] * wr;
                    re[m] = re[i] - xr; im[m] = im[i] - xi; re[i] += xr; im[i] += xi;
                }
            }
        }
    }

    public static bool ValidTemplate(float[] t) { return t.Length == T * Bands; }
}

// ---------------------------------------------------------------- microphone
public class Mic
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct WaveFormat { public ushort tag, channels; public uint rate, bytesPerSec; public ushort align, bits, extra; }
    [StructLayout(LayoutKind.Sequential)]
    public struct WaveHdr { public IntPtr data; public uint length, recorded; public IntPtr user; public uint flags, loops; public IntPtr next, reserved; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 1)]
    public struct WaveInCaps
    {
        public ushort mid, pid; public uint ver;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string name;
        public uint formats; public ushort channels, reserved;
    }
    [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, uint dev, ref WaveFormat f, IntPtr cb, IntPtr inst, uint flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr hdr, int size);
    [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInGetNumDevs();
    [DllImport("winmm.dll", CharSet = CharSet.Unicode, EntryPoint = "waveInGetDevCapsW")]
    static extern int waveInGetDevCaps(IntPtr id, out WaveInCaps caps, int size);

    public static List<string> Names()
    {
        List<string> r = new List<string>();
        try
        {
            int n = waveInGetNumDevs();
            for (int i = 0; i < n; i++)
            {
                WaveInCaps c;
                r.Add(waveInGetDevCaps((IntPtr)i, out c, Marshal.SizeOf(typeof(WaveInCaps))) == 0 ? c.name : "Microphone " + (i + 1));
            }
        }
        catch (DllNotFoundException) { }
        return r;
    }

    public volatile string Device = "";     // empty = Windows default
    public volatile bool Paused;            // by the person
    public volatile bool Resting;           // by us, so the PC can sleep
    public volatile bool Working;
    volatile bool restart, quit;
    readonly ToyEngine eng;

    public Mic(ToyEngine e)
    {
        eng = e;
        Thread t = new Thread(Loop); t.IsBackground = true; t.Start();
    }
    public void Restart() { restart = true; }
    public void Quit() { quit = true; }

    void Loop()
    {
        while (!quit)
        {
            restart = false;
            try { if (!Paused && !Resting) Session(); } catch (Exception) { }
            Working = false; eng.Level = -90;
            for (int i = 0; i < 10 && !quit && !restart; i++) Thread.Sleep(100);
        }
    }

    void Session()
    {
        const int count = 8, samples = 800;          // 8 buffers of 50 ms
        uint dev = 0xFFFFFFFF;
        if (Device != "") { int i = Names().IndexOf(Device); if (i >= 0) dev = (uint)i; }
        WaveFormat f = new WaveFormat();
        f.tag = 1; f.channels = 1; f.rate = ToyEngine.Rate; f.bits = 16; f.align = 2; f.bytesPerSec = f.rate * 2;
        IntPtr h;
        if (waveInOpen(out h, dev, ref f, IntPtr.Zero, IntPtr.Zero, 0) != 0) return;
        int hs = Marshal.SizeOf(typeof(WaveHdr));
        IntPtr[] hdr = new IntPtr[count], dat = new IntPtr[count];
        try
        {
            for (int i = 0; i < count; i++)
            {
                dat[i] = Marshal.AllocHGlobal(samples * 2);
                hdr[i] = Marshal.AllocHGlobal(hs);
                WaveHdr w = new WaveHdr(); w.data = dat[i]; w.length = samples * 2;
                Marshal.StructureToPtr(w, hdr[i], false);
                if (waveInPrepareHeader(h, hdr[i], hs) != 0 || waveInAddBuffer(h, hdr[i], hs) != 0) return;
            }
            if (waveInStart(h) != 0) return;
            short[] s = new short[samples];
            int next = 0, idle = 0;
            while (!quit && !restart && !Paused && !Resting)
            {
                WaveHdr w = (WaveHdr)Marshal.PtrToStructure(hdr[next], typeof(WaveHdr));
                if ((w.flags & 1) == 0)
                {
                    Thread.Sleep(10);
                    if (++idle > 300) return;         // unplugged or asleep: reopen
                    continue;
                }
                idle = 0; Working = true;
                int n = (int)w.recorded / 2;
                Marshal.Copy(dat[next], s, 0, n);
                if (waveInAddBuffer(h, hdr[next], hs) != 0) return;
                next = (next + 1) % count;
                eng.Feed(s, n);
            }
        }
        finally
        {
            waveInReset(h);
            for (int i = 0; i < count; i++) if (hdr[i] != IntPtr.Zero) waveInUnprepareHeader(h, hdr[i], hs);
            waveInClose(h);
            for (int i = 0; i < count; i++)
            {
                if (hdr[i] != IntPtr.Zero) Marshal.FreeHGlobal(hdr[i]);
                if (dat[i] != IntPtr.Zero) Marshal.FreeHGlobal(dat[i]);
            }
        }
    }
}

// ---------------------------------------------------------------- settings
// Plain text, one "name=value" per line, in %LOCALAPPDATA%\CritterButton.
public class Settings
{
    static readonly string Base = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static readonly string Dir = Path.Combine(Base, "CritterButton");
    static readonly string FilePath = Path.Combine(Dir, "settings.txt");
    // The first version of this app only knew one frog. Bring it along.
    static readonly string OldPath = Path.Combine(Path.Combine(Base, "FrogButton"), "settings.txt");

    public List<Toy> Toys = new List<Toy>();
    public string Mic = "";
    public bool Rest = true;                // let the PC sleep
    public bool Migrated;

    public void Load()
    {
        if (File.Exists(FilePath))
        {
            Dictionary<string, string> d = Read(FilePath);
            Mic = Get(d, "mic", ""); Rest = Get(d, "rest", "1") != "0";
            int n = Int(Get(d, "toys", "0"), 0);
            for (int i = 0; i < n; i++) Toys.Add(ReadToy(d, "toy" + i + "."));
        }
        else if (File.Exists(OldPath))
        {
            Dictionary<string, string> d = Read(OldPath);
            Mic = Get(d, "mic", "");
            string f; if (d.TryGetValue("frog", out f)) d["sound"] = f;
            Toy t = ReadToy(d, ""); t.Name = "Frog"; Toys.Add(t);
            Migrated = true;
        }
        if (Toys.Count == 0) Toys.Add(new Toy());
    }

    public void Save()
    {
        List<string> l = new List<string>();
        l.Add("mic=" + Clean(Mic)); l.Add("rest=" + (Rest ? "1" : "0")); l.Add("toys=" + Toys.Count);
        for (int i = 0; i < Toys.Count; i++)
        {
            Toy t = Toys[i]; string p = "toy" + i + ".";
            StringBuilder sb = new StringBuilder();
            foreach (float[] f in t.Templates)
            {
                byte[] b = new byte[f.Length * 4]; Buffer.BlockCopy(f, 0, b, 0, b.Length);
                if (sb.Length > 0) sb.Append('|');
                sb.Append(Convert.ToBase64String(b));
            }
            l.Add(p + "name=" + Clean(t.Name)); l.Add(p + "action=" + t.Action);
            l.Add(p + "url=" + Clean(t.Url)); l.Add(p + "path=" + Clean(t.Path));
            l.Add(p + "key=" + t.Key); l.Add(p + "mods=" + t.Mods); l.Add(p + "sens=" + t.Sens);
            l.Add(p + "threshold=" + t.AutoThreshold.ToString(CultureInfo.InvariantCulture));
            l.Add(p + "cooldown=" + t.CooldownFrames); l.Add(p + "sound=" + sb);
        }
        Directory.CreateDirectory(Dir);
        File.WriteAllLines(FilePath, l.ToArray());
    }

    static Toy ReadToy(Dictionary<string, string> d, string p)
    {
        Toy t = new Toy();
        t.Name = Get(d, p + "name", t.Name); t.Action = Get(d, p + "action", t.Action);
        t.Url = Get(d, p + "url", ""); t.Path = Get(d, p + "path", "");
        t.Key = Get(d, p + "key", t.Key); t.Mods = Get(d, p + "mods", "");
        t.Sens = Math.Max(-5, Math.Min(5, Int(Get(d, p + "sens", "0"), 0)));
        t.CooldownFrames = Math.Max(20, Math.Min(300, Int(Get(d, p + "cooldown", "60"), 60)));
        float th;
        if (float.TryParse(Get(d, p + "threshold", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out th)) t.AutoThreshold = th;
        try
        {
            foreach (string s in Get(d, p + "sound", "").Split('|'))
            {
                if (s == "") continue;
                byte[] b = Convert.FromBase64String(s);
                float[] f = new float[b.Length / 4]; Buffer.BlockCopy(b, 0, f, 0, f.Length * 4);
                if (ToyEngine.ValidTemplate(f)) t.Templates.Add(f);
            }
        }
        catch (FormatException) { t.Templates.Clear(); }
        return t;
    }

    static Dictionary<string, string> Read(string file)
    {
        Dictionary<string, string> d = new Dictionary<string, string>();
        foreach (string line in File.ReadAllLines(file))
        {
            int i = line.IndexOf('=');
            if (i > 0) d[line.Substring(0, i)] = line.Substring(i + 1);
        }
        return d;
    }
    static string Get(Dictionary<string, string> d, string k, string def) { string v; return d.TryGetValue(k, out v) ? v : def; }
    static int Int(string s, int def) { int v; return int.TryParse(s, out v) ? v : def; }
    static string Clean(string s) { return s.Replace("\r", "").Replace("\n", " "); }
}

// ---------------------------------------------------------------- actions
public static class Actions
{
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    public static readonly string[] KeyNames;
    static readonly byte[] KeyCodes;
    static Actions()
    {
        List<string> n = new List<string>(); List<byte> c = new List<byte>();
        string[] sn = { "Play / Pause", "Next track", "Previous track", "Mute sound", "Volume up", "Volume down", "Print Screen",
            "Space", "Enter", "Escape", "Tab", "Backspace", "Delete", "Home", "End", "Page Up", "Page Down", "Up", "Down", "Left", "Right" };
        byte[] sc = { 0xB3, 0xB0, 0xB1, 0xAD, 0xAF, 0xAE, 0x2C, 0x20, 0x0D, 0x1B, 0x09, 0x08, 0x2E, 0x24, 0x23, 0x21, 0x22, 0x26, 0x28, 0x25, 0x27 };
        for (int i = 0; i < sn.Length; i++) { n.Add(sn[i]); c.Add(sc[i]); }
        for (char ch = 'A'; ch <= 'Z'; ch++) { n.Add(ch.ToString()); c.Add((byte)ch); }
        for (char ch = '0'; ch <= '9'; ch++) { n.Add(ch.ToString()); c.Add((byte)ch); }
        for (int i = 1; i <= 24; i++) { n.Add("F" + i); c.Add((byte)(0x6F + i)); }
        KeyNames = n.ToArray(); KeyCodes = c.ToArray();
    }

    public static string FixUrl(string u)
    {
        u = u.Trim();
        return u.Contains("://") || u.StartsWith("mailto:") ? u : "https://" + u;
    }

    // Returns an error message, or null when it worked.
    public static string Run(Toy t)
    {
        try
        {
            string kind = t.Action;
            if (kind == "web")
            {
                string u = t.Url.Trim();
                if (u == "") return "Type a web address first.";
                Process.Start(FixUrl(u));
            }
            else if (kind == "app")
            {
                string p = t.Path.Trim().Trim('"');
                if (p == "") return "Choose an app or file first.";
                if (!File.Exists(p) && !Directory.Exists(p)) return "Can't find " + p;
                ProcessStartInfo i = new ProcessStartInfo(p);
                i.UseShellExecute = true;
                if (File.Exists(p)) i.WorkingDirectory = Path.GetDirectoryName(p);
                Process.Start(i);
            }
            else
            {
                int k = Array.IndexOf(KeyNames, t.Key);
                if (k < 0) return "Choose a key first.";
                List<byte> v = new List<byte>();
                string m = t.Mods;
                if (m.Contains("C")) v.Add(0x11);
                if (m.Contains("A")) v.Add(0x12);
                if (m.Contains("S")) v.Add(0x10);
                if (m.Contains("W")) v.Add(0x5B);
                v.Add(KeyCodes[k]);
                foreach (byte b in v) keybd_event(b, 0, Ext(b), UIntPtr.Zero);
                v.Reverse();
                foreach (byte b in v) keybd_event(b, 0, Ext(b) | 2, UIntPtr.Zero);
            }
            return null;
        }
        catch (Exception e) { return e.Message; }
    }
    static uint Ext(byte b) { return (b >= 0x21 && b <= 0x2E) || b == 0x5B || b >= 0xAD ? 1u : 0u; }
}

// ---------------------------------------------------------------- letting the PC sleep
// Windows won't go to sleep while an app holds the microphone. So when nobody has been
// around for a while, let go of it, and pick it up again when they come back.
public static class Away
{
    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint size, time; }
    [StructLayout(LayoutKind.Sequential)] struct PowerStatus { public byte ac, battery, percent, saver; public uint life, full; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput i);
    [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus s);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
    [DllImport("powrprof.dll")] static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] static extern uint PowerReadACValueIndex(IntPtr root, IntPtr scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint PowerReadDCValueIndex(IntPtr root, IntPtr scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] static extern uint CallNtPowerInformation(int level, IntPtr input, uint inSize, out uint output, uint outSize);

    // Seconds since the mouse or keyboard was last used.
    public static double IdleSeconds()
    {
        LastInput i = new LastInput(); i.size = 8;
        return GetLastInputInfo(ref i) ? unchecked((uint)Environment.TickCount - i.time) / 1000.0 : 0;
    }

    // How long Windows is set to wait before sleeping. 0 means never.
    public static uint SleepSeconds()
    {
        IntPtr scheme;
        if (PowerGetActiveScheme(IntPtr.Zero, out scheme) != 0) return 0;
        try
        {
            Guid group = new Guid("238C9FA8-0AAD-41ED-83F4-97BE242C8F20"), setting = new Guid("29F6C1DB-86DA-48C5-9FDB-F2B67B1F44DA");
            PowerStatus p; uint v;
            bool battery = GetSystemPowerStatus(out p) && p.ac == 0;
            uint err = battery ? PowerReadDCValueIndex(IntPtr.Zero, scheme, ref group, ref setting, out v)
                               : PowerReadACValueIndex(IntPtr.Zero, scheme, ref group, ref setting, out v);
            return err == 0 ? v : 0;
        }
        finally { LocalFree(scheme); }
    }

    // True while something such as a video is keeping the screen on.
    public static bool ScreenInUse()
    {
        uint state;
        return CallNtPowerInformation(16, IntPtr.Zero, 0, out state, 4) == 0 && (state & 2) != 0;
    }

    public static bool ShouldRest(double idle, uint sleep, bool screenInUse)
    {
        return sleep > 0 && !screenInUse && idle >= Math.Min(600, sleep);
    }
}

// ---------------------------------------------------------------- start with Windows
// A plain shortcut in the person's own Startup folder, where they can see it and delete it.
public static class Startup
{
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLink
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, IntPtr data, uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int size);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int size);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int size);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out ushort key);
        void SetHotkey(ushort key);
        void GetShowCmd(out int cmd);
        void SetShowCmd(int cmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int size, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }

    public static string Shortcut { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Critter Button.lnk"); } }

    public static bool IsOn(string exe)
    {
        try
        {
            if (!File.Exists(Shortcut)) return false;
            object link = new ShellLink();
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Load(Shortcut, 0);
            StringBuilder p = new StringBuilder(1024);
            ((IShellLink)link).GetPath(p, p.Capacity, IntPtr.Zero, 0);
            return string.Equals(p.ToString(), exe, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception) { return false; }
    }

    public static void Set(string exe, bool on)
    {
        if (!on) { File.Delete(Shortcut); return; }
        object link = new ShellLink();
        IShellLink l = (IShellLink)link;
        l.SetPath(exe); l.SetArguments("--tray"); l.SetWorkingDirectory(Path.GetDirectoryName(exe)); l.SetDescription("Critter Button");
        ((System.Runtime.InteropServices.ComTypes.IPersistFile)link).Save(Shortcut, true);
    }
}

// ---------------------------------------------------------------- window
public class MainForm : Form
{
    readonly ToyEngine eng = new ToyEngine();
    readonly Settings set = new Settings();
    readonly Mic mic;
    readonly NotifyIcon tray = new NotifyIcon();
    readonly Label status = new Label(), hint = new Label();
    readonly Button teach = new Button(), test = new Button(), browse = new Button(), add = new Button(), remove = new Button();
    readonly RadioButton rWeb = new RadioButton(), rApp = new RadioButton(), rKey = new RadioButton();
    readonly TextBox name = new TextBox(), url = new TextBox(), path = new TextBox();
    readonly CheckBox cC = new CheckBox(), cA = new CheckBox(), cS = new CheckBox(), cW = new CheckBox(), boot = new CheckBox(), rest = new CheckBox();
    readonly ComboBox toys = new ComboBox(), key = new ComboBox(), dev = new ComboBox();
    readonly TrackBar sens = new TrackBar();
    readonly Panel meter = new Panel();
    readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer();
    readonly MenuItem pause;
    static readonly Color Sun = Color.FromArgb(245, 184, 46), Ink = Color.FromArgb(40, 44, 40), Leaf = Color.FromArgb(46, 125, 72);
    bool loading = true, exiting, trayTip, startHidden;
    int heard; Toy cur;
    string flash; DateTime flashUntil;

    public MainForm(bool hidden)
    {
        startHidden = hidden;
        set.Load();
        Text = "Critter Button"; Font = new Font("Segoe UI", 9.5f); BackColor = Color.White; ForeColor = Ink;
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None; ClientSize = new Size(480, 626);
        Icon = MakeIcon();

        Panel top = new Panel(); top.SetBounds(0, 0, 480, 92); top.BackColor = Sun; Controls.Add(top);
        status.SetBounds(20, 14, 440, 32); status.Font = new Font("Segoe UI", 14f, FontStyle.Bold); status.BackColor = Sun; status.UseMnemonic = false; status.AutoEllipsis = true;
        hint.SetBounds(22, 48, 440, 38); hint.BackColor = Sun; hint.UseMnemonic = false;
        top.Controls.Add(status); top.Controls.Add(hint);

        Head("1.  Pick a toy and teach me its sound", 106);
        toys.DropDownStyle = ComboBoxStyle.DropDownList; toys.SetBounds(20, 136, 236, 25); Controls.Add(toys);
        add.Text = "Add toy"; add.SetBounds(266, 134, 94, 29); Style(add, false); Controls.Add(add);
        remove.Text = "Remove"; remove.SetBounds(366, 134, 94, 29); Style(remove, false); Controls.Add(remove);
        Lab("Name", 20, 177, 60); name.SetBounds(80, 174, 176, 25); name.MaxLength = 30; Controls.Add(name);
        teach.SetBounds(266, 170, 194, 34); Style(teach, true); Controls.Add(teach);
        Lab("Mic level", 20, 216, 66);
        meter.SetBounds(90, 218, 370, 14); meter.BackColor = Color.FromArgb(232, 234, 230); Controls.Add(meter);

        Head("2.  Choose what this toy does", 248);
        Radio(rWeb, "Open a website", 276); url.SetBounds(180, 275, 280, 25); Controls.Add(url);
        Radio(rApp, "Open an app or file", 312); path.SetBounds(180, 311, 192, 25); Controls.Add(path);
        browse.Text = "Browse"; browse.SetBounds(380, 309, 80, 29); Style(browse, false); Controls.Add(browse);
        Radio(rKey, "Press a shortcut", 348);
        Check(cC, "Ctrl", 180, 348, 58); Check(cA, "Alt", 240, 348, 52); Check(cS, "Shift", 294, 348, 62); Check(cW, "Win", 358, 348, 60);
        key.DropDownStyle = ComboBoxStyle.DropDownList; key.SetBounds(180, 376, 192, 25); key.Items.AddRange(Actions.KeyNames); Controls.Add(key);
        Lab("Sensitivity", 20, 415, 150); Lab("Strict", 180, 415, 46); Lab("Eager", 414, 415, 50);
        sens.Minimum = -5; sens.Maximum = 5; sens.TickStyle = TickStyle.None; sens.AutoSize = false; sens.SetBounds(226, 412, 186, 28); Controls.Add(sens);
        test.Text = "Try it"; test.SetBounds(20, 444, 150, 34); Style(test, false); Controls.Add(test);

        Head("Settings", 496);
        Lab("Microphone", 20, 527, 150);
        dev.DropDownStyle = ComboBoxStyle.DropDownList; dev.SetBounds(180, 524, 280, 25); Controls.Add(dev);
        Check(boot, "Start with Windows", 20, 560, 158);
        Check(rest, "Let my PC sleep when I'm away", 180, 560, 280);
        Label priv = new Label(); priv.Text = "Sound is checked on this PC only. Nothing is recorded or sent."; priv.ForeColor = Color.FromArgb(95, 100, 95);
        priv.SetBounds(20, 592, 440, 22); Controls.Add(priv);

        foreach (Toy t in set.Toys) toys.Items.Add(t);
        toys.SelectedIndex = 0; ShowToy();
        FillMics();
        boot.Checked = Startup.IsOn(Application.ExecutablePath);
        rest.Checked = set.Rest;

        toys.SelectedIndexChanged += delegate { if (!loading) { eng.CancelLearning(); flash = null; ShowToy(); } };
        add.Click += delegate { AddToy(); };
        remove.Click += delegate { RemoveToy(); };
        name.TextChanged += delegate { Changed(); };
        name.Leave += delegate { Relabel(); };
        EventHandler ch = delegate { Changed(); };
        rWeb.CheckedChanged += ch; rApp.CheckedChanged += ch; rKey.CheckedChanged += ch;
        url.TextChanged += ch; path.TextChanged += ch; key.SelectedIndexChanged += ch; sens.ValueChanged += ch;
        cC.CheckedChanged += ch; cA.CheckedChanged += ch; cS.CheckedChanged += ch; cW.CheckedChanged += ch;
        // Touching a row picks that row.
        url.MouseDown += delegate { rWeb.Checked = true; }; path.MouseDown += delegate { rApp.Checked = true; };
        key.DropDown += delegate { rKey.Checked = true; };
        foreach (CheckBox c in new CheckBox[] { cC, cA, cS, cW }) c.Click += delegate { rKey.Checked = true; };
        dev.DropDown += delegate { FillMics(); };
        dev.SelectionChangeCommitted += delegate { set.Mic = dev.SelectedIndex <= 0 ? "" : (string)dev.SelectedItem; Save(); mic.Device = set.Mic; mic.Restart(); };
        browse.Click += delegate { Browse(); };
        test.Click += delegate { Fire(cur, "Tried it"); };
        teach.Click += delegate { heard = 0; if (eng.Learning) eng.CancelLearning(); else { flash = null; eng.StartLearning(cur); } };
        boot.CheckedChanged += delegate { SetBoot(); };
        rest.CheckedChanged += delegate { set.Rest = rest.Checked; Save(); };
        meter.Paint += PaintMeter;

        eng.Heard = delegate(Toy t) { Ui(delegate { lastToy = DateTime.UtcNow; Fire(t, "Heard " + t + "!"); }); };
        eng.Nearly = delegate(Toy t) { Ui(delegate { Flash("Almost heard " + t + ". Try more Eager?"); }); };
        eng.SampleHeard = delegate(int n) { Ui(delegate { heard = n; }); };
        eng.LearnDone = delegate(Toy t, bool ok, Toy twin) { Ui(delegate {
            if (!ok) { Flash("Those didn't sound alike. Try again."); return; }
            Save();
            if (twin != null) Flash("Learned, but it sounds just like " + twin); else Flash("Got it! Now press " + t + "."); }); };

        pause = new MenuItem("Pause listening", delegate { mic.Paused = !mic.Paused; pause.Checked = mic.Paused; mic.Restart(); });
        tray.Icon = Icon; tray.Text = "Critter Button"; tray.Visible = true;
        tray.ContextMenu = new ContextMenu(new MenuItem[] {
            new MenuItem("Open settings", delegate { ShowMe(); }), pause, new MenuItem("-"),
            new MenuItem("Exit", delegate { exiting = true; Close(); }) });
        tray.DoubleClick += delegate { ShowMe(); };

        loading = false; Save();
        IntPtr force = Handle;                 // so other threads can post to the window
        mic = new Mic(eng); mic.Device = set.Mic; mic.Restart();
        tick.Interval = 60; tick.Tick += delegate { Refresh2(); }; tick.Start();
        away.Interval = 1000; away.Tick += delegate { CheckAway(); }; away.Start();
        Refresh2();
    }

    readonly System.Windows.Forms.Timer away = new System.Windows.Forms.Timer();
    DateTime lastToy = DateTime.UtcNow;
    void CheckAway()
    {
        bool r = false;
        try
        {
            // Pressing a toy counts as being here.
            double idle = Math.Min(Away.IdleSeconds(), Math.Max(0, (DateTime.UtcNow - lastToy).TotalSeconds));
            if (set.Rest && !eng.Learning && idle >= 30) r = Away.ShouldRest(idle, Away.SleepSeconds(), Away.ScreenInUse());
        }
        catch (Exception) { }
        if (r == mic.Resting) return;
        mic.Resting = r;
        if (!r) mic.Restart();
    }

    // ---- toys
    void ShowToy()
    {
        bool was = loading; loading = true;
        cur = (Toy)toys.SelectedItem;
        name.Text = cur.Name; url.Text = cur.Url; path.Text = cur.Path; sens.Value = cur.Sens;
        rWeb.Checked = cur.Action == "web"; rApp.Checked = cur.Action == "app"; rKey.Checked = cur.Action == "key";
        key.SelectedItem = cur.Key; if (key.SelectedIndex < 0) key.SelectedIndex = 0;
        cC.Checked = cur.Mods.Contains("C"); cA.Checked = cur.Mods.Contains("A"); cS.Checked = cur.Mods.Contains("S"); cW.Checked = cur.Mods.Contains("W");
        loading = was;
    }

    void Changed()
    {
        if (loading) return;
        cur.Name = name.Text;
        cur.Action = rWeb.Checked ? "web" : rApp.Checked ? "app" : "key";
        cur.Url = url.Text; cur.Path = path.Text; cur.Key = (string)key.SelectedItem; cur.Sens = sens.Value;
        cur.Mods = (cC.Checked ? "C" : "") + (cA.Checked ? "A" : "") + (cS.Checked ? "S" : "") + (cW.Checked ? "W" : "");
        Save();
    }

    void Save()
    {
        eng.Toys = set.Toys.ToArray();
        try { set.Save(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    void AddToy()
    {
        eng.CancelLearning();
        Toy t = new Toy(); t.Name = "Toy " + (set.Toys.Count + 1);
        set.Toys.Add(t); Relist(t); Save();
        name.Focus(); name.SelectAll();
    }

    void RemoveToy()
    {
        if (MessageBox.Show(this, "Remove " + cur + " and forget its sound?", "Critter Button", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        DropToy();
    }

    void DropToy()
    {
        eng.CancelLearning(); flash = null;
        set.Toys.Remove(cur);
        if (set.Toys.Count == 0) set.Toys.Add(new Toy());     // always leave one to teach
        Relist(set.Toys[0]); Save();
    }

    void Relabel() { if (!toys.IsDisposed) Relist(cur); }

    void Relist(Toy pick)                     // refill the list, which also refreshes names
    {
        loading = true;
        toys.Items.Clear();
        foreach (Toy t in set.Toys) toys.Items.Add(t);
        toys.SelectedItem = pick;
        ShowToy();
        loading = false;
    }

    // ---- window
    protected override void SetVisibleCore(bool v) { if (startHidden) { v = false; startHidden = false; } base.SetVisibleCore(v); }
    bool opening;
    void ShowMe()
    {
        opening = true;                        // don't mistake the restore for a minimize
        try { WindowState = FormWindowState.Normal; Show(); WindowState = FormWindowState.Normal; Activate(); }
        finally { opening = false; }
    }
    void Ui(MethodInvoker f) { try { if (!IsDisposed) BeginInvoke(f); } catch (InvalidOperationException) { } }
    void Flash(string s) { flash = s; flashUntil = DateTime.Now.AddSeconds(3); }

    void Fire(Toy t, string msg)
    {
        string err = Actions.Run(t);
        Flash(err == null ? msg : err);
        if (err != null && !Visible) tray.ShowBalloonTip(4000, t.ToString(), err, ToolTipIcon.Warning);
    }

    void Refresh2()
    {
        if (!Visible) return;
        string s, h;
        string tt = eng.Learning ? "Cancel" : cur.Trained ? "Teach again" : "Teach its sound";
        if (teach.Text != tt) teach.Text = tt;
        int trained = 0; foreach (Toy t in set.Toys) if (t.Trained) trained++;
        if (mic.Paused) { s = "Paused"; h = "Right-click the critter icon by the clock to resume."; }
        else if (mic.Resting) { s = "Resting until you're back"; h = "Move the mouse or press a key to start listening again."; }
        else if (!mic.Working) { s = "Can't hear a microphone"; h = "Plug one in or pick another below. Also check Windows\nSettings > Privacy > Microphone > let desktop apps use it."; }
        else if (eng.Learning)
        {
            s = "Press " + cur + "  (" + heard + " of " + ToyEngine.SamplesNeeded + ")";
            h = "Wait for each sound to finish, then press again.\nKeep it as far from the mic as it will normally sit.";
        }
        else if (!cur.Trained) { s = "Let's meet " + cur; h = "Click \"Teach its sound\", then press the toy " + ToyEngine.SamplesNeeded + " times."; }
        else { s = trained == 1 ? "Listening for " + cur : "Listening for " + trained + " toys"; h = "Minimize or close this window and it keeps listening\nfrom the critter icon by the clock."; }
        if (flash != null && !eng.Learning) { if (DateTime.Now < flashUntil) s = flash; else flash = null; }
        if (status.Text != s) status.Text = s;
        if (hint.Text != h) hint.Text = h;
        meter.Invalidate();
    }

    void PaintMeter(object o, PaintEventArgs e)
    {
        float v = Math.Max(0, Math.Min(1, (eng.Level + 75) / 65f));
        using (SolidBrush b = new SolidBrush(Leaf)) e.Graphics.FillRectangle(b, 0, 0, v * meter.Width, meter.Height);
    }

    void Browse()
    {
        rApp.Checked = true;
        using (OpenFileDialog d = new OpenFileDialog())
        {
            d.Title = "Choose an app, shortcut or file"; d.Filter = "Apps and shortcuts|*.exe;*.lnk;*.url;*.bat|All files|*.*";
            d.DereferenceLinks = false;
            string sm = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), "Programs");
            if (Directory.Exists(sm)) d.InitialDirectory = sm;
            if (d.ShowDialog(this) == DialogResult.OK) path.Text = d.FileName;
        }
    }

    bool undoing;
    void SetBoot()
    {
        if (undoing) return;
        try { Startup.Set(Application.ExecutablePath, boot.Checked); }
        catch (Exception e)
        {
            undoing = true; boot.Checked = !boot.Checked; undoing = false;
            MessageBox.Show(this, "Windows or your security software didn't allow that change:\n\n" + e.Message, "Start with Windows");
        }
    }

    void FillMics()
    {
        dev.Items.Clear(); dev.Items.Add("Windows default");
        foreach (string n in Mic.Names()) dev.Items.Add(n);
        int i = set.Mic == "" ? 0 : dev.Items.IndexOf(set.Mic);
        dev.SelectedIndex = i < 0 ? 0 : i;
    }

    void ToTray()
    {
        Hide(); eng.CancelLearning();
        if (!trayTip) { trayTip = true; tray.ShowBalloonTip(3000, "Still listening", "Double-click the critter icon to open, right-click to pause or exit.", ToolTipIcon.None); }
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!loading && !opening && WindowState == FormWindowState.Minimized) ToTray();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!exiting && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true; ToTray();
            return;
        }
        tray.Visible = false; mic.Quit();
        base.OnFormClosing(e);
    }

    void Head(string t, int y) { Label l = new Label(); l.Text = t; l.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold); l.SetBounds(18, y, 440, 24); Controls.Add(l); }
    void Lab(string t, int x, int y, int w) { Label l = new Label(); l.Text = t; l.SetBounds(x, y, w, 22); Controls.Add(l); }
    void Radio(RadioButton r, string t, int y) { r.Text = t; r.SetBounds(20, y, 158, 24); Controls.Add(r); }
    void Check(CheckBox c, string t, int x, int y, int w) { c.Text = t; c.SetBounds(x, y, w, 24); Controls.Add(c); }
    void Style(Button b, bool main)
    {
        b.FlatStyle = FlatStyle.Flat; b.FlatAppearance.BorderColor = Leaf;
        b.BackColor = main ? Leaf : Color.White; b.ForeColor = main ? Color.White : Leaf;
    }

    static Icon MakeIcon()
    {
        using (Bitmap b = new Bitmap(32, 32))
        {
            using (Graphics g = Graphics.FromImage(b))
            using (SolidBrush y = new SolidBrush(Sun)) using (SolidBrush k = new SolidBrush(Ink)) using (Pen p = new Pen(Ink, 2))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(y, 2, 3, 12, 12); g.FillEllipse(y, 18, 3, 12, 12); g.FillEllipse(y, 1, 8, 30, 21);
                g.FillEllipse(k, 5, 6, 6, 6); g.FillEllipse(k, 21, 6, 6, 6);
                g.DrawArc(p, 8, 12, 16, 11, 20, 140);
            }
            return Icon.FromHandle(b.GetHicon());
        }
    }
}

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        bool mine;
        using (Mutex m = new Mutex(true, "CritterButton.SingleInstance", out mine))
        {
            if (!mine && Array.IndexOf(args, "--tray") >= 0) return;
            if (!mine) { MessageBox.Show("Critter Button is already running. Look for its icon by the clock (it may be under the ^ arrow).", "Critter Button"); return; }
            if (Process.GetProcessesByName("FrogButton").Length > 0)
                MessageBox.Show("Frog Button, the older version of this app, is still running. Right-click its icon by the clock and choose Exit, or both will react to your toy.", "Critter Button");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            MainForm f = new MainForm(Array.IndexOf(args, "--tray") >= 0);
            Application.Run(f);
        }
    }
}

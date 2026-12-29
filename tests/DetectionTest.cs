// Feeds made-up toy sounds through the real listening code. No microphone needed.
using System;
using System.Collections.Generic;

static class DetectionTest
{
    const int SR = 16000;
    static readonly Random R = new Random(7);
    static double U(double a, double b) { return a + (b - a) * R.NextDouble(); }
    static double G() { return Math.Sqrt(-2 * Math.Log(1 - R.NextDouble())) * Math.Cos(2 * Math.PI * R.NextDouble()); }
    static double[] Hush(double s) { return new double[(int)(s * SR)]; }
    static double[] Join(params double[][] p) { List<double> l = new List<double>(); foreach (double[] x in p) l.AddRange(x); return l.ToArray(); }

    static double[] Tone(double f0, double f1, double d, params double[] harm)
    {
        int n = (int)(d * SR); double[] o = new double[n]; double ph = 0;
        for (int i = 0; i < n; i++)
        {
            ph += 2 * Math.PI * (f0 + (f1 - f0) * i / n) / SR;
            double v = 0; for (int h = 0; h < harm.Length; h++) v += harm[h] * Math.Sin(ph * (h + 1));
            o[i] = v * Math.Min(1, Math.Min(i, n - i) / 200.0);
        }
        return o;
    }
    static double[] Sound(string toy)
    {
        if (toy == "coqui") return Join(Tone(1300, 1320, .1, 1, .2), Hush(.06), Tone(1900, 2500, .18, 1, .2));
        if (toy == "seagull") return Join(Tone(700, 950, .12, .3, 1, .8, .5, .3), Tone(950, 650, .25, .3, 1, .8, .5, .3));
        if (toy == "duck") return Join(Tone(480, 420, .12, .3, .5, 1, .9, .6, .3), Hush(.05), Tone(470, 400, .15, .3, .5, 1, .9, .6, .3));
        if (toy == "pig") { double[] s = Tone(150, 170, .4, .1, .3, .5, .7, 1, .9, .7, .4); for (int i = 0; i < s.Length; i++) s[i] = s[i] * .6 + G() * .15; return s; }
        double[] c = Tone(1100, 1500, .5, 1, .3); for (int i = 0; i < c.Length; i++) if (i / 290 % 2 == 0) c[i] = 0; return c;  // toad
    }
    static double[] Press(string toy)
    {
        double[] s = Join(Hush(U(.02, .04)), Sound(toy), Hush(U(1.6, 2.2)));
        double click = U(.2, .7), vol = U(.18, .32);
        for (int i = 0; i < s.Length; i++) s[i] = s[i] * vol + (i < 160 ? G() * click * vol * Math.Exp(-i / 30.0) : 0);
        return s;
    }
    static double[] Overlap(double[] a, double[] b, double gap)
    {
        int g = (int)(gap * SR); double[] o = new double[Math.Max(a.Length, g + b.Length)];
        for (int i = 0; i < a.Length; i++) o[i] += a[i];
        for (int i = 0; i < b.Length; i++) o[g + i] += b[i];
        return o;
    }
    static void Feed(ToyEngine e, double[] x, double noise)
    {
        short[] b = new short[800];
        for (int i = 0; i + 800 <= x.Length; i += 800)
        {
            for (int j = 0; j < 800; j++) b[j] = (short)(Math.Max(-1, Math.Min(1, x[i + j] + G() * noise)) * 32767);
            e.Feed(b, 800);
        }
    }
    static int bad;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); if (!ok) bad++; }

    static int Main()
    {
        string[] kinds = { "coqui", "seagull", "duck", "pig", "toad" };
        ToyEngine e = new ToyEngine();
        List<Toy> all = new List<Toy>(); Toy last = null; int hits = 0; bool learned = false; Toy twin = null;
        e.Heard = delegate(Toy t) { last = t; hits++; };
        e.LearnDone = delegate(Toy t, bool ok, Toy tw) { learned = ok; twin = tw; };
        Feed(e, Hush(3), .002);
        foreach (string k in kinds)
        {
            Toy t = new Toy(); t.Name = k; all.Add(t); e.Toys = all.ToArray();
            learned = false; e.StartLearning(t); Feed(e, Hush(1.5), .002);
            for (int i = 0; i < 6; i++) Feed(e, Press(k), .002);
            Check(learned && twin == null, "learns " + k + " (threshold " + t.Threshold.ToString("0.00") + ")");
        }
        foreach (double noise in new double[] { .002, .015 })
            foreach (string k in kinds)
            {
                int right = 0; hits = 0;
                for (int i = 0; i < 20; i++) { last = null; Feed(e, Press(k), noise); if (last != null && last.Name == k) right++; }
                Check(right >= 19 && hits <= 20, k + " heard as itself " + right + "/20, noise " + noise);
            }
        // Someone talking while a toy is taught makes its sound seem longer than it is.
        // That must not make the app deaf to the other toys.
        foreach (Toy t in all) t.CooldownFrames = 220;
        Feed(e, Hush(5), .002);
        foreach (double gap in new double[] { .6, .8, 1.0, 1.5, 2.5 })
        {
            List<string> got = new List<string>(); Action<Toy> was = e.Heard;
            e.Heard = delegate(Toy t) { got.Add(t.Name); };
            int right = 0;
            for (int i = 0; i < 20; i++)
            {
                string a = i % 2 == 0 ? "seagull" : "coqui", b = i % 2 == 0 ? "coqui" : "seagull";
                got.Clear(); Feed(e, Overlap(Press(a), Press(b), gap), .002); Feed(e, Hush(4), .002);
                if (got.Count == 2 && got[0] == a && got[1] == b) right++;
            }
            e.Heard = was;
            Check(right >= 18, "two toys pressed " + gap + " s apart, both heard " + right + "/20");
        }
        hits = 0;
        for (int i = 0; i < 400; i++) { double[] c = Hush(U(.08, .3)); for (int j = 0; j < 600; j++) c[j] = G() * .3 * Math.Exp(-j / 60.0); Feed(e, c, .002); }
        Check(hits == 0, "ignores typing (" + hits + " false)");
        hits = 0;
        for (int i = 0; i < 200; i++) Feed(e, Tone(U(300, 2200), U(300, 2200), U(.1, .6), .15, .05, .03), .002);
        Check(hits <= 2, "ignores random tones (" + hits + " false)");
        Toy copy = new Toy(); copy.Name = "second duck"; all.Add(copy); e.Toys = all.ToArray();
        e.StartLearning(copy); Feed(e, Hush(1.5), .002); for (int i = 0; i < 6; i++) Feed(e, Press("duck"), .002);
        Check(twin != null && twin.Name == "duck", "notices two toys that sound the same");
        Console.WriteLine(bad == 0 ? "All good" : bad + " failed");
        return bad;
    }
}

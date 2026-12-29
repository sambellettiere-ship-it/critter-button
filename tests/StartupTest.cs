// Tries the parts that talk to Windows for real. Windows only.
// Expects the plugged-in sleep time to be set to 7 minutes first.
using System;
using System.IO;

static class StartupTest
{
    static int Main()
    {
        string exe = Path.GetFullPath("CritterButton.exe");
        bool before = Startup.IsOn(exe);
        Startup.Set(exe, true);
        bool on = File.Exists(Startup.Shortcut) && Startup.IsOn(exe), other = Startup.IsOn(@"C:\somewhere\else.exe");
        Startup.Set(exe, false);
        bool off = !File.Exists(Startup.Shortcut) && !Startup.IsOn(exe);
        Console.WriteLine("before=" + before + " on=" + on + " other=" + other + " off=" + off);
        uint sleep = Away.SleepSeconds(); double idle = Away.IdleSeconds();
        Console.WriteLine("sleep=" + sleep + " idle=" + (int)idle + " screenInUse=" + Away.ScreenInUse());
        bool rests = Away.ShouldRest(421, 420, false) && Away.ShouldRest(601, 3600, false)
            && !Away.ShouldRest(300, 420, false) && !Away.ShouldRest(99999, 0, false) && !Away.ShouldRest(99999, 420, true);
        Console.WriteLine("rest rules ok=" + rests);
        if (sleep != 420 || idle < 0 || !rests) return 1;
        return !before && on && !other && off ? 0 : 1;
    }
}

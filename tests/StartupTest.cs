// Turns "Start with Windows" on and off for real. Windows only.
using System;
using System.IO;

static class StartupTest
{
    static int Main()
    {
        string exe = Path.GetFullPath("CritterButton.exe");
        bool before = Startup.IsOn(exe);
        Startup.Set(exe, true);
        bool on = File.Exists(Startup.Shortcut) && Startup.IsOn(exe), other = Startup.IsOn(@"C:\\somewhere\\else.exe");
        Startup.Set(exe, false);
        bool off = !File.Exists(Startup.Shortcut) && !Startup.IsOn(exe);
        Console.WriteLine("before=" + before + " on=" + on + " other=" + other + " off=" + off);
        return !before && on && !other && off ? 0 : 1;
    }
}

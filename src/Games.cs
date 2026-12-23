using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace ArctisSlim
{
    /// <summary>Which profile belongs to which program. One registry value per program: "cs2.exe" = "Competitive".</summary>
    public static class Games
    {
        static string Key { get { return Options.Root + @"\Games"; } }

        public static bool Any { get { using (var k = Registry.CurrentUser.OpenSubKey(Key)) return k != null && k.ValueCount > 0; } }

        /// <summary>The profile for a program, or null.</summary>
        public static string ProfileFor(string program)
        {
            if (string.IsNullOrEmpty(program)) return null;
            string p; using (var k = Registry.CurrentUser.OpenSubKey(Key)) p = k == null ? null : k.GetValue(program) as string;
            return p == null ? null : Array.Find(Profiles.Names(), delegate(string x) { return Same(x, p); });
        }

        /// <summary>Gives a program a profile, or none if that is null. A program has at most one.</summary>
        public static void Assign(string program, string profile)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(Key)) if (profile == null) k.DeleteValue(program, false); else k.SetValue(program.ToLowerInvariant(), profile);
        }

        public static string[] Of(string profile)
        {
            var r = new List<string>();
            using (var k = Registry.CurrentUser.OpenSubKey(Key)) if (k != null) foreach (string n in k.GetValueNames()) if (Same(k.GetValue(n) as string, profile)) r.Add(n);
            r.Sort(StringComparer.OrdinalIgnoreCase); return r.ToArray();
        }

        internal static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }

    /// <summary>
    /// Decides when to switch: to the profile of a game when the game comes to the front, and back when that game ends.
    /// Leaving the game for a moment changes nothing, and a profile chosen by hand in between stays.
    /// </summary>
    public sealed class GameFollower
    {
        readonly Func<string, string> profileFor; readonly Func<string> current; readonly Action<string, bool> use;
        int game; string playing, before;
        /// <summary>Gets the profile to return to and the one of the game, or two nulls when the game has ended. For a PC that is shut down in between.</summary>
        public Action<string, string> Remember = delegate { };

        /// <summary><paramref name="use"/> gets the profile and whether to store it in the base station. For a game it is not stored.</summary>
        public GameFollower(Func<string, string> profileFor, Func<string> current, Action<string, bool> use) { this.profileFor = profileFor; this.current = current; this.use = use; }

        /// <summary>A program came to the front. True means its end has to be reported with <see cref="Ended"/>.</summary>
        public bool Front(int process, string program)
        {
            if (process == game) return false;
            string want = profileFor(program); if (want == null) return false;
            string now = current(); if (game == 0 || !Games.Same(now, playing)) before = now;
            game = process; playing = want; Remember(before, want); if (!Games.Same(now, want)) use(want, false);
            return true;
        }

        public void Ended(int process)
        {
            if (process != game) return;
            string back = before, was = playing; game = 0; before = playing = null; Remember(null, null);
            if (back != null && !Games.Same(back, was) && Games.Same(current(), was)) use(back, true);
        }
    }

    /// <summary>Decides when the headset battery deserves a warning: once at one bar and once more when it is empty.</summary>
    public sealed class BatteryWarning
    {
        int warned = 5;

        /// <summary>The text of a warning that is due now, or null.</summary>
        public string Next(Status s)
        {
            if (!s.HeadsetOn || s.Battery < 0) return null;
            if (s.Battery >= 2) { warned = 5; return null; }
            if (s.Battery >= warned) return null;
            warned = s.Battery;
            return (s.Battery == 0 ? "It is almost empty. " : "One of four bars is left. ") + (!s.SpareInCharger ? "There is no battery in the charger." : s.Spare == 4 ? "The spare battery is full." : "The spare battery has " + s.Spare + " of 4 bars.");
        }

        /// <summary>A short line for the icon in the notification area.</summary>
        public static string Line(Status s)
        {
            if (!s.StationFound) return "Base station not found";
            string spare = s.SpareInCharger ? ", spare " + s.Spare + " of 4" : "";
            return !s.HeadsetOn || s.Battery < 0 ? "Headset is off" + spare : "Battery " + s.Battery + " of 4" + spare;
        }
    }
}

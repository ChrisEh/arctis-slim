using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ArctisSlim
{
    /// <summary>
    /// Named sets of headset and DTS settings, one registry value each, written like the command line: "sidetone=5 limiter=1".
    /// Windows volumes are left out on purpose: switching a profile must not make anything louder.
    /// </summary>
    public static class Profiles
    {
        public const int MaxName = 40;
        static string Key { get { return Options.Root + @"\Profiles"; } }

        public static readonly Adjustable[] Covered = Cover();
        static Adjustable[] Cover() { var a = new List<Adjustable>(Setting.All); a.AddRange(DtsSetting.All); return a.ToArray(); }

        public static string[] Names()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Key))
            {
                if (k == null) return new string[0];
                var n = k.GetValueNames(); Array.Sort(n, StringComparer.CurrentCultureIgnoreCase); return n;
            }
        }

        /// <summary>The profile that was applied last, or null. The settings may have been changed since.</summary>
        public static string Active
        {
            get
            {
                string n; using (var k = Registry.CurrentUser.OpenSubKey(Options.Root)) n = k == null ? null : k.GetValue("Profile") as string;
                return Array.Find(Names(), delegate(string x) { return string.Equals(x, n, StringComparison.OrdinalIgnoreCase); });   // in its own spelling
            }
            set { using (var k = Registry.CurrentUser.CreateSubKey(Options.Root)) if (value == null) k.DeleteValue("Profile", false); else k.SetValue("Profile", value); }
        }

        public static Dictionary<Adjustable, int> Load(string name)
        {
            using (var k = Registry.CurrentUser.OpenSubKey(Key)) { string t = k == null ? null : k.GetValue(name) as string; return t == null ? null : Parse(t); }
        }

        public static void Save(string name, Dictionary<Adjustable, int> values)
        {
            string problem = Problem(name, name); if (problem != null) throw new ArgumentException(problem);
            using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue(name, Write(values));
        }

        public static void Rename(string from, string to)
        {
            var v = Load(from); if (v == null || from == to) return;
            string[] games = Games.Of(from); bool active = string.Equals(Active, from, StringComparison.OrdinalIgnoreCase), same = string.Equals(from, to, StringComparison.OrdinalIgnoreCase);
            if (same) Delete(from);   // the registry ignores case, so the old spelling has to go first
            Save(to, v); if (!same) Delete(from);
            if (active) Active = to; foreach (string g in games) Games.Assign(g, to);
        }

        public static void Delete(string name)
        {
            bool active = string.Equals(Active, name, StringComparison.OrdinalIgnoreCase);
            using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.DeleteValue(name, false);
            if (active) Active = null; foreach (string g in Games.Of(name)) Games.Assign(g, null);
        }

        /// <summary>Stores one changed setting in the active profile. That is how profiles save themselves.</summary>
        public static void Keep(Adjustable x, int value)
        {
            string name = Active; if (name == null || Array.IndexOf(Covered, x) < 0) return;
            var v = Load(name); int old; if (v.TryGetValue(x, out old) && old == value) return;
            v[x] = value; Save(name, v);
        }

        /// <summary>Why a name cannot be used, or null. <paramref name="own"/> is the profile that may keep its name.</summary>
        public static string Problem(string name, string own)
        {
            if (string.IsNullOrEmpty(name) || name.Trim() != name) return "Enter a name.";
            if (name.Length > MaxName) return "Use at most " + MaxName + " characters.";
            foreach (char c in name) if (char.IsControl(c)) return "Use only visible characters.";
            if (!string.Equals(name, own, StringComparison.OrdinalIgnoreCase) && Load(name) != null) return "There is already a profile with this name.";
            return null;
        }

        /// <summary>The name itself, or with a number if it is taken.</summary>
        public static string Unique(string name)
        {
            name = (name ?? "").Trim(); if (name.Length == 0) name = "Profile"; if (name.Length > MaxName - 4) name = name.Substring(0, MaxName - 4).Trim();
            if (Load(name) == null) return name;
            string n; name = Regex.Replace(name, @" \d{1,3}$", ""); int i = 2; do n = name + " " + i++; while (Load(n) != null);   // "Night 2" is followed by "Night 3"
            return n;
        }

        public static string Write(Dictionary<Adjustable, int> values)
        {
            var s = new StringBuilder(); int v;
            foreach (var x in Covered) if (values.TryGetValue(x, out v) && x.Accepts(v)) s.Append(s.Length == 0 ? "" : " ").Append(x.Key).Append('=').Append(v);
            return s.ToString();
        }

        /// <summary>Entries that are unknown or out of range are left out, so a damaged profile can do no harm.</summary>
        public static Dictionary<Adjustable, int> Parse(string text)
        {
            var r = new Dictionary<Adjustable, int>();
            foreach (string part in text.Split(' '))
            {
                var p = part.Split('='); int v; if (p.Length != 2 || !int.TryParse(p[1], out v)) continue;
                var x = Array.Find(Covered, delegate(Adjustable a) { return a.Key == p[0]; });
                if (x != null && x.Accepts(v)) r[x] = v;
            }
            return r;
        }

        /// <summary>
        /// Applies a profile without a window. Sends only what differs. Returns a problem or null. Without <paramref name="store"/> the
        /// base station forgets the values when it loses power, which spares its memory when games switch profiles all day.
        /// </summary>
        public static string Apply(string name, bool store = true)
        {
            var p = Load(name); if (p == null) return "There is no profile named \"" + name + "\".";
            var s = Headset.ReadStatus(false); if (s.Settings == null) return "The base station did not answer.";
            var d = Dts.Read(); bool station = false; string problem = null;
            foreach (var x in p)
            {
                var own = x.Key as Setting; if (own == null && d == null) continue;   // no DTS driver on this PC
                if ((own != null ? s.Get(own) : d[(DtsSetting)x.Key]) == x.Value) continue;
                station |= own != null;
                if (x.Key.Write(x.Value) != x.Value) problem = "Not every setting was confirmed.";
            }
            if (station && store && !Headset.Save()) problem = "The settings could not be saved in the base station.";
            Active = name; return problem;
        }
    }
}

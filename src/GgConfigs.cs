using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace ArctisSlim
{
    /// <summary>One headset configuration made in SteelSeries GG.</summary>
    public sealed class GgConfig
    {
        public string Name; public readonly Dictionary<Adjustable, int> Values = new Dictionary<Adjustable, int>();
        /// <summary>GG lets people draw their own equalizer curve. How to send one is not known, so it is not imported.</summary>
        public bool OwnCurve;
    }

    /// <summary>
    /// Reads the headset's configurations from GG's database with the SQLite library that is part of Windows.
    /// The database is opened read-only and never copied, because it also holds sign-in data. Only this headset's rows are asked for.
    /// </summary>
    public static class GgConfigs
    {
        public static string Database { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"SteelSeries\GG\apps\engine\db\database.db"); } }

        const string Query = "select c.name, c.settings from configurations c join devices d on d.id = c.device_id where d.name = 'arctis_pro_wireless' and c.is_deleted = 0 order by c.active desc, c.name";

        // GG stores the same numbers the base station and the DTS driver use.
        static readonly Dictionary<string, Adjustable> Map = new Dictionary<string, Adjustable>
        {
            { "sidetone/value", Setting.Sidetone }, { "volume_limiter/value", Setting.Limiter }, { "off_time/value", Setting.AutoOff }, { "equalizer/preset", Setting.Equalizer },
            { "mute_mic_brightness/value", Setting.MuteLight }, { "oled_brightness/value", Setting.Brightness }, { "display_timeout/value", Setting.Timeout }, { "screensaver_mode/value", Setting.IdleMode },
            { "bt_startup_mode/value", Setting.BtAutoStart }, { "bt_gamemute_pref/value", Setting.BtMuteGame },
            { "dts_hpx_v2_surround/state", DtsSetting.Power }, { "dts_hpx_v2_room_model/room", DtsSetting.Surround }, { "dts_hpx_v2_stereo/mode", DtsSetting.Stereo },
            { "dts_hpx_v2_bass_enhancement/level", DtsSetting.Bass }, { "dts_hpx_v2_dialogue_enhancement/level", DtsSetting.Dialogue },
        };

        public static GgConfig Parse(string name, string json)
        {
            var c = new GgConfig { Name = name }; var x = new XmlDocument();
            using (var r = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(json), XmlDictionaryReaderQuotas.Max)) x.Load(r);
            foreach (var m in Map)
            {
                int v; if (!Number(x, m.Key, out v)) continue;
                if (m.Value == DtsSetting.Bass || m.Value == DtsSetting.Dialogue)
                {
                    int on; if (Number(x, m.Key.Replace("/level", "/enabled"), out on) && on == 0) v = 0;
                    v = Math.Min(v, m.Value.Max);
                }
                if (m.Value.Accepts(v)) c.Values[m.Value] = v;
            }
            foreach (XmlNode n in x.SelectNodes("/root/equalizer/*")) if (n.Name.StartsWith("band_") && n.InnerText != "6") c.OwnCurve = true;   // 6 is the middle
            return c;
        }

        static bool Number(XmlDocument x, string path, out int v) { v = 0; var n = x.SelectSingleNode("/root/" + path); return n != null && int.TryParse(n.InnerText, out v); }

        public static List<GgConfig> Read(string file)
        {
            var found = new List<GgConfig>(); IntPtr db, st;
            int e = sqlite3_open_v2(Utf8(file), out db, 1, IntPtr.Zero);   // 1 = read-only
            try
            {
                if (e == 0) sqlite3_busy_timeout(db, 500);
                if (e != 0 || (e = sqlite3_prepare_v2(db, Utf8(Query), -1, out st, IntPtr.Zero)) != 0) throw new InvalidDataException("GG's database could not be read (SQLite " + e + ").");
                try
                {
                    while ((e = sqlite3_step(st)) == 100) { string json = Text(st, 1); if (json != null) found.Add(Parse(Text(st, 0) ?? "GG", json)); }
                    if (e != 101) throw new InvalidDataException("GG's database could not be read (SQLite " + e + ").");
                }
                finally { sqlite3_finalize(st); }
            }
            finally { sqlite3_close(db); }
            return found;
        }

        static byte[] Utf8(string s) { return Encoding.UTF8.GetBytes(s + "\0"); }
        static string Text(IntPtr st, int column)
        {
            IntPtr p = sqlite3_column_text(st, column); if (p == IntPtr.Zero) return null;
            var b = new byte[sqlite3_column_bytes(st, column)]; Marshal.Copy(p, b, 0, b.Length); return Encoding.UTF8.GetString(b);
        }

        const string Dll = "winsqlite3.dll";
        [DllImport(Dll)] static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Dll)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(Dll)] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int length, out IntPtr statement, IntPtr tail);
        [DllImport(Dll)] static extern int sqlite3_step(IntPtr statement);
        [DllImport(Dll)] static extern IntPtr sqlite3_column_text(IntPtr statement, int column);
        [DllImport(Dll)] static extern int sqlite3_column_bytes(IntPtr statement, int column);
        [DllImport(Dll)] static extern int sqlite3_finalize(IntPtr statement);
        [DllImport(Dll)] static extern int sqlite3_close(IntPtr db);
    }
}

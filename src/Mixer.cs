using System;
using System.Runtime.InteropServices;

namespace ArctisSlim
{
    /// <summary>The Windows volume of one headset output, 0 to 100. A muted output counts as 0.</summary>
    public sealed class VolumeSetting : Adjustable
    {
        readonly Func<string> device;
        VolumeSetting(string key, Func<string> device) : base(key, 0, 100) { this.device = device; }

        public static readonly VolumeSetting Game = new VolumeSetting("gamevolume", SoundDevices.GameOutput);
        public static readonly VolumeSetting Chat = new VolumeSetting("chatvolume", SoundDevices.ChatOutput);
        public static readonly VolumeSetting[] All = { Game, Chat };

        /// <summary>-1 if the output is missing.</summary>
        public int Read() { var v = Open(); return v == null ? -1 : Read(v); }

        public override int Write(int value)
        {
            if (!Accepts(value)) throw new ArgumentOutOfRangeException("value", Key + " does not accept " + value);
            var v = Open(); if (v == null) return -1;
            var none = Guid.Empty; bool muted;
            v.SetMasterVolumeLevelScalar(value / 100f, ref none);
            v.GetMute(out muted); if (muted && value > 0) v.SetMute(false, ref none);   // as the Windows volume slider does
            return Read(v);
        }

        static int Read(IAudioEndpointVolume v)
        {
            bool muted; float level; v.GetMute(out muted); v.GetMasterVolumeLevelScalar(out level);
            return muted ? 0 : (int)Math.Round(level * 100);
        }

        IAudioEndpointVolume Open()
        {
            string id = device(); if (id == null) return null;
            IMMDevice d; ((IMMDeviceEnumerator)new Enumerator()).GetDevice(id, out d);
            object o; var iid = typeof(IAudioEndpointVolume).GUID; d.Activate(ref iid, 23, IntPtr.Zero, out o);
            return (IAudioEndpointVolume)o;
        }

        const ComInterfaceType U = ComInterfaceType.InterfaceIsIUnknown;
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(U)] interface IMMDeviceEnumerator { void EnumAudioEndpoints(); void GetDefaultAudioEndpoint(); void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(U)] interface IMMDevice { void Activate(ref Guid iid, int context, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(U)] interface IAudioEndpointVolume
        {
            void RegisterControlChangeNotify(); void UnregisterControlChangeNotify(); void GetChannelCount();
            void SetMasterVolumeLevel(); void SetMasterVolumeLevelScalar(float level, ref Guid context); void GetMasterVolumeLevel(); void GetMasterVolumeLevelScalar(out float level);
            void SetChannelVolumeLevel(); void SetChannelVolumeLevelScalar(); void GetChannelVolumeLevel(); void GetChannelVolumeLevelScalar();
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context); void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
    }

    /// <summary>
    /// The balance between game and chat: 0 = game only, 50 = equal, 100 = chat only. It is not stored anywhere but follows from
    /// the two volumes. Moving it keeps the louder one and turns the other one down.
    /// </summary>
    public static class Balance
    {
        public static int From(int game, int chat)
        {
            if (game == chat) return 50;
            return game > chat ? (int)Math.Round(50.0 * chat / game) : 100 - (int)Math.Round(50.0 * game / chat);
        }

        public static void Apply(int balance, ref int game, ref int chat)
        {
            int top = Math.Max(game, chat);
            game = balance <= 50 ? top : (int)Math.Round(top * (100 - balance) / 50.0);
            chat = balance >= 50 ? top : (int)Math.Round(top * balance / 50.0);
        }
    }
}

using System;
using System.Runtime.InteropServices;

namespace Aurora
{
    // Core Audio's volume control. As in Audio.cs, the order of the methods matters.
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IntPtr callback);
        void UnregisterControlChangeNotify(IntPtr callback);
        void GetChannelCount(out int channels);
        void SetMasterVolumeLevel(float decibels, IntPtr context);
        void SetMasterVolumeLevelScalar(float level, IntPtr context);
        void GetMasterVolumeLevel(out float decibels);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(int channel, float decibels, IntPtr context);
        void SetChannelVolumeLevelScalar(int channel, float level, IntPtr context);
        void GetChannelVolumeLevel(int channel, out float decibels);
        void GetChannelVolumeLevelScalar(int channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    // The volume and mute of the whole computer, the same ones as in the taskbar.
    static class SystemSound
    {
        static IMMDeviceEnumerator enumerator;
        static IAudioEndpointVolume volume;         // of the output in use, or null
        static DateTime found = DateTime.MinValue;

        // Finding the output is slow and reading it is not, so it is kept for a few seconds:
        // long enough to cost nothing, short enough to follow a change to headphones and back.
        static void Find()
        {
            Drop();
            if (enumerator == null) enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorClass();
            IMMDevice device;
            enumerator.GetDefaultAudioEndpoint(0, 0, out device);
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            object made;
            device.Activate(ref iid, 23, IntPtr.Zero, out made);
            Marshal.ReleaseComObject(device);
            volume = (IAudioEndpointVolume)made;
        }

        static void Drop()
        {
            if (volume != null) Marshal.ReleaseComObject(volume);
            volume = null;
        }

        // With no output to ask, the computer counts as not muted.
        public static bool Muted
        {
            get
            {
                try
                {
                    if ((DateTime.UtcNow - found).TotalSeconds > 5)
                    {
                        found = DateTime.UtcNow;
                        Find();
                    }
                    if (volume == null) return false;
                    bool muted;
                    volume.GetMute(out muted);
                    return muted;
                }
                catch (Exception) { Drop(); return false; }     // nothing to play through, or just unplugged
            }
        }

        // The computer's volume, 0..1, as the taskbar shows it.
        public static float Level
        {
            get
            {
                if (Muted || volume != null)        // asking for Muted also looks for the output
                    try
                    {
                        float level;
                        volume.GetMasterVolumeLevelScalar(out level);
                        return level;
                    }
                    catch (Exception) { Drop(); }
                return 0;
            }
            set
            {
                try
                {
                    if (volume == null) Find();
                    volume.SetMasterVolumeLevelScalar(Math.Max(0f, Math.Min(1f, value)), IntPtr.Zero);
                }
                catch (Exception) { Drop(); }
            }
        }

        // Switches the output in use right now.
        public static void Toggle()
        {
            try
            {
                Find();
                found = DateTime.UtcNow;
                bool muted;
                volume.GetMute(out muted);
                volume.SetMute(!muted, IntPtr.Zero);
            }
            catch (Exception) { Drop(); }
        }
    }
}

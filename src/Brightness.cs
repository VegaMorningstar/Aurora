using System;
using System.Management;
using System.Runtime.InteropServices;

namespace Aurora
{
    // The brightness of a laptop's own screen, the same one as in the Windows quick settings.
    // An external monitor has no such setting.
    static class Brightness
    {
        const int Query = 0x230498;                 // IOCTL_VIDEO_QUERY_DISPLAY_BRIGHTNESS
        static readonly IntPtr None = new IntPtr(-1);
        static IntPtr screen = IntPtr.Zero;         // zero until first asked for
        static ManagementObject control;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll")]
        static extern bool DeviceIoControl(IntPtr device, int code, IntPtr input, int inputSize, byte[] output, int outputSize, out int got, IntPtr overlapped);

        // 0..1, or -1 where the screen cannot say. Asking the screen directly costs next to
        // nothing; setting goes through Windows, so that its own slider moves too.
        public static float Level
        {
            get
            {
                if (screen == IntPtr.Zero) screen = CreateFile(@"\\.\LCD", 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero);
                byte[] answer = new byte[3];        // which power source is in use, then the percentage for mains and for battery
                int got;
                if (screen == None || !DeviceIoControl(screen, Query, IntPtr.Zero, 0, answer, 3, out got, IntPtr.Zero) || got < 3) return -1;
                return answer[answer[0] == 2 ? 2 : 1] / 100f;
            }
            set
            {
                byte percent = (byte)(Math.Max(0f, Math.Min(1f, value)) * 100 + .5f);
                try
                {
                    if (control == null)
                        using (ManagementObjectSearcher search = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active = TRUE"))
                            foreach (ManagementObject found in search.Get()) control = found;
                    if (control != null) control.InvokeMethod("WmiSetBrightness", new object[] { (uint)0, percent });
                }
                catch (ManagementException) { control = null; }     // the screen went away; looked for again next time
                catch (COMException) { control = null; }
                catch (UnauthorizedAccessException) { control = null; }
            }
        }
    }
}

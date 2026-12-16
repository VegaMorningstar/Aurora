using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Aurora
{
    // Base for every desktop layer: click-through, never focused, and pinned
    // under all other windows, just above the wallpaper.
    class DesktopLayer : Form
    {
        static bool arranging;

        public DesktopLayer()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool SetProp(IntPtr hwnd, string name, IntPtr value);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetProp(Handle, "NonRudeHWND", new IntPtr(1));     // tells Windows this is not a full-screen app
        }

        [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")]
        static extern bool FadeLayeredWindow(IntPtr hwnd, IntPtr screenDc, IntPtr position, IntPtr size,
            IntPtr sourceDc, IntPtr sourcePosition, int key, ref Native.BLENDFUNCTION blend, int flags);

        public bool SetOpacity(byte alpha)
        {
            Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION { Alpha = alpha, Format = 1 };
            return FadeLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                IntPtr.Zero, IntPtr.Zero, 0, ref blend, 2);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                // layered, click-through, hidden from Alt+Tab, never takes focus
                p.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000;
                return p;
            }
        }

        protected override void WndProc(ref Message m)
        {
            // WM_WINDOWPOSCHANGING: nothing may move a layer up the stack
            if (m.Msg == 0x46 && !arranging)
            {
                Native.WINDOWPOS pos = (Native.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(Native.WINDOWPOS));
                pos.Flags |= 0x4;   // SWP_NOZORDER
                Marshal.StructureToPtr(pos, m.LParam, false);
            }
            base.WndProc(ref m);
        }

        // Owned by the desktop, so Win+D does not hide the layer.
        public void Adopt()
        {
            IntPtr desktop = Native.FindWindow("Progman", null);
            if (desktop != IntPtr.Zero) Native.SetWindowLongPtr(Handle, -8, desktop);
        }

        // Sends the layers to the bottom. Pass the upper ones first: each goes
        // underneath the one before it.
        public static void Arrange(params DesktopLayer[] topDown)
        {
            arranging = true;
            foreach (DesktopLayer layer in topDown)
                Native.SetWindowPos(layer.Handle, new IntPtr(1), 0, 0, 0, 0, 0x13);
            arranging = false;
        }
    }
}

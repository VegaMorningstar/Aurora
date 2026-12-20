using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Aurora
{
    // Base for every desktop layer: never focused, pinned under all other windows just
    // above the wallpaper, and click-through unless it says otherwise.
    class DesktopLayer : Form
    {
        static bool arranging;      // true only while Arrange itself is moving layers

        public DesktopLayer()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
        }

        protected virtual bool ClickThrough { get { return true; } }

        protected override bool ShowWithoutActivation { get { return true; } }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool SetProp(IntPtr hwnd, string name, IntPtr value);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetProp(Handle, "NonRudeHWND", new IntPtr(1));     // tells Windows this is not a full-screen app
        }

        // the same call as Native.UpdateLayeredWindow, leaving out everything but the opacity
        [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow")]
        static extern bool FadeLayeredWindow(IntPtr hwnd, IntPtr screenDc, IntPtr position, IntPtr size,
            IntPtr sourceDc, IntPtr sourcePosition, int key, ref Native.BLENDFUNCTION blend, int flags);

        // Gives the layer its picture. Unless told otherwise it starts invisible, and SetOpacity
        // brings it in.
        protected void Upload(Bitmap picture, byte alpha = 0)
        {
            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memoryDc = Native.CreateCompatibleDC(screenDc);
            IntPtr handle = picture.GetHbitmap(Color.FromArgb(0));
            IntPtr old = Native.SelectObject(memoryDc, handle);
            Native.POINT position = new Native.POINT { X = Left, Y = Top };
            Native.POINT origin = new Native.POINT();
            Native.SIZE size = new Native.SIZE { W = Width, H = Height };
            Native.BLENDFUNCTION blend = Native.Blend(alpha);
            Native.UpdateLayeredWindow(Handle, screenDc, ref position, ref size, memoryDc, ref origin, 0, ref blend, Native.ULW_ALPHA);
            Native.SelectObject(memoryDc, old);
            Native.DeleteObject(handle);
            Native.DeleteDC(memoryDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
        }

        // Fades the whole layer without touching its picture, which costs almost nothing.
        public void SetOpacity(byte alpha)
        {
            Native.BLENDFUNCTION blend = Native.Blend(alpha);
            FadeLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                IntPtr.Zero, IntPtr.Zero, 0, ref blend, Native.ULW_ALPHA);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
                if (ClickThrough) p.ExStyle |= Native.WS_EX_TRANSPARENT;
                return p;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = new IntPtr(Native.MA_NOACTIVATE); return; }
            // nothing may move a layer up the stack
            if (m.Msg == Native.WM_WINDOWPOSCHANGING && !arranging)
            {
                Native.WINDOWPOS pos = (Native.WINDOWPOS)Marshal.PtrToStructure(m.LParam, typeof(Native.WINDOWPOS));
                pos.Flags |= Native.SWP_NOZORDER;
                Marshal.StructureToPtr(pos, m.LParam, false);
            }
            base.WndProc(ref m);
        }

        // Owned by the desktop, so Win+D does not hide the layer.
        public void Adopt()
        {
            IntPtr desktop = Native.FindWindow("Progman", null);
            if (desktop != IntPtr.Zero) Native.SetWindowLongPtr(Handle, Native.GWLP_HWNDPARENT, desktop);
        }

        // Sends the layers to the bottom. Pass the upper ones first: each goes
        // underneath the one before it.
        public static void Arrange(params DesktopLayer[] topDown)
        {
            arranging = true;
            foreach (DesktopLayer layer in topDown)
                Native.SetWindowPos(layer.Handle, Native.HWND_BOTTOM, 0, 0, 0, 0,
                    Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOACTIVATE);
            arranging = false;
        }

        // Puts the layers just above a window that may belong to another process, the last on top.
        public static void Raise(IntPtr over, params DesktopLayer[] layers)
        {
            arranging = true;
            foreach (DesktopLayer layer in layers)
            {
                IntPtr above = Native.GetWindow(over, Native.GW_HWNDPREV);
                if (above != layer.Handle)
                    Native.SetWindowPos(layer.Handle, above, 0, 0, 0, 0, Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOACTIVATE);
                over = layer.Handle;
            }
            arranging = false;
        }
    }
}

using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using MouseKind = Microsoft.Web.WebView2.Core.CoreWebView2MouseEventKind;
using MouseKeys = Microsoft.Web.WebView2.Core.CoreWebView2MouseEventVirtualKeys;

namespace HachiPet
{
    internal static class Desktop
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Rect { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SystemParametersInfo(uint action, uint param, out Rect rect, uint flags);
        [DllImport("user32.dll")] internal static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll")] internal static extern IntPtr SendMessage(IntPtr window, int msg, IntPtr keys, IntPtr pos);
        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool SetLayeredWindowAttributes(IntPtr window, uint color, byte alpha, uint flags);

        public static Rectangle WorkArea()
        {
            Rect rect;
            if (!SystemParametersInfo(0x0030, 0, out rect, 0)) // SPI_GETWORKAREA, primary monitor
                throw new Win32Exception();
            return Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        }
    }

    // Only the initial vtable entries used here, in dcomp.h order. The WebView
    // supplies its own surfaces, so no D3D device or frame copies are required.
    [ComImport, Guid("C37EA93A-E7AA-450D-B16F-9746CB0407F3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDCompositionDevice
    {
        void Commit();
        void WaitForCommitCompletion();
        void GetFrameStatistics(IntPtr statistics);
        void CreateTargetForHwnd(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out IDCompositionTarget target);
        void CreateVisual(out IDCompositionVisual visual);
    }

    [ComImport, Guid("EACDD04C-117E-4E17-88F4-D1B12B0E3D89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDCompositionTarget
    {
        void SetRoot(IDCompositionVisual visual);
    }

    [ComImport, Guid("4D93059D-097B-4651-9A60-F0F25116E2F3"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IDCompositionVisual { }

    internal sealed class Composition : IDisposable
    {
        [DllImport("dcomp.dll", PreserveSig = false)]
        private static extern void DCompositionCreateDevice2(IntPtr renderingDevice, ref Guid iid, out IDCompositionDevice device);

        private IDCompositionDevice device;
        private IDCompositionTarget target;
        private IDCompositionVisual root;

        internal Composition(IntPtr hwnd, CoreWebView2CompositionController controller)
        {
            Guid id = typeof(IDCompositionDevice).GUID;
            DCompositionCreateDevice2(IntPtr.Zero, ref id, out device);
            device.CreateTargetForHwnd(hwnd, true, out target);
            device.CreateVisual(out root);
            target.SetRoot(root);
            controller.RootVisualTarget = root;
            device.Commit();
        }

        public void Dispose()
        {
            target.SetRoot(null);
            device.Commit();
            Marshal.ReleaseComObject(root);
            Marshal.ReleaseComObject(target);
            Marshal.ReleaseComObject(device);
        }
    }

    internal class FloatingWindow : Form
    {
        protected const int Layered = 0x80000;
        internal FloatingWindow()
        {
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x08000000 | 0x80; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                return p;
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x21) // WM_MOUSEACTIVATE
            {
                message.Result = new IntPtr(3); // MA_NOACTIVATE: still deliver the click
                return;
            }
            base.WndProc(ref message);
        }
    }

    // The display is permanently click-through. Only this nearly invisible owned
    // window participates in hit testing, including against other processes.
    internal sealed class MouseWindow : FloatingWindow
    {
        internal const int MoveMouse = 0x200, LeftDown = 0x201, LeftUp = 0x202;
        private const int RightDown = 0x204, RightUp = 0x205;
        private readonly CoreWebView2CompositionController controller;
        private readonly Timer drag = new Timer { Interval = 15 };
        private readonly bool test;
        private Point last;
        private bool held;
        private double[][] rects = new double[0][];
        private double scale;

        internal MouseWindow(CoreWebView2CompositionController controller, bool test)
        {
            this.controller = controller;
            this.test = test;
            BackColor = Color.Black;
            Opacity = 1.0 / 255.0; // alpha zero would make even the hit region click-through
            Cursor = Cursors.Hand;
            drag.Tick += delegate
            {
                // A non-foreground window can lose mouse delivery outside its bounds.
                Point p = PointToClient(Cursor.Position);
                if ((Desktop.GetAsyncKeyState(1) & 0x8000) == 0) ReleaseAt(p);
                else if (p != last) MoveTo(p);
            };
        }

        internal void LayoutFor(Rectangle area, double dpiScale)
        {
            if (held) ReleaseAt(last);
            Bounds = area;
            scale = dpiScale;
            SetHits(rects);
        }

        internal void SetHits(double[][] next)
        {
            rects = next ?? new double[0][];
            if (held) return;
            var region = new Region();
            region.MakeEmpty();
            foreach (var r in rects)
            {
                if (r == null || r.Length != 4 || r[2] <= 0 || r[3] <= 0) continue;
                var box = Rectangle.FromLTRB((int)Math.Floor(r[0] * scale), (int)Math.Floor(r[1] * scale),
                    (int)Math.Ceiling((r[0] + r[2]) * scale), (int)Math.Ceiling((r[1] + r[3]) * scale));
                box.Intersect(ClientRectangle);
                if (box.Width > 0 && box.Height > 0) region.Union(box);
            }
            Region = region; // WinForms transfers the HRGN and disposes the previous Region.
        }

        private void MoveTo(Point p)
        {
            last = p;
            controller.SendMouseInput(MouseKind.Move, held ? MouseKeys.LeftButton : MouseKeys.None, 0, p);
        }

        private void ReleaseAt(Point p)
        {
            if (!held) return;
            drag.Stop();
            held = false;
            controller.SendMouseInput(MouseKind.LeftButtonUp, MouseKeys.None, 0, p);
            if (Capture) Capture = false;
            SetHits(rects);
        }

        internal void CancelDrag() { ReleaseAt(last); }

        protected override void WndProc(ref Message m)
        {
            if (controller != null && m.Msg >= MoveMouse && m.Msg <= 0x206)
            {
                int pos = unchecked((int)m.LParam.ToInt64());
                Point p = new Point((short)pos, (short)(pos >> 16));
                switch (m.Msg)
                {
                    case MoveMouse: MoveTo(p); break;
                    case LeftDown:
                    case 0x203: // WM_LBUTTONDBLCLK
                        if (held || Region == null || !Region.IsVisible(p)) return;
                        MoveTo(p);
                        held = true;
                        if (!test)
                        {
                            Capture = true;
                            drag.Start();
                        }
                        controller.SendMouseInput(MouseKind.LeftButtonDown, MouseKeys.LeftButton, 0, p);
                        break;
                    case LeftUp: ReleaseAt(p); break;
                    case RightDown:
                    case 0x206:
                        controller.SendMouseInput(MouseKind.RightButtonDown, MouseKeys.RightButton, 0, p);
                        break;
                    case RightUp:
                        controller.SendMouseInput(MouseKind.RightButtonUp, MouseKeys.None, 0, p);
                        break;
                }
                return;
            }
            if (m.Msg == 0x1F) CancelDrag(); // WM_CANCELMODE
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) drag.Dispose();
            base.Dispose(disposing);
        }
    }
}

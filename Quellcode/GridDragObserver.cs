// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace WindowGrid
{
    internal sealed partial class GridEngine
    {
        private readonly Timer _dragObserver;
        private IntPtr _observedWindow;
        private Rectangle _observedFrame;
        private WindowMoveStart _observedMoveStart;
        private Point _observedPointer;
        private bool _canObserveWindow, _observedDrag;

        private static IntPtr RootWindow(IntPtr window)
        {
            if (window == IntPtr.Zero) return IntPtr.Zero;
            IntPtr root = NativeMethods.GetAncestor(window, NativeMethods.GA_ROOT);
            return root == IntPtr.Zero ? window : root;
        }

        private bool IsManagedAppWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            var name = new StringBuilder(128);
            if (NativeMethods.GetClassName(hwnd, name, name.Capacity) == 0) return false;
            string windowClass = name.ToString();
            if (windowClass == "Progman" || windowClass == "WorkerW" ||
                windowClass == "Shell_TrayWnd" || windowClass == "Shell_SecondaryTrayWnd") return false;
            uint process;
            NativeMethods.GetWindowThreadProcessId(hwnd, out process);
            return process != 0 && process != OwnProcess && !IsExcluded(hwnd);
        }

        private void ObserveMouseDrag()
        {
            if (_dragging)
            {
                _observedWindow = IntPtr.Zero;
                if (!_observedDrag) return;
                if (_settings.Paused || RootWindow(NativeMethods.GetForegroundWindow()) != _dragHwnd)
                    ClearWindowDrag();
                else if (!LeftMouseDown()) EndWindowDrag(_dragHwnd);
                return;
            }

            if (_settings.Paused || !LeftMouseDown())
            {
                _observedWindow = IntPtr.Zero;
                return;
            }

            IntPtr foreground = RootWindow(NativeMethods.GetForegroundWindow());
            if (foreground == IntPtr.Zero) { _observedWindow = IntPtr.Zero; return; }
            if (foreground != _observedWindow)
            {
                _observedWindow = foreground;
                _observedFrame = Rectangle.Empty;
                _observedMoveStart = null;
                _canObserveWindow = NativeMethods.IsWindowVisible(foreground) && !NativeMethods.IsIconic(foreground) &&
                    IsManagedAppWindow(foreground);
            }
            if (!_canObserveWindow) return;

            if (RootWindow(NativeMethods.GetForegroundMoveSizeWindow()) == foreground)
            {
                BeginWindowDrag(foreground, true);
                return;
            }

            // Custom title bars may move windows without entering the standard move loop.
            NativeMethods.RECT bounds;
            if (!NativeMethods.GetWindowRect(foreground, out bounds)) return;
            Rectangle current = bounds.ToRectangle();
            Point pointer = CursorPosition();
            if (_observedFrame.IsEmpty || _observedFrame.Size != current.Size)
            {
                if (current.Contains(pointer))
                {
                    _observedFrame = current;
                    _observedPointer = pointer;
                    if (_observedMoveStart == null) _observedMoveStart = CaptureWindowMoveStart(foreground);
                }
                else _observedFrame = Rectangle.Empty;
                return;
            }

            if (!FrameFollowsPointer(_observedFrame, current, _observedPointer, pointer)) return;
            BeginWindowDrag(foreground, true);
            if (!_observedDrag || _dragHwnd != foreground || !CanUseMouseGallery) return;
            _mouseMoveTimer.Stop();
            _mouseGalleryFrame = null;
            _mouseLayoutDrag = true;
            UpdateMouseLayoutTarget(pointer);
        }

        private static bool FrameFollowsPointer(Rectangle before, Rectangle after, Point start, Point end)
        {
            if (!HasTranslated(before, after)) return false;
            const int minimumTravel = 6, tolerance = 8;
            long dx = (long)after.X - before.X, dy = (long)after.Y - before.Y;
            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) < minimumTravel) return false;
            return Math.Abs((long)end.X - start.X - dx) <= tolerance &&
                Math.Abs((long)end.Y - start.Y - dy) <= tolerance;
        }
    }
}

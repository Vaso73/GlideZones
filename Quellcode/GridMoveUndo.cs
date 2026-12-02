// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WindowGrid
{
    internal sealed partial class GridEngine
    {
        private sealed class WindowMoveStart
        {
            public IntPtr Window, Monitor;
            public uint Thread, Process;
            public Rectangle Frame, WorkArea;
            public NativeMethods.WINDOWPLACEMENT Placement;
        }

        private sealed class WindowMove
        {
            public WindowMoveStart Start;
            public Rectangle Destination;
            public float Scale;
            public string Application;
            public LayoutAddress PreviousZone, PlacedZone;
        }

        private WindowMoveStart _dragMoveStart;
        private WindowMove _lastWindowMove;

        private static WindowMoveStart CaptureWindowMoveStart(IntPtr window)
        {
            if (!NativeMethods.IsWindowVisible(window)) return null;
            uint process;
            uint thread = NativeMethods.GetWindowThreadProcessId(window, out process);
            if (thread == 0 || process == 0 || process == OwnProcess) return null;

            var placement = new NativeMethods.WINDOWPLACEMENT { Length = (uint)Marshal.SizeOf(typeof(NativeMethods.WINDOWPLACEMENT)) };
            if (!NativeMethods.GetWindowPlacement(window, ref placement)) return null;
            Rectangle frame = GetVisibleFrame(window);
            if (placement.ShowCommand == NativeMethods.SW_SHOWNORMAL && (frame.Width <= 0 || frame.Height <= 0)) return null;
            IntPtr monitor = NativeMethods.MonitorFromWindow(window, NativeMethods.MONITOR_DEFAULTTONEAREST);
            var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFO)) };
            if (monitor == IntPtr.Zero || !NativeMethods.GetMonitorInfo(monitor, ref info)) return null;

            return new WindowMoveStart
            {
                Window = window, Monitor = monitor, Thread = thread, Process = process,
                Frame = frame, WorkArea = info.rcWork.ToRectangle(), Placement = placement
            };
        }

        private static bool IsSameMoveWindow(WindowMoveStart start)
        {
            uint process;
            return NativeMethods.GetWindowThreadProcessId(start.Window, out process) == start.Thread &&
                process == start.Process && NativeMethods.IsWindowVisible(start.Window);
        }

        private WindowMove RecordWindowMove(WindowMoveStart start, Rectangle target, float scale)
        {
            if (start == null || !IsSameMoveWindow(start) || !WindowMatchesTarget(start.Window, target, scale)) return null;
            if (start.Placement.ShowCommand == NativeMethods.SW_SHOWNORMAL && WindowMatchesTarget(start.Window, start.Frame, scale))
                return null;
            var move = new WindowMove { Start = start, Destination = GetVisibleFrame(start.Window), Scale = scale };
            _lastWindowMove = move;
            return move;
        }

        private static bool OriginalWorkAreaAvailable(WindowMoveStart start)
        {
            var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf(typeof(NativeMethods.MONITORINFO)) };
            return NativeMethods.GetMonitorInfo(start.Monitor, ref info) && info.rcWork.ToRectangle() == start.WorkArea;
        }

        public bool CanUndoWindowMove
        {
            get
            {
                WindowMove move = _lastWindowMove;
                return move != null && !_dragging && _placementTimer == null && !_settings.Paused &&
                    IsSameMoveWindow(move.Start) && !NativeMethods.IsZoomed(move.Start.Window) &&
                    WindowMatchesTarget(move.Start.Window, move.Destination, move.Scale) && OriginalWorkAreaAvailable(move.Start);
            }
        }

        public void UndoLastWindowMove(Action failed)
        {
            if (!CanUndoWindowMove) { failed(); return; }
            WindowMove move = _lastWindowMove;
            WindowMoveStart start = move.Start;
            DismissWindowPicker();
            if (!RestoreWindowMove(start)) { failed(); return; }

            _lastWindowMove = null;
            _layoutWindows.Remove(start.Window);
            _newWindows.Remove(start.Window);
            bool retried = false;
            var timer = new Timer { Interval = PlacementDelayMs };
            _placementTimer = timer;
            timer.Tick += delegate
            {
                if (_placementTimer != timer) return;
                if (!IsSameMoveWindow(start) || !OriginalWorkAreaAvailable(start))
                {
                    CancelPendingPlacement();
                    failed();
                    return;
                }
                if (WindowAtMoveStart(start))
                {
                    CancelPendingPlacement();
                    RestoreMoveHistory(move);
                    return;
                }
                if (!retried && !_settings.Paused && RestoreWindowMove(start))
                {
                    retried = true;
                    return;
                }
                CancelPendingPlacement();
                failed();
            };
            timer.Start();
        }

        private static bool RestoreWindowMove(WindowMoveStart start)
        {
            if (start.Placement.ShowCommand == NativeMethods.SW_SHOWNORMAL)
                return ApplyWindowRect(start.Window, start.Frame);
            var placement = start.Placement;
            return NativeMethods.SetWindowPlacement(start.Window, ref placement);
        }

        private static bool WindowAtMoveStart(WindowMoveStart start)
        {
            if (start.Placement.ShowCommand == NativeMethods.SW_SHOWNORMAL)
                return !NativeMethods.IsZoomed(start.Window) && WindowMatchesTarget(start.Window, start.Frame, 1f);
            var placement = new NativeMethods.WINDOWPLACEMENT { Length = start.Placement.Length };
            return NativeMethods.GetWindowPlacement(start.Window, ref placement) &&
                placement.ShowCommand == start.Placement.ShowCommand &&
                placement.NormalPosition.ToRectangle() == start.Placement.NormalPosition.ToRectangle() &&
                NativeMethods.MonitorFromWindow(start.Window, NativeMethods.MONITOR_DEFAULTTONEAREST) == start.Monitor;
        }

        private void RestoreMoveHistory(WindowMove move)
        {
            if (_layoutHistory == null || move.PlacedZone == null ||
                !move.PlacedZone.SameZone(_layoutHistory.Find(move.Application))) return;
            bool changed = move.PreviousZone == null ? _layoutHistory.Remove(move.Application)
                : _layoutHistory.Put(move.Application, move.PreviousZone);
            _historyDirty = changed || _historyDirty;
            SaveLayoutHistory();
        }
    }
}

// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace WindowGrid
{
    internal sealed partial class GridEngine
    {
        private LayoutMonitor _layoutMonitor;
        private LayoutMonitor[] _galleryMonitors;
        private GridGeometry _galleryGeometry;
        private OverlayWindow _remoteLayoutPreview;
        private ZoneLayout _activeDragLayout, _dragLayout;
        private Rectangle[] _layoutRects;
        private LayoutGallery _layoutGallery;
        private LayoutGallery.Card _gallerySelection;
        private int _selectedLayoutZone = -1;
        private readonly Timer _layoutHoverTimer, _mouseMoveTimer;
        private Rectangle _layoutMouseTarget, _layoutGalleryAnchor;
        private Rectangle? _mouseGalleryFrame;
        private Point _layoutPausePoint;
        private int _layoutPauseStarted;
        private const int MouseGalleryDelay = 350;
        private bool _mouseLayoutDrag, _mouseGalleryOpen, _waitingForGalleryPointerMove;

        private IntPtr _layoutCreateHook;
        private NativeMethods.WinEventProc _layoutCreateProc;
        private Timer _newWindowsTimer, _displaysTimer;
        private LayoutHistory _layoutHistory;
        private bool _historyDirty;
        private readonly Dictionary<IntPtr, PendingLayoutWindow> _newWindows = new Dictionary<IntPtr, PendingLayoutWindow>();
        private readonly Dictionary<IntPtr, RememberedLayoutWindow> _layoutWindows = new Dictionary<IntPtr, RememberedLayoutWindow>();
        private static readonly uint OwnProcess = (uint)Process.GetCurrentProcess().Id;
        private const uint ObjectCreateEvent = 0x8000, ObjectDestroyEvent = 0x8001;
        private const uint QueryLimitedInformation = 0x1000;

        private sealed class LayoutDrop
        {
            public LayoutAddress Address;
            public Rectangle Target;
            public float Scale;
            public bool FromGallery;
        }

        private sealed class PendingLayoutWindow
        {
            public uint Process;
            public DateTime Due;
            public DateTime Expires;
        }

        private sealed class RememberedLayoutWindow
        {
            public uint Process;
            public LayoutAddress Address;
            public Rectangle Target;
            public bool AwaitingDisplay;
            public int Retries;
        }

        private bool CanUseMouseGallery
        {
            get { return _elevatedDragName == null && !_settings.Paused && _settings.Layout.OpenGalleryWithMouse && _settings.Layout.Layouts.Count > 0; }
        }

        private static bool LeftMouseDown()
        {
            return (GetAsyncKeyState(0x01) & 0x8000) != 0;
        }

        private void StartMouseGalleryTracking(IntPtr window)
        {
            _mouseLayoutDrag = false;
            _mouseGalleryFrame = null;
            _mouseMoveTimer.Stop();
            NativeMethods.RECT bounds;
            if (CanUseMouseGallery && NativeMethods.GetWindowRect(window, out bounds))
            {
                _mouseGalleryFrame = bounds.ToRectangle();
                _mouseMoveTimer.Start();
            }
        }

        private void PollMouseGalleryMove()
        {
            if (!_dragging || _mode != Mode.None || !CanUseMouseGallery || !LeftMouseDown())
            {
                _mouseMoveTimer.Stop();
                _mouseGalleryFrame = null;
                return;
            }
            if (!RecognizeMouseGalleryMove()) return;
            _mouseMoveTimer.Stop();
            UpdateMouseLayoutTarget(CursorPosition());
        }

        private bool RecognizeMouseGalleryMove()
        {
            if (!_mouseGalleryFrame.HasValue) return false;
            NativeMethods.RECT bounds;
            if (!NativeMethods.GetWindowRect(_dragHwnd, out bounds)) return false;

            // Both moving and resizing enter the same Windows move/size loop.
            Rectangle current = bounds.ToRectangle();
            if (!HasTranslated(_mouseGalleryFrame.Value, current))
            {
                _mouseGalleryFrame = current;
                return false;
            }
            _mouseGalleryFrame = null;
            _mouseLayoutDrag = true;
            return true;
        }

        private static bool HasTranslated(Rectangle previous, Rectangle current)
        {
            return current.Width > 0 && current.Height > 0 &&
                previous.Size == current.Size && previous.Location != current.Location;
        }

        private bool IsOnLayoutMonitor(Point point)
        {
            return _geo != null && _geo.Monitor == NativeMethods.MonitorFromPoint(
                new NativeMethods.POINT(point.X, point.Y), NativeMethods.MONITOR_DEFAULTTONEAREST);
        }

        private void UpdateMouseLayoutTarget(Point point, bool redraw = false)
        {
            if (!CanUseMouseGallery || !LeftMouseDown())
            {
                if (!_layoutMouseTarget.IsEmpty) ExitGridMode();
                return;
            }

            bool changedMonitor = !IsOnLayoutMonitor(point);
            if (changedMonitor)
            {
                ClearMouseLayoutTarget();
                _geo = CreateGeometry(point);
            }
            bool nearPointer = _settings.Layout.MouseGalleryNearCursor;
            Rectangle previous = _layoutMouseTarget;
            if (nearPointer)
                _layoutMouseTarget = LayoutGallery.MouseTargetNearPointer(_geo.WorkArea, _geo.Scale, point);
            else if (changedMonitor)
                _layoutMouseTarget = LayoutGallery.MouseTarget(_geo.WorkArea, _geo.Scale);
            if (_layoutMouseTarget.IsEmpty)
            {
                if (changedMonitor) _overlay.HideOverlay();
                return;
            }
            if (nearPointer)
            {
                if (!_layoutHoverTimer.Enabled || !LayoutGallery.IsMousePause(_layoutPausePoint, point, _geo.Scale))
                {
                    _layoutPausePoint = point;
                    _layoutPauseStarted = Environment.TickCount;
                    _layoutHoverTimer.Stop();
                    _layoutHoverTimer.Start();
                }
                if (redraw || previous.IsEmpty) _overlay.ShowLayoutTarget(_layoutMouseTarget, _geo.Scale, _settings.Accent, false);
                else if (previous != _layoutMouseTarget) _overlay.MoveLayoutTarget(_layoutMouseTarget);
                return;
            }
            bool hovered = _layoutMouseTarget.Contains(point);
            if (!redraw && !changedMonitor && _layoutHoverTimer.Enabled == hovered) return;
            _layoutHoverTimer.Enabled = hovered;
            _overlay.ShowLayoutTarget(_layoutMouseTarget, _geo.Scale, _settings.Accent, hovered);
        }

        private void OpenMouseLayoutGallery()
        {
            _layoutHoverTimer.Stop();
            if (!_dragging || !_mouseLayoutDrag || _mode != Mode.None || _releasePoint.HasValue) return;
            Point point = CursorPosition();
            if (CanUseMouseGallery && LeftMouseDown() && IsOnLayoutMonitor(point) && !_layoutMouseTarget.IsEmpty)
            {
                bool ready = _settings.Layout.MouseGalleryNearCursor
                    ? LayoutGallery.IsMousePause(_layoutPausePoint, point, _geo.Scale) &&
                        unchecked(Environment.TickCount - _layoutPauseStarted) >= MouseGalleryDelay
                    : _layoutMouseTarget.Contains(point);
                if (ready)
                {
                    Trigger(Mode.Layout, point, true);
                    return;
                }
            }
            UpdateMouseLayoutTarget(point, true);
        }

        private void ClearMouseLayoutTarget()
        {
            _layoutHoverTimer.Stop();
            _mouseMoveTimer.Stop();
            _layoutMouseTarget = Rectangle.Empty;
            _mouseGalleryFrame = null;
        }

        private void PrepareOverlay()
        {
            HideRemoteLayoutPreview();
            if (_mode != Mode.Layout)
            {
                _overlay.Prepare(_geo, _settings);
                return;
            }
            _layoutMonitor = LayoutMonitor.FromScreen(Screen.FromPoint(ZoneLayout.Center(_geo.WorkArea)));
            _activeDragLayout = _settings.Layout.Active(_layoutMonitor.Id);
            _layoutRects = _activeDragLayout == null ? new Rectangle[0] : LayoutRects(_activeDragLayout, _geo);
            _galleryGeometry = _geo;
            _galleryMonitors = GalleryMonitors(_layoutMonitor);
            int monitorIndex = Array.FindIndex(_galleryMonitors, monitor =>
                string.Equals(monitor.Id, _layoutMonitor.Id, StringComparison.OrdinalIgnoreCase));
            string[] monitorNames = monitorIndex < 0 ? null : _galleryMonitors.Select((monitor, index) =>
                (index + 1) + " · " + monitor.Name).ToArray();
            _layoutGallery = new LayoutGallery(_geo.WorkArea, _geo.Scale,
                _settings.Layout.Layouts, _activeDragLayout, _layoutGalleryAnchor, monitorNames, monitorIndex);
            _gallerySelection = null;
            _selectedLayoutZone = -1;
            _overlay.Prepare(_geo, _settings, _layoutRects, _layoutGallery);
        }

        private static LayoutMonitor[] GalleryMonitors(LayoutMonitor current)
        {
            if (Screen.AllScreens.Length != 2) return new LayoutMonitor[0];
            LayoutMonitor[] monitors = LayoutMonitor.Attached().Values.OrderBy(monitor => monitor.Screen.Bounds.Left)
                .ThenBy(monitor => monitor.Screen.Bounds.Top).ToArray();
            if (monitors.Length != 2 || monitors[0].Screen.Bounds == monitors[1].Screen.Bounds ||
                !monitors.Any(monitor => string.Equals(monitor.Id, current.Id, StringComparison.OrdinalIgnoreCase)))
                return new LayoutMonitor[0];
            return monitors;
        }

        private bool UpdateGalleryMonitor(Point point)
        {
            Rectangle[] tabs = _layoutGallery.MonitorTabs;
            int index = Array.FindIndex(tabs, tab => tab.Contains(point));
            if (index < 0 || index == _layoutGallery.MonitorIndex) return false;

            LayoutMonitor monitor = _galleryMonitors[index];
            bool current = string.Equals(monitor.Id, _layoutMonitor.Id, StringComparison.OrdinalIgnoreCase);
            GridGeometry geometry = current ? _geo : CreateGeometry(ZoneLayout.Center(monitor.Screen.WorkingArea), false);
            if ((!current && geometry.Monitor == _geo.Monitor) ||
                !_layoutGallery.SelectMonitor(index, _settings.Layout.Active(monitor.Id))) return false;
            _galleryGeometry = geometry;
            return true;
        }

        private void UpdateLayoutPointer(Point point, bool force)
        {
            int index = -1;
            bool overGallery = _layoutGallery.Bounds.Contains(point);
            if (_waitingForGalleryPointerMove && !LayoutGallery.IsMousePause(_anchorPoint, point, _geo.Scale))
                _waitingForGalleryPointerMove = false;
            bool canSelect = overGallery && !_waitingForGalleryPointerMove;
            if (canSelect && UpdateGalleryMonitor(point)) force = true;
            LayoutGallery.Card galleryCard = canSelect ? _layoutGallery.HitTest(point, out index) : null;
            ZoneLayout layout = galleryCard == null ? _activeDragLayout : galleryCard.Layout;
            // Gallery chrome and gaps block the full-screen zones beneath the panel.
            if (!overGallery && !_mouseGalleryOpen && _geo.WorkArea.Contains(point))
                index = ClosestLayoutZone(point);
            if (index == _selectedLayoutZone && galleryCard == _gallerySelection && layout == _dragLayout && !force) return;
            _selectedLayoutZone = index;
            _gallerySelection = galleryCard;
            _dragLayout = layout;
            GridGeometry geometry = galleryCard == null ? _geo : _galleryGeometry;
            _target = index < 0 ? Rectangle.Empty : (layout == _activeDragLayout && geometry == _geo
                ? _layoutRects[index] : LayoutRects(layout, geometry)[index]);
            string hint = _layoutGalleryAnchor.IsEmpty ? (layout == null ? Ui.Get(TextId.LayoutGalleryHint) : layout.Name) : null;
            _overlay.Render(geometry == _geo ? _target : Rectangle.Empty, hint, Ui.Get(TextId.OverlayEscape),
                _target.IsEmpty ? null : _target.Width + " × " + _target.Height,
                index < 0 ? null : Ui.Get(TextId.LayoutZoneNumber, index + 1), null, galleryCard, index);
            if (geometry != _geo && _target.Width > 2 && _target.Height > 2 && !_releasePoint.HasValue && !_settings.Paused)
            {
                if (_remoteLayoutPreview == null) _remoteLayoutPreview = new OverlayWindow();
                _remoteLayoutPreview.ShowLayoutSelection(_target, geometry, _settings.Accent);
            }
            else HideRemoteLayoutPreview();
        }

        private void HideRemoteLayoutPreview()
        {
            if (_remoteLayoutPreview != null) _remoteLayoutPreview.HideOverlay();
        }

        private int ClosestLayoutZone(Point point)
        {
            int closest = -1;
            double distance = double.MaxValue;
            for (int i = 0; i < _layoutRects.Length; i++)
            {
                Rectangle area = _layoutRects[i];
                if (area.IsEmpty) continue;
                int dx = Math.Max(0, Math.Max(area.Left - point.X, point.X - area.Right + 1));
                int dy = Math.Max(0, Math.Max(area.Top - point.Y, point.Y - area.Bottom + 1));
                double score = (double)dx * dx + (double)dy * dy;
                if (score >= distance) continue;
                closest = i;
                distance = score;
            }
            return closest;
        }

        private static Rectangle[] LayoutRects(ZoneLayout layout, GridGeometry geometry)
        {
            return layout.Zones.Select(zone =>
            {
                Rectangle area = zone.Bounds;
                Rectangle rect = FracToRect(geometry, ZoneLayout.InPercent(area));
                return rect.Width > 1 && rect.Height > 1 ? rect : Rectangle.Empty;
            }).ToArray();
        }

        private LayoutDrop CaptureLayoutDrop()
        {
            int index = _selectedLayoutZone;
            if (_mode != Mode.Layout || index < 0 || _dragLayout == null || _target.IsEmpty) return null;
            bool fromGallery = _gallerySelection != null;
            LayoutMonitor destination = fromGallery && _layoutGallery.MonitorTabs.Length > 0
                ? _galleryMonitors[_layoutGallery.MonitorIndex] : _layoutMonitor;
            GridGeometry geometry = fromGallery ? _galleryGeometry : _geo;
            return DropFor(destination, _dragLayout, index, _target, geometry.Scale, fromGallery);
        }

        private static LayoutDrop DropFor(LayoutMonitor monitor, ZoneLayout layout, int index, Rectangle target, float scale,
            bool fromGallery = false)
        {
            return new LayoutDrop
            {
                Address = new LayoutAddress(monitor.Id, layout.Id, layout.Zones[index].Id),
                Target = target, Scale = scale, FromGallery = fromGallery
            };
        }

        private bool ResolveLayout(LayoutAddress address, LayoutMonitor monitor, out ZoneLayout layout,
            out GridGeometry geometry, out Rectangle[] zones, out int index, bool fromGallery = false)
        {
            layout = _settings.Layout.Resolve(monitor.Id, address.Layout, fromGallery);
            geometry = null;
            zones = null;
            index = -1;
            if (layout == null) return false;
            index = layout.Zones.FindIndex(zone => zone.Id == address.Zone);
            if (index < 0) return false;
            geometry = CreateGeometry(ZoneLayout.Center(monitor.Screen.WorkingArea));
            zones = LayoutRects(layout, geometry);
            return !zones[index].IsEmpty;
        }

        private bool CurrentLayoutTarget(LayoutDrop drop)
        {
            if (drop.Target.IsEmpty) return false;
            var monitor = LayoutMonitor.FromScreen(Screen.FromPoint(ZoneLayout.Center(drop.Target)));
            if (!string.Equals(drop.Address.Monitor, monitor.Id, StringComparison.OrdinalIgnoreCase)) return false;
            ZoneLayout layout;
            GridGeometry geometry;
            Rectangle[] zones;
            int index;
            return ResolveLayout(drop.Address, monitor, out layout, out geometry, out zones, out index, drop.FromGallery) &&
                zones[index] == drop.Target && Math.Abs(geometry.Scale - drop.Scale) < 0.01f;
        }

        private void ScheduleLayoutDrop(IntPtr window, LayoutDrop drop, Point releasePoint, WindowMoveStart start)
        {
            CancelPendingPlacement();
            uint process = WindowProcess(window);
            if (process == 0) return;
            bool retry = false;
            var timer = new Timer { Interval = PlacementDelayMs };
            _placementTimer = timer;
            timer.Tick += delegate
            {
                if (_placementTimer != timer) return;
                if (_settings.Paused || _dragging || process != WindowProcess(window) || !CurrentLayoutTarget(drop) ||
                    !ApplyWindowRect(window, drop.Target, releasePoint))
                {
                    CancelPendingPlacement();
                    return;
                }
                if (!retry)
                {
                    retry = true;
                    return;
                }
                CancelPendingPlacement();
                if (!WindowMatchesTarget(window, drop.Target, drop.Scale)) return;
                TrackLayoutWindow(window, drop, true, RecordWindowMove(start, drop.Target, drop.Scale));
                if (_settings.Layout.OfferWindows && NativeMethods.GetForegroundWindow() == window)
                {
                    var placed = new Dictionary<IntPtr, LayoutDrop> { { window, drop } };
                    OfferLayoutWindows(drop, placed);
                }
            };
            timer.Start();
        }

        private void OfferLayoutWindows(LayoutDrop anchor, Dictionary<IntPtr, LayoutDrop> placed)
        {
            if (_dragging || _settings.Paused || !_settings.Layout.OfferWindows ||
                !placed.All(item => WindowMatchesTarget(item.Key, item.Value.Target, item.Value.Scale)) ||
                !CurrentLayoutTarget(anchor)) return;

            LayoutMonitor monitor = LayoutMonitor.FromScreen(Screen.FromPoint(ZoneLayout.Center(anchor.Target)));
            ZoneLayout layout;
            GridGeometry geometry;
            Rectangle[] zones;
            int original;
            if (!ResolveLayout(anchor.Address, monitor, out layout, out geometry, out zones, out original, anchor.FromGallery)) return;
            var occupied = new bool[zones.Length];
            foreach (LayoutDrop item in placed.Values)
            {
                int index = layout.Zones.FindIndex(zone => zone.Id == item.Address.Zone);
                if (index >= 0) occupied[index] = true;
            }

            var candidates = new List<WindowPicker.Candidate>();
            bool elevated = Autostart.IsElevated;
            var caption = new StringBuilder(512);
            NativeMethods.EnumWindows(delegate (IntPtr window, IntPtr unused)
            {
                if (placed.ContainsKey(window) || !IsLayoutTopLevel(window)) return true;
                uint process = WindowProcess(window);
                if (process == 0 || process == OwnProcess) return true;
                bool inZone = false;
                if (!NativeMethods.IsIconic(window) && !NativeMethods.IsZoomed(window))
                {
                    Rectangle frame = GetVisibleFrame(window);
                    for (int i = 0; i < zones.Length; i++)
                    {
                        if (!OccupiesLayoutZone(zones[i], frame)) continue;
                        occupied[i] = inZone = true;
                    }
                }
                if (inZone || !IsPickerWindow(window, elevated) || IsNativeSnapped(window)) return true;
                caption.Clear();
                if (NativeMethods.GetWindowText(window, caption, caption.Capacity) > 0 && caption.ToString().Trim().Length > 0)
                    candidates.Add(new WindowPicker.Candidate(window, process, caption.ToString().Trim()));
                return true;
            }, IntPtr.Zero);
            if (candidates.Count == 0) return;
            int next = ZoneLayout.NextEmpty(occupied, index => WindowPicker.HasRoom(zones[index], geometry.Scale));
            if (next < 0) return;
            LayoutDrop destination = DropFor(monitor, layout, next, zones[next], geometry.Scale, anchor.FromGallery);
            ShowWindowPicker(destination.Target, destination.Scale, candidates, delegate (WindowPicker.Candidate selected)
            {
                if (!_settings.Layout.OfferWindows || !CurrentLayoutTarget(destination) ||
                    !CurrentLayoutTarget(anchor) || !placed.All(item => WindowMatchesTarget(item.Key, item.Value.Target, item.Value.Scale)) ||
                    ZoneIsOccupied(destination.Target, selected.Handle) || IsNativeSnapped(selected.Handle)) return;
                PlaceLayoutWindow(selected.Handle, destination, true, delegate
                {
                    placed.Add(selected.Handle, destination);
                    OfferLayoutWindows(anchor, placed);
                });
            });
        }

        private static bool OccupiesLayoutZone(Rectangle zone, Rectangle frame)
        {
            if (zone.IsEmpty || frame.Width <= 0 || frame.Height <= 0) return false;
            Rectangle overlap = Rectangle.Intersect(zone, frame);
            return ZoneLayout.Occupies(zone, frame) && (long)overlap.Width * overlap.Height * 4 >=
                (long)frame.Width * frame.Height * 3;
        }

        private static bool ZoneIsOccupied(Rectangle zone, IntPtr ignoredWindow)
        {
            bool occupied = false;
            NativeMethods.EnumWindows(delegate (IntPtr other, IntPtr unused)
            {
                if (other == ignoredWindow || !IsLayoutTopLevel(other) || NativeMethods.IsIconic(other) ||
                    NativeMethods.IsZoomed(other) || WindowProcess(other) == OwnProcess) return true;
                occupied = OccupiesLayoutZone(zone, GetVisibleFrame(other));
                return !occupied;
            }, IntPtr.Zero);
            return occupied;
        }

        private static bool IsLayoutTopLevel(IntPtr window)
        {
            if (!NativeMethods.IsWindowVisible(window) || NativeMethods.GetAncestor(window, NativeMethods.GA_ROOT) != window)
                return false;
            int style = NativeMethods.GetWindowLong(window, NativeMethods.GWL_EXSTYLE);
            if ((style & NativeMethods.WS_EX_TOOLWINDOW) != 0 ||
                ((style & NativeMethods.WS_EX_APPWINDOW) == 0 && NativeMethods.GetWindow(window, NativeMethods.GW_OWNER) != IntPtr.Zero))
                return false;
            var cls = new StringBuilder(128);
            NativeMethods.GetClassName(window, cls, cls.Capacity);
            string name = cls.ToString();
            if (name == "Progman" || name == "WorkerW" || name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd") return false;
            int cloaked;
            return NativeMethods.DwmGetWindowAttribute(window, NativeMethods.DWMWA_CLOAKED, out cloaked, sizeof(int)) != 0 || cloaked == 0;
        }

        private static bool IsNativeSnapped(IntPtr window)
        {
            bool arranged;
            return NativeMethods.TryIsWindowArranged(window, out arranged) && arranged;
        }

        private static uint WindowProcess(IntPtr window)
        {
            uint process;
            NativeMethods.GetWindowThreadProcessId(window, out process);
            return process;
        }

        private void ApplyNeighborZone(int direction)
        {
            if (_settings.Paused || _dragging || !_settings.Layout.NeighborKeys) return;
            IntPtr window = NativeMethods.GetForegroundWindow();
            if (!IsLayoutTopLevel(window) || WindowProcess(window) == OwnProcess || NativeMethods.IsIconic(window) ||
                !IsPickerWindow(window, Autostart.IsElevated)) return;

            Rectangle frame = GetVisibleFrame(window);
            Point point = ZoneLayout.Center(frame);
            LayoutMonitor monitor = LayoutMonitor.FromScreen(Screen.FromPoint(point));
            ZoneLayout layout = _settings.Layout.Active(monitor.Id);
            if (layout == null) return;
            GridGeometry geometry = CreateGeometry(point);
            Rectangle[] zones = LayoutRects(layout, geometry);
            int current = Array.FindIndex(zones, zone => OccupiesLayoutZone(zone, frame));
            if (current < 0) current = Array.FindIndex(zones, zone => zone.Contains(point));
            int next = ZoneLayout.Neighbor(zones, current >= 0 ? zones[current] : frame, direction, current);
            if (next < 0) return;
            DismissWindowPicker();
            PlaceLayoutWindow(window, DropFor(monitor, layout, next, zones[next], geometry.Scale), true, null);
        }

        private void PlaceLayoutWindow(IntPtr window, LayoutDrop drop, bool userInitiated, Action completed)
        {
            CancelPendingPlacement();
            uint process = WindowProcess(window);
            if (process == 0 || !CurrentLayoutTarget(drop) || (!userInitiated && !CanRestore(window, drop.Target))) return;
            WindowMoveStart start = userInitiated ? CaptureWindowMoveStart(window) : null;
            if (!ApplyWindowRect(window, drop.Target)) return;
            if (userInitiated) NativeMethods.SetForegroundWindow(window);

            var timer = new Timer { Interval = PlacementDelayMs };
            _placementTimer = timer;
            timer.Tick += delegate
            {
                if (_placementTimer != timer) return;
                CancelPendingPlacement();
                if (_settings.Paused || _dragging || process != WindowProcess(window) || !CurrentLayoutTarget(drop) ||
                    (completed != null && NativeMethods.GetForegroundWindow() != window)) return;
                if (!WindowMatchesTarget(window, drop.Target, drop.Scale))
                {
                    if (!userInitiated && !CanRestore(window, drop.Target)) return;
                    if (completed != null && (IsNativeSnapped(window) || ZoneIsOccupied(drop.Target, window))) return;
                    if (!ApplyWindowRect(window, drop.Target) || !WindowMatchesTarget(window, drop.Target, drop.Scale)) return;
                }
                TrackLayoutWindow(window, drop, userInitiated, RecordWindowMove(start, drop.Target, drop.Scale));
                if (completed != null) completed();
            };
            timer.Start();
        }

        private void TrackLayoutWindow(IntPtr window, LayoutDrop drop, bool updateHistory, WindowMove move = null)
        {
            if (!_settings.Layout.Remember || _layoutHistory == null) return;
            LayoutMonitor monitor = LayoutMonitor.FromScreen(Screen.FromPoint(ZoneLayout.Center(drop.Target)));
            if (!monitor.Stable || !string.Equals(drop.Address.Monitor, monitor.Id, StringComparison.OrdinalIgnoreCase) ||
                _settings.Layout.Resolve(monitor.Id, drop.Address.Layout, false) == null)
            {
                _layoutWindows.Remove(window);
                return;
            }
            _layoutWindows[window] = new RememberedLayoutWindow
            {
                Process = WindowProcess(window), Address = drop.Address, Target = drop.Target
            };
            if (!updateHistory) return;
            string application = ApplicationIdentity(window);
            if (application == null) return;
            if (move != null)
            {
                move.Application = application;
                move.PreviousZone = _layoutHistory.Find(application);
                move.PlacedZone = drop.Address;
            }
            _historyDirty = _layoutHistory.Put(application, drop.Address) || _historyDirty;
            SaveLayoutHistory();
        }

        private void SaveLayoutHistory()
        {
            if (!_historyDirty) return;
            try
            {
                _layoutHistory.Save(LayoutHistoryPath);
                _historyDirty = false;
            }
            catch (Exception ex) { Log.Write("Layout history", ex); }
        }

        private static string LayoutHistoryPath { get { return Path.Combine(Settings.DataDirectory, "LayoutHistory.txt"); } }

        private void ConfigureLayoutHistory()
        {
            if (!_settings.Layout.Remember)
            {
                StopLayoutHistory();
                return;
            }
            if (_layoutHistory != null) return;
            _layoutHistory = LayoutHistory.Read(LayoutHistoryPath);
            _newWindowsTimer = new Timer { Interval = 200 };
            _newWindowsTimer.Tick += delegate { RestoreNewWindows(); };
            _displaysTimer = new Timer { Interval = 650 };
            _displaysTimer.Tick += delegate { _displaysTimer.Stop(); RestoreAfterDisplayChange(); };
            _layoutCreateProc = OnLayoutWindowEvent;
            _layoutCreateHook = NativeMethods.SetWinEventHook(ObjectCreateEvent, ObjectDestroyEvent, IntPtr.Zero,
                _layoutCreateProc, 0, 0, NativeMethods.WINEVENT_OUTOFCONTEXT | NativeMethods.WINEVENT_SKIPOWNPROCESS);
            if (_layoutCreateHook == IntPtr.Zero) Log.Write("Layout history", "Could not register the window creation hook.");
        }

        private void StopLayoutHistory()
        {
            if (_layoutCreateHook != IntPtr.Zero) { NativeMethods.UnhookWinEvent(_layoutCreateHook); _layoutCreateHook = IntPtr.Zero; }
            if (_newWindowsTimer != null) { _newWindowsTimer.Dispose(); _newWindowsTimer = null; }
            if (_displaysTimer != null) { _displaysTimer.Dispose(); _displaysTimer = null; }
            _newWindows.Clear();
            _layoutWindows.Clear();
            _layoutHistory = null;
            _historyDirty = false;
        }

        private void LayoutDisplaysChanged(object sender, EventArgs args)
        {
            try
            {
                _overlay.BeginInvoke((MethodInvoker)delegate
                {
                    DismissWindowPicker();
                    _lastWindowMove = null;
                    _dragMoveStart = _observedMoveStart = null;
                    _mouseLayoutDrag = false;
                    if (_mode == Mode.Layout || !_layoutMouseTarget.IsEmpty) ExitGridMode();
                    else ClearMouseLayoutTarget();
                    if (_displaysTimer == null) return;
                    if (_layoutWindows.Count > 0)
                    {
                        Dictionary<string, LayoutMonitor> attached = LayoutMonitor.Attached();
                        foreach (RememberedLayoutWindow item in _layoutWindows.Values)
                        {
                            item.Retries = 0;
                            if (!attached.ContainsKey(item.Address.Monitor)) item.AwaitingDisplay = true;
                        }
                    }
                    _displaysTimer.Stop();
                    _displaysTimer.Start();
                });
            }
            catch (InvalidOperationException) { }
        }

        private void OnLayoutWindowEvent(IntPtr hook, uint type, IntPtr window, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != 0 || idChild != 0 || window == IntPtr.Zero || _newWindowsTimer == null) return;
            if (type == ObjectDestroyEvent)
            {
                _layoutWindows.Remove(window);
                _newWindows.Remove(window);
                return;
            }
            if (_settings.Paused || _newWindows.Count >= 64 ||
                NativeMethods.GetAncestor(window, NativeMethods.GA_ROOT) != window) return;
            uint process = WindowProcess(window);
            if (process == 0 || process == OwnProcess) return;
            DateTime now = DateTime.UtcNow;
            _newWindows[window] = new PendingLayoutWindow { Process = process, Due = now.AddMilliseconds(600), Expires = now.AddSeconds(3) };
            _newWindowsTimer.Start();
        }

        private void RestoreNewWindows()
        {
            if (_settings.Paused) { _newWindows.Clear(); _newWindowsTimer.Stop(); return; }
            DateTime now = DateTime.UtcNow;
            foreach (KeyValuePair<IntPtr, PendingLayoutWindow> item in _newWindows.ToArray())
            {
                IntPtr window = item.Key;
                PendingLayoutWindow pending = item.Value;
                if (now >= pending.Expires || pending.Process != WindowProcess(window))
                {
                    _newWindows.Remove(window);
                    continue;
                }
                if (now < pending.Due || _dragging || _windowPicker != null || _placementTimer != null ||
                    !NativeMethods.IsWindowVisible(window)) continue;
                _newWindows.Remove(window);
                if (!IsLayoutTopLevel(window) || WindowProcess(window) == OwnProcess) continue;
                string application = ApplicationIdentity(window);
                LayoutAddress address = application == null ? null : _layoutHistory.Find(application);
                if (address == null) continue;
                LayoutMonitor monitor;
                if (!LayoutMonitor.Attached().TryGetValue(address.Monitor, out monitor) || !monitor.Stable) continue;
                ZoneLayout layout;
                GridGeometry geometry;
                Rectangle[] zones;
                int index;
                if (!ResolveLayout(address, monitor, out layout, out geometry, out zones, out index)) continue;
                PlaceLayoutWindow(window, DropFor(monitor, layout, index, zones[index], geometry.Scale), false, null);
            }
            if (_newWindows.Count == 0) _newWindowsTimer.Stop();
        }

        private void RestoreAfterDisplayChange()
        {
            if (_settings.Paused || _layoutWindows.Count == 0) return;
            if (_dragging || _placementTimer != null) { _displaysTimer.Start(); return; }
            Dictionary<string, LayoutMonitor> attached = LayoutMonitor.Attached();
            foreach (KeyValuePair<IntPtr, RememberedLayoutWindow> item in _layoutWindows.ToArray())
            {
                IntPtr window = item.Key;
                RememberedLayoutWindow remembered = item.Value;
                if (remembered.Process == 0 || remembered.Process != WindowProcess(window))
                {
                    _layoutWindows.Remove(window);
                    continue;
                }
                LayoutMonitor monitor;
                if (!attached.TryGetValue(remembered.Address.Monitor, out monitor))
                {
                    remembered.AwaitingDisplay = true;
                    continue;
                }
                ZoneLayout layout;
                GridGeometry geometry;
                Rectangle[] zones;
                int index;
                if (!monitor.Stable || !ResolveLayout(remembered.Address, monitor, out layout, out geometry, out zones, out index))
                {
                    _layoutWindows.Remove(window);
                    continue;
                }
                Rectangle target = zones[index];
                if (!remembered.AwaitingDisplay && target == remembered.Target) continue;

                // Confirm on the next tick to allow a cross-DPI move to settle.
                if (WindowMatchesTarget(window, target, geometry.Scale))
                {
                    remembered.Target = target;
                    remembered.AwaitingDisplay = false;
                    continue;
                }
                if (remembered.Retries >= 2 || !CanRestore(window, target)) continue;
                remembered.Retries++;
                if (ApplyWindowRect(window, target)) _displaysTimer.Start();
            }
        }

        private bool CanRestore(IntPtr window, Rectangle target)
        {
            return IsLayoutTopLevel(window) && !NativeMethods.IsIconic(window) && !NativeMethods.IsZoomed(window) &&
                !IsNativeSnapped(window) && IsPickerWindow(window, Autostart.IsElevated) && !ZoneIsOccupied(target, window);
        }

        private static string ApplicationIdentity(IntPtr window)
        {
            uint pid = WindowProcess(window);
            if (pid == 0 || pid == OwnProcess) return null;
            IntPtr process = NativeMethods.OpenProcess(QueryLimitedInformation, false, pid);
            if (process == IntPtr.Zero) return null;
            try
            {
                var image = new StringBuilder(768);
                int capacity = image.Capacity;
                if (!QueryFullProcessImageName(process, 0, image, ref capacity) || capacity == 0 ||
                    string.Equals(Path.GetFileName(image.ToString()), "ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
                    return null;
                var cls = new StringBuilder(192);
                if (NativeMethods.GetClassName(window, cls, cls.Capacity) == 0) return null;
                return image.ToString() + "|" + cls;
            }
            finally { NativeMethods.CloseHandle(process); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int length);
    }
}

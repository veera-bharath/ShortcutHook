using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace ShortcutHookDaemon;

public struct TouchpadContact
{
    public int Id;
    public double X; // Normalized 0.0 to 1.0
    public double Y; // Normalized 0.0 to 1.0
    public int RawX;
    public int RawY;

    public TouchpadContact(int id, double x, double y, int rawX = 0, int rawY = 0)
    {
        Id = id;
        X = Math.Clamp(x, 0.0, 1.0);
        Y = Math.Clamp(y, 0.0, 1.0);
        RawX = rawX;
        RawY = rawY;
    }
}

public class TouchpadGestureRecognizer
{
    public event Action<string>? GestureDetected;

    private readonly object _lock = new();

    private enum EdgeZone { None, Left, Right, Top, Bottom }
    private enum CornerZone { None, TopLeft, TopRight, BottomLeft, BottomRight }

    // Session tracking
    private bool _sessionActive;
    private long _sessionStartTime;
    private int _sessionPeakFingers;
    private double _initialCentroidX;
    private double _initialCentroidY;
    private double _prevCentroidX;
    private double _prevCentroidY;
    private double _maxDisplacement;
    private EdgeZone _sessionEdgeZone;
    private CornerZone _sessionCornerZone;

    private double _prevAngle;
    private double _accumulatedAngle;
    private double _initialDistance;
    private double _prevDistance;

    private bool _holdFired;
    private bool _slideFired;
    private bool _pinchFired;
    private long _lastEdgeSlideTime;

    // Multi-tap tracking
    private int _tap3Count;
    private long _lastTap3Time;
    private System.Threading.Timer? _tap3Timer;

    private int _tap4Count;
    private long _lastTap4Time;
    private System.Threading.Timer? _tap4Timer;

    private const int TAP_WINDOW_MS = 280;
    private const int HOLD_TIME_MS = 400;
    private const double JITTER_THRESHOLD = 0.045;
    private const double SLIDE_THRESHOLD = 0.10;
    private const double ROTATE_THRESHOLD = 0.55; // ~31.5 degrees

    public void ProcessContacts(IReadOnlyList<TouchpadContact> contacts, long timestampMs)
    {
        lock (_lock)
        {
            if (contacts == null || contacts.Count == 0)
            {
                if (_sessionActive)
                {
                    EndSession(timestampMs);
                }
                return;
            }

            if (!_sessionActive)
            {
                StartSession(contacts, timestampMs);
            }
            else
            {
                UpdateSession(contacts, timestampMs);
            }
        }
    }

    private void StartSession(IReadOnlyList<TouchpadContact> contacts, long timestampMs)
    {
        _sessionActive = true;
        _sessionStartTime = timestampMs;
        _sessionPeakFingers = contacts.Count;

        ComputeCentroid(contacts, out _initialCentroidX, out _initialCentroidY);
        _prevCentroidX = _initialCentroidX;
        _prevCentroidY = _initialCentroidY;
        _maxDisplacement = 0.0;

        _sessionEdgeZone = DetermineEdgeZone(_initialCentroidX, _initialCentroidY);
        _sessionCornerZone = DetermineCornerZone(_initialCentroidX, _initialCentroidY);

        _prevAngle = ComputeAngle(contacts, _initialCentroidX, _initialCentroidY);
        _accumulatedAngle = 0.0;

        _initialDistance = ComputeSpread(contacts, _initialCentroidX, _initialCentroidY);
        _prevDistance = _initialDistance;

        _holdFired = false;
        _slideFired = false;
        _pinchFired = false;
        _lastEdgeSlideTime = 0;
    }

    private void UpdateSession(IReadOnlyList<TouchpadContact> contacts, long timestampMs)
    {
        int count = contacts.Count;
        if (count > _sessionPeakFingers)
        {
            _sessionPeakFingers = count;
        }

        ComputeCentroid(contacts, out double cx, out double cy);
        double dx = cx - _initialCentroidX;
        double dy = cy - _initialCentroidY;
        double distFromStart = Math.Sqrt(dx * dx + dy * dy);
        if (distFromStart > _maxDisplacement)
        {
            _maxDisplacement = distFromStart;
        }

        long elapsed = timestampMs - _sessionStartTime;

        // 1. Stationary Hold Check (2, 3, 4 fingers resting stationary for >400ms)
        if (!_holdFired && !_slideFired && !_pinchFired && elapsed >= HOLD_TIME_MS)
        {
            if (_maxDisplacement < JITTER_THRESHOLD)
            {
                if (count == 2)
                {
                    FireGesture("2f-hold");
                    _holdFired = true;
                }
                else if (count == 3)
                {
                    FireGesture("3f-hold");
                    _holdFired = true;
                }
                else if (count == 4)
                {
                    FireGesture("4f-hold");
                    _holdFired = true;
                }
            }
        }

        // 2. Edge Slide Zones
        if (_sessionEdgeZone != EdgeZone.None && !_holdFired)
        {
            CheckEdgeSlide(dx, dy, timestampMs);
        }

        // 3. Rotational Gestures (2, 3, 4 fingers)
        if (count >= 2 && count <= 4 && !_holdFired && _sessionEdgeZone == EdgeZone.None)
        {
            double angle = ComputeAngle(contacts, cx, cy);
            double dAngle = angle - _prevAngle;
            while (dAngle > Math.PI) dAngle -= 2 * Math.PI;
            while (dAngle < -Math.PI) dAngle += 2 * Math.PI;

            _accumulatedAngle += dAngle;
            _prevAngle = angle;

            if (_accumulatedAngle >= ROTATE_THRESHOLD)
            {
                FireGesture($"{count}f-rotate-cw");
                _accumulatedAngle = 0.0;
                _slideFired = true;
            }
            else if (_accumulatedAngle <= -ROTATE_THRESHOLD)
            {
                FireGesture($"{count}f-rotate-ccw");
                _accumulatedAngle = 0.0;
                _slideFired = true;
            }
        }

        // 4. Pinch Gestures (2 fingers and 5 fingers)
        if (count == 2 && !_holdFired && !_slideFired)
        {
            double dist = ComputeDistance(contacts[0], contacts[1]);
            if (_initialDistance > 0.04)
            {
                double ratio = dist / _initialDistance;
                if (!_pinchFired)
                {
                    if (ratio < 0.65)
                    {
                        FireGesture("2f-pinch-in");
                        _pinchFired = true;
                        _slideFired = true;
                    }
                    else if (ratio > 1.35)
                    {
                        FireGesture("2f-pinch-out");
                        _pinchFired = true;
                        _slideFired = true;
                    }
                }
            }
        }
        else if (count == 5 && !_holdFired && !_slideFired)
        {
            double spread = ComputeSpread(contacts, cx, cy);
            if (_initialDistance > 0.04)
            {
                double ratio = spread / _initialDistance;
                if (!_pinchFired && ratio < 0.65)
                {
                    FireGesture("5f-pinch-in");
                    _pinchFired = true;
                    _slideFired = true;
                }
            }
        }

        // 5. Multi-Finger Swipes & Slides (3 and 4 fingers)
        if ((count == 3 || count == 4) && !_holdFired && !_slideFired && !_pinchFired && _sessionEdgeZone == EdgeZone.None)
        {
            if (Math.Abs(_accumulatedAngle) < 0.35)
            {
                if (Math.Abs(dy) >= SLIDE_THRESHOLD && Math.Abs(dy) > 1.25 * Math.Abs(dx))
                {
                    if (dy < 0) FireGesture($"{count}f-slide-up");
                    else FireGesture($"{count}f-slide-down");
                    _slideFired = true;
                }
                else if (Math.Abs(dx) >= SLIDE_THRESHOLD && Math.Abs(dx) > 1.25 * Math.Abs(dy))
                {
                    if (dx < 0) FireGesture($"{count}f-slide-left");
                    else FireGesture($"{count}f-slide-right");
                    _slideFired = true;
                }
            }
        }

        _prevCentroidX = cx;
        _prevCentroidY = cy;
    }

    private void CheckEdgeSlide(double dx, double dy, long timestampMs)
    {
        if (timestampMs - _lastEdgeSlideTime < 180) return;

        bool fired = false;
        switch (_sessionEdgeZone)
        {
            case EdgeZone.Left:
                if (Math.Abs(dy) >= 0.08 && Math.Abs(dy) > Math.Abs(dx))
                {
                    FireGesture(dy < 0 ? "edge-left-up" : "edge-left-down");
                    fired = true;
                }
                break;
            case EdgeZone.Right:
                if (Math.Abs(dy) >= 0.08 && Math.Abs(dy) > Math.Abs(dx))
                {
                    FireGesture(dy < 0 ? "edge-right-up" : "edge-right-down");
                    fired = true;
                }
                break;
            case EdgeZone.Top:
                if (Math.Abs(dx) >= 0.08 && Math.Abs(dx) > Math.Abs(dy))
                {
                    FireGesture(dx < 0 ? "edge-top-left" : "edge-top-right");
                    fired = true;
                }
                break;
            case EdgeZone.Bottom:
                if (Math.Abs(dx) >= 0.08 && Math.Abs(dx) > Math.Abs(dy))
                {
                    FireGesture(dx < 0 ? "edge-bottom-left" : "edge-bottom-right");
                    fired = true;
                }
                break;
        }

        if (fired)
        {
            _lastEdgeSlideTime = timestampMs;
            _slideFired = true;
            // Shift initial centroid along slide axis so consecutive slides can trigger
            _initialCentroidX = _prevCentroidX;
            _initialCentroidY = _prevCentroidY;
        }
    }

    private void EndSession(long timestampMs)
    {
        long duration = timestampMs - _sessionStartTime;
        _sessionActive = false;

        // If a hold or slide or pinch fired, do not fire a tap
        if (_holdFired || _slideFired || _pinchFired) return;

        // Check for Tap
        if (duration <= 340 && _maxDisplacement <= JITTER_THRESHOLD)
        {
            if (_sessionPeakFingers == 1 && _sessionCornerZone != CornerZone.None)
            {
                switch (_sessionCornerZone)
                {
                    case CornerZone.TopLeft: FireGesture("corner-top-left"); break;
                    case CornerZone.TopRight: FireGesture("corner-top-right"); break;
                    case CornerZone.BottomLeft: FireGesture("corner-bottom-left"); break;
                    case CornerZone.BottomRight: FireGesture("corner-bottom-right"); break;
                }
            }
            else if (_sessionPeakFingers == 3)
            {
                Handle3FingerTap(timestampMs);
            }
            else if (_sessionPeakFingers == 4)
            {
                Handle4FingerTap(timestampMs);
            }
            else if (_sessionPeakFingers == 5)
            {
                FireGesture("5f-tap");
            }
        }
    }

    private void Handle3FingerTap(long timestampMs)
    {
        _tap3Timer?.Dispose();
        _tap3Timer = null;

        if (timestampMs - _lastTap3Time <= TAP_WINDOW_MS)
        {
            _tap3Count++;
        }
        else
        {
            _tap3Count = 1;
        }
        _lastTap3Time = timestampMs;

        if (_tap3Count >= 3)
        {
            _tap3Count = 0;
            FireGesture("3f-triple-tap");
        }
        else
        {
            _tap3Timer = new System.Threading.Timer(_ =>
            {
                lock (_lock)
                {
                    if (_tap3Count == 1) FireGesture("3f-tap");
                    else if (_tap3Count == 2) FireGesture("3f-double-tap");
                    _tap3Count = 0;
                }
            }, null, TAP_WINDOW_MS, Timeout.Infinite);
        }
    }

    private void Handle4FingerTap(long timestampMs)
    {
        _tap4Timer?.Dispose();
        _tap4Timer = null;

        if (timestampMs - _lastTap4Time <= TAP_WINDOW_MS)
        {
            _tap4Count++;
        }
        else
        {
            _tap4Count = 1;
        }
        _lastTap4Time = timestampMs;

        if (_tap4Count >= 3)
        {
            _tap4Count = 0;
            FireGesture("4f-triple-tap");
        }
        else
        {
            _tap4Timer = new System.Threading.Timer(_ =>
            {
                lock (_lock)
                {
                    if (_tap4Count == 1) FireGesture("4f-tap");
                    else if (_tap4Count == 2) FireGesture("4f-double-tap");
                    _tap4Count = 0;
                }
            }, null, TAP_WINDOW_MS, Timeout.Infinite);
        }
    }

    private void FireGesture(string gesture)
    {
        try
        {
            GestureDetected?.Invoke(gesture);
        }
        catch { }
    }

    private static void ComputeCentroid(IReadOnlyList<TouchpadContact> contacts, out double cx, out double cy)
    {
        double sumX = 0;
        double sumY = 0;
        for (int i = 0; i < contacts.Count; i++)
        {
            sumX += contacts[i].X;
            sumY += contacts[i].Y;
        }
        cx = sumX / contacts.Count;
        cy = sumY / contacts.Count;
    }

    private static double ComputeAngle(IReadOnlyList<TouchpadContact> contacts, double cx, double cy)
    {
        if (contacts.Count < 2) return 0.0;
        if (contacts.Count == 2)
        {
            return Math.Atan2(contacts[1].Y - contacts[0].Y, contacts[1].X - contacts[0].X);
        }

        // For 3 or 4 contacts: average angle relative to centroid
        double sumSin = 0;
        double sumCos = 0;
        for (int i = 0; i < contacts.Count; i++)
        {
            double a = Math.Atan2(contacts[i].Y - cy, contacts[i].X - cx);
            sumSin += Math.Sin(a);
            sumCos += Math.Cos(a);
        }
        return Math.Atan2(sumSin, sumCos);
    }

    private static double ComputeDistance(TouchpadContact a, TouchpadContact b)
    {
        double dx = a.X - b.X;
        double dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private static double ComputeSpread(IReadOnlyList<TouchpadContact> contacts, double cx, double cy)
    {
        if (contacts.Count < 2) return 0.0;
        double sumDist = 0.0;
        for (int i = 0; i < contacts.Count; i++)
        {
            double dx = contacts[i].X - cx;
            double dy = contacts[i].Y - cy;
            sumDist += Math.Sqrt(dx * dx + dy * dy);
        }
        return sumDist / contacts.Count;
    }

    private static EdgeZone DetermineEdgeZone(double x, double y)
    {
        if (x < 0.15) return EdgeZone.Left;
        if (x > 0.85) return EdgeZone.Right;
        if (y < 0.15) return EdgeZone.Top;
        if (y > 0.85) return EdgeZone.Bottom;
        return EdgeZone.None;
    }

    private static CornerZone DetermineCornerZone(double x, double y)
    {
        if (x < 0.20 && y < 0.20) return CornerZone.TopLeft;
        if (x > 0.80 && y < 0.20) return CornerZone.TopRight;
        if (x < 0.20 && y > 0.80) return CornerZone.BottomLeft;
        if (x > 0.80 && y > 0.80) return CornerZone.BottomRight;
        return CornerZone.None;
    }
}

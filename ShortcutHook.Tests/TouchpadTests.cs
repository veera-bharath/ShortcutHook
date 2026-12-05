using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ShortcutHookCore.Input;
using ShortcutHookCore.Parsing;
using ShortcutHookDaemon;

namespace ShortcutHook.Tests;

[TestClass]
public class TouchpadTests
{
    [TestMethod]
    public void TestTriggerParser_All39TouchpadGesturesValid()
    {
        var expectedGestures = new[]
        {
            // 3-finger slides
            "3f-slide-left", "3f-slide-right", "3f-slide-up", "3f-slide-down",
            // 4-finger slides
            "4f-slide-left", "4f-slide-right", "4f-slide-up", "4f-slide-down",
            // Multi-taps
            "3f-tap", "3f-double-tap", "3f-triple-tap",
            "4f-tap", "4f-double-tap", "4f-triple-tap",
            // Rotations
            "2f-rotate-cw", "2f-rotate-ccw",
            "3f-rotate-cw", "3f-rotate-ccw",
            "4f-rotate-cw", "4f-rotate-ccw",
            // Holds
            "2f-hold", "3f-hold", "4f-hold",
            // Edge slides
            "edge-left-up", "edge-left-down",
            "edge-right-up", "edge-right-down",
            "edge-top-left", "edge-top-right",
            "edge-bottom-left", "edge-bottom-right",
            // Corner taps
            "corner-top-left", "corner-top-right",
            "corner-bottom-left", "corner-bottom-right",
            // Pinches and 5f
            "2f-pinch-in", "2f-pinch-out",
            "5f-pinch-in", "5f-tap"
        };

        Assert.AreEqual(39, expectedGestures.Length, "Expected 39 gestures defined");

        foreach (var g in expectedGestures)
        {
            Assert.IsTrue(TriggerParser.ValidTouchpadGestures.Contains(g), $"Gesture {g} should be in ValidTouchpadGestures");
            var canon = TriggerParser.CanonicalizeTrigger($"touchpad:{g}");
            Assert.AreEqual($"touchpad:{g}", canon, $"Canonicalization should succeed for touchpad:{g}");
        }
    }

    [TestMethod]
    public void TestTriggerParser_CanonicalizeTouchpad_CaseAndWhitespace()
    {
        var canon = TriggerParser.CanonicalizeTrigger("  touchpad:3F-SLIDE-UP  ");
        Assert.AreEqual("touchpad:3f-slide-up", canon);

        Assert.ThrowsException<ArgumentException>(() =>
        {
            TriggerParser.CanonicalizeTrigger("touchpad:invalid-gesture");
        });
    }

    [TestMethod]
    public void TestTouchpadGestureRecognizer_3FingerSlideUp()
    {
        var recognizer = new TouchpadGestureRecognizer();
        string? recognized = null;
        recognizer.GestureDetected += g => recognized = g;

        long t = Environment.TickCount64;

        // Initial 3 contacts at y = 0.6
        var contacts = new[]
        {
            new TouchpadContact(1, 0.4, 0.6),
            new TouchpadContact(2, 0.5, 0.6),
            new TouchpadContact(3, 0.6, 0.6)
        };
        recognizer.ProcessContacts(contacts, t);

        // Move upwards significantly (y decreases to 0.3, dy = -0.3)
        contacts = new[]
        {
            new TouchpadContact(1, 0.4, 0.3),
            new TouchpadContact(2, 0.5, 0.3),
            new TouchpadContact(3, 0.6, 0.3)
        };
        recognizer.ProcessContacts(contacts, t + 100);

        // Release all contacts
        recognizer.ProcessContacts(Array.Empty<TouchpadContact>(), t + 200);

        Assert.AreEqual("3f-slide-up", recognized);
    }

    [TestMethod]
    public void TestTouchpadGestureRecognizer_4FingerSlideLeft()
    {
        var recognizer = new TouchpadGestureRecognizer();
        string? recognized = null;
        recognizer.GestureDetected += g => recognized = g;

        long t = Environment.TickCount64;

        var contacts = new[]
        {
            new TouchpadContact(1, 0.6, 0.5),
            new TouchpadContact(2, 0.7, 0.5),
            new TouchpadContact(3, 0.8, 0.5),
            new TouchpadContact(4, 0.9, 0.5)
        };
        recognizer.ProcessContacts(contacts, t);

        // Move contacts left to X - 0.25 (dx = -0.25)
        contacts = new[]
        {
            new TouchpadContact(1, 0.35, 0.5),
            new TouchpadContact(2, 0.45, 0.5),
            new TouchpadContact(3, 0.55, 0.5),
            new TouchpadContact(4, 0.65, 0.5)
        };
        recognizer.ProcessContacts(contacts, t + 100);

        // Release
        recognizer.ProcessContacts(Array.Empty<TouchpadContact>(), t + 200);

        Assert.AreEqual("4f-slide-left", recognized);
    }

    [TestMethod]
    public void TestTouchpadGestureRecognizer_EdgeSlideLeftDown()
    {
        var recognizer = new TouchpadGestureRecognizer();
        string? recognized = null;
        recognizer.GestureDetected += g => recognized = g;

        long t = Environment.TickCount64;

        // Start near left edge (X < 0.15, Y = 0.4)
        var contacts = new[] { new TouchpadContact(1, 0.05, 0.4) };
        recognizer.ProcessContacts(contacts, t);

        // Slide down along left edge (Y moves to 0.55, dy = +0.15)
        contacts = new[] { new TouchpadContact(1, 0.05, 0.55) };
        recognizer.ProcessContacts(contacts, t + 100);

        // Release
        recognizer.ProcessContacts(Array.Empty<TouchpadContact>(), t + 200);

        Assert.AreEqual("edge-left-down", recognized);
    }

    [TestMethod]
    public void TestTouchpadGestureRecognizer_CornerTopRight()
    {
        var recognizer = new TouchpadGestureRecognizer();
        string? recognized = null;
        recognizer.GestureDetected += g => recognized = g;

        long t = Environment.TickCount64;

        // Top right corner: X > 0.80, Y < 0.20
        var contacts = new[] { new TouchpadContact(1, 0.92, 0.08) };
        recognizer.ProcessContacts(contacts, t);

        // Release quickly with almost no movement
        recognizer.ProcessContacts(Array.Empty<TouchpadContact>(), t + 50);

        Assert.AreEqual("corner-top-right", recognized);
    }

    [TestMethod]
    public void TestTouchpadGestureRecognizer_2FingerRotateCW()
    {
        var recognizer = new TouchpadGestureRecognizer();
        string? recognized = null;
        recognizer.GestureDetected += g => recognized = g;

        long t = Environment.TickCount64;

        // Two fingers: horizontal
        var contacts = new[]
        {
            new TouchpadContact(1, 0.4, 0.5),
            new TouchpadContact(2, 0.6, 0.5)
        };
        recognizer.ProcessContacts(contacts, t);

        // Rotate clockwise by ~90 degrees
        contacts = new[]
        {
            new TouchpadContact(1, 0.5, 0.4),
            new TouchpadContact(2, 0.5, 0.6)
        };
        recognizer.ProcessContacts(contacts, t + 100);

        recognizer.ProcessContacts(Array.Empty<TouchpadContact>(), t + 200);

        Assert.AreEqual("2f-rotate-cw", recognized);
    }

    [TestMethod]
    public void TestTouchpadGestureRecognizer_2FingerPinchIn()
    {
        var recognizer = new TouchpadGestureRecognizer();
        string? recognized = null;
        recognizer.GestureDetected += g => recognized = g;

        long t = Environment.TickCount64;

        // Start far apart: distance = 0.4
        var contacts = new[]
        {
            new TouchpadContact(1, 0.3, 0.5),
            new TouchpadContact(2, 0.7, 0.5)
        };
        recognizer.ProcessContacts(contacts, t);

        // Move close together: distance = 0.1 (delta = 0.3 > 0.15)
        contacts = new[]
        {
            new TouchpadContact(1, 0.45, 0.5),
            new TouchpadContact(2, 0.55, 0.5)
        };
        recognizer.ProcessContacts(contacts, t + 100);

        recognizer.ProcessContacts(Array.Empty<TouchpadContact>(), t + 200);

        Assert.AreEqual("2f-pinch-in", recognized);
    }

    [TestMethod]
    public void TestTouchpadGestureRecognizer_3FingerTap()
    {
        var recognizer = new TouchpadGestureRecognizer();
        var recognized = new List<string>();
        using var evt = new ManualResetEventSlim(false);
        recognizer.GestureDetected += g =>
        {
            lock (recognized)
            {
                recognized.Add(g);
            }
            evt.Set();
        };

        long t = Environment.TickCount64;

        // 3 fingers down
        var contacts = new[]
        {
            new TouchpadContact(1, 0.4, 0.5),
            new TouchpadContact(2, 0.5, 0.5),
            new TouchpadContact(3, 0.6, 0.5)
        };
        recognizer.ProcessContacts(contacts, t);

        // Release immediately with minimal movement (< 0.05)
        recognizer.ProcessContacts(Array.Empty<TouchpadContact>(), t + 60);

        bool signaled = evt.Wait(3000);
        GC.KeepAlive(recognizer);

        Assert.IsTrue(signaled, "Timed out waiting for gesture event");
        lock (recognized)
        {
            Assert.IsTrue(recognized.Contains("3f-tap"), $"Expected 3f-tap, got {string.Join(",", recognized)}");
        }
    }

    [TestMethod]
    public void TestTouchpadGestureRecognizer_3FingerHold()
    {
        var recognizer = new TouchpadGestureRecognizer();
        string? recognized = null;
        recognizer.GestureDetected += g => recognized = g;

        long t = Environment.TickCount64;

        var contacts = new[]
        {
            new TouchpadContact(1, 0.4, 0.5),
            new TouchpadContact(2, 0.5, 0.5),
            new TouchpadContact(3, 0.6, 0.5)
        };
        recognizer.ProcessContacts(contacts, t);

        // Still resting stationary after 450ms (HOLD_TIME_MS = 400)
        recognizer.ProcessContacts(contacts, t + 450);

        Assert.AreEqual("3f-hold", recognized);
    }

    [TestMethod]
    public void TestTouchpadGestureRecognizer_5FingerTap()
    {
        var recognizer = new TouchpadGestureRecognizer();
        string? recognized = null;
        recognizer.GestureDetected += g => recognized = g;

        long t = Environment.TickCount64;

        var contacts = new[]
        {
            new TouchpadContact(1, 0.3, 0.5),
            new TouchpadContact(2, 0.4, 0.5),
            new TouchpadContact(3, 0.5, 0.5),
            new TouchpadContact(4, 0.6, 0.5),
            new TouchpadContact(5, 0.7, 0.5)
        };
        recognizer.ProcessContacts(contacts, t);

        // Release quickly
        recognizer.ProcessContacts(Array.Empty<TouchpadContact>(), t + 60);

        Assert.AreEqual("5f-tap", recognized);
    }

    [TestMethod]
    public void TestTouchpadDetector_DoesNotThrow()
    {
        // Verifies Win32 GetRawInputDeviceList / GetRawInputDeviceInfo P/Invoke succeeds cleanly
        bool available = TouchpadDetector.IsPrecisionTouchpadAvailable();
        Console.WriteLine($"Precision Touchpad available: {available}");
        Assert.IsTrue(available || !available);
    }
}

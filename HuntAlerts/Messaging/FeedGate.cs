using System;

namespace HuntAlerts.Messaging;

internal sealed class FeedGate
{
    private readonly object sync = new();
    private long windowStarted = Environment.TickCount64;
    private int inWindow, pending;

    public bool TrySchedule(string message, Action schedule)
    {
        if (string.IsNullOrEmpty(message) || message.Length > 8192) return false;
        lock (sync)
        {
            var now = Environment.TickCount64;
            if (now - windowStarted >= 10000) { windowStarted = now; inWindow = 0; }
            if (inWindow >= 60 || pending >= 32) return false;
            inWindow++;
            pending++;
        }
        try { schedule(); return true; }
        catch { Complete(); throw; }
    }

    public void Complete() { lock (sync) { if (pending > 0) pending--; } }
}

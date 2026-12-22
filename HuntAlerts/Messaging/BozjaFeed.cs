using System;
using System.Collections.Generic;
using System.Linq;
using HuntAlerts.Helpers;

namespace HuntAlerts.Messaging;

/// Limits for the Bozja feed. Kept out of HuntSocketConnection so upstream merges stay easy and the tests can run it.
internal static class BozjaFeed
{
    public const int MaxRoles = 25, MaxImages = 10;

    /// Runs handle through dispatch if the gate lets the message in, and gives its slot back however handle ends.
    public static bool Run(FeedGate gate, string message, Action<Action> dispatch, Action handle, Action<Exception> log) =>
        gate.TrySchedule(message, () => dispatch(() =>
        {
            try { handle(); }
            catch (Exception e) { log(e); }
            finally { gate.Complete(); }
        }));

    /// The text cut to max characters, never in the middle of a surrogate pair.
    public static string? Text(string? text, int max) =>
        text == null || text.Length <= max ? text : text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)];

    public static List<string> Images(IEnumerable<string?>? images) =>
        (images ?? []).Where(i => ImageLink.TryParse(i, out _)).Take(MaxImages).ToList()!;
}

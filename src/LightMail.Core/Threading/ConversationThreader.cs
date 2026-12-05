using System.Text.RegularExpressions;
using LightMail.Core.Models;

namespace LightMail.Core.Threading;

public sealed record ConversationThread(
    string ThreadKey,
    MailMessageItem LatestMessage,
    IReadOnlyList<MailMessageItem> Messages,
    bool HasUnread,
    bool HasFlagged)
{
    public MailMessageItem ToSummaryItem() => LatestMessage with
    {
        ThreadCount = Messages.Count,
        IsUnread = HasUnread,
        IsFlagged = HasFlagged
    };
}

public static partial class ConversationThreader
{
    [GeneratedRegex(@"^\s*((re|fwd|fw|aw|sv|tr)\s*(\[\d+\])?:\s*)+", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex SubjectPrefixRegex();

    public static string NormalizeSubject(string? subject)
    {
        if (string.IsNullOrWhiteSpace(subject))
        {
            return "(no subject)";
        }

        var stripped = SubjectPrefixRegex().Replace(subject.Trim(), string.Empty).Trim();
        return string.IsNullOrWhiteSpace(stripped) ? "(no subject)" : stripped.ToLowerInvariant();
    }

    public static IReadOnlyList<ConversationThread> GroupIntoThreads(IEnumerable<MailMessageItem> messages)
    {
        var groups = messages
            .GroupBy(m => $"{m.AccountId}::{NormalizeSubject(m.Subject)}", StringComparer.OrdinalIgnoreCase);

        var threads = new List<ConversationThread>();
        foreach (var group in groups)
        {
            var ordered = group.OrderBy(m => m.ReceivedAt).ToList();
            var latest = ordered[^1];
            threads.Add(new ConversationThread(
                ThreadKey: group.Key,
                LatestMessage: latest,
                Messages: ordered,
                HasUnread: ordered.Any(m => m.IsUnread),
                HasFlagged: ordered.Any(m => m.IsFlagged)));
        }

        return threads
            .OrderByDescending(t => t.LatestMessage.ReceivedAt)
            .ToList();
    }
}

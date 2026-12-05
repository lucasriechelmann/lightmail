using System.Text;

namespace LightMail.Infrastructure.Storage;

public sealed record ParsedSearchQuery(
    string? FtsMatchExpression,
    string? FromFilter,
    bool? HasAttachment,
    bool? IsUnread,
    bool? IsFlagged);

public static class SearchQueryParser
{
    public static ParsedSearchQuery Parse(string? rawQuery)
    {
        if (string.IsNullOrWhiteSpace(rawQuery))
        {
            return new ParsedSearchQuery(null, null, null, null, null);
        }

        string? fromFilter = null;
        bool? hasAttachment = null;
        bool? isUnread = null;
        bool? isFlagged = null;
        var ftsTerms = new List<string>();

        var tokens = rawQuery.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var token in tokens)
        {
            if (token.StartsWith("from:", StringComparison.OrdinalIgnoreCase))
            {
                var value = token[5..].Trim();
                if (!string.IsNullOrEmpty(value))
                {
                    fromFilter = value;
                }
            }
            else if (string.Equals(token, "has:attachment", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(token, "has:attachments", StringComparison.OrdinalIgnoreCase))
            {
                hasAttachment = true;
            }
            else if (string.Equals(token, "is:unread", StringComparison.OrdinalIgnoreCase))
            {
                isUnread = true;
            }
            else if (string.Equals(token, "is:read", StringComparison.OrdinalIgnoreCase))
            {
                isUnread = false;
            }
            else if (string.Equals(token, "is:flagged", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(token, "is:starred", StringComparison.OrdinalIgnoreCase))
            {
                isFlagged = true;
            }
            else
            {
                var cleaned = SanitizeFtsToken(token);
                if (!string.IsNullOrEmpty(cleaned))
                {
                    ftsTerms.Add($"\"{cleaned}\"*");
                }
            }
        }

        var ftsExpr = ftsTerms.Count > 0 ? string.Join(" AND ", ftsTerms) : null;
        return new ParsedSearchQuery(ftsExpr, fromFilter, hasAttachment, isUnread, isFlagged);
    }

    private static string SanitizeFtsToken(string token)
    {
        var sb = new StringBuilder(token.Length);
        foreach (var ch in token)
        {
            if (ch == '"')
            {
                continue;
            }

            if (char.IsLetterOrDigit(ch) || ch is '@' or '.' or '-' or '_' or '+')
            {
                sb.Append(ch);
            }
        }

        return sb.ToString();
    }
}

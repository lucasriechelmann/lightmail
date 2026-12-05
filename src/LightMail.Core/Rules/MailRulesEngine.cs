using LightMail.Core.Models;

namespace LightMail.Core.Rules;

public static class MailRulesEngine
{
    public static RuleEvaluationResult Evaluate(MailMessageItem message, IReadOnlyList<MailFilterRule> rules)
    {
        var current = message;
        var shouldArchive = false;
        var shouldDelete = false;
        var matched = new List<string>();

        foreach (var rule in rules.Where(r => r.IsEnabled))
        {
            if (!IsMatch(current, rule))
            {
                continue;
            }

            matched.Add(string.IsNullOrWhiteSpace(rule.Name) ? rule.Id : rule.Name);

            switch (rule.ActionKind)
            {
                case RuleActionKind.MarkAsRead:
                    current = current with { IsUnread = false };
                    break;

                case RuleActionKind.FlagMessage:
                    current = current with { IsFlagged = true };
                    break;

                case RuleActionKind.MoveToArchive:
                    shouldArchive = true;
                    break;

                case RuleActionKind.DeleteMessage:
                    shouldDelete = true;
                    break;
            }
        }

        return new RuleEvaluationResult(current, shouldArchive, shouldDelete, matched);
    }

    private static bool IsMatch(MailMessageItem message, MailFilterRule rule)
    {
        var needle = rule.MatchValue?.Trim() ?? string.Empty;

        return rule.MatchField switch
        {
            RuleMatchField.HasAttachments => message.HasAttachments,
            RuleMatchField.SenderContains => !string.IsNullOrEmpty(needle) &&
                (message.SenderName.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                 message.SenderEmail.Contains(needle, StringComparison.OrdinalIgnoreCase)),
            RuleMatchField.SubjectContains => !string.IsNullOrEmpty(needle) &&
                message.Subject.Contains(needle, StringComparison.OrdinalIgnoreCase),
            RuleMatchField.BodyContains => !string.IsNullOrEmpty(needle) &&
                message.PlainTextBody.Contains(needle, StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }
}

namespace LightMail.Core.Models;

public enum RuleMatchField
{
    SenderContains,
    SubjectContains,
    BodyContains,
    HasAttachments
}

public enum RuleActionKind
{
    MarkAsRead,
    FlagMessage,
    MoveToArchive,
    DeleteMessage
}

public sealed class MailFilterRule
{
    public string Id { get; set; } = $"rule-{Guid.NewGuid():N}"[..13];
    public string Name { get; set; } = string.Empty;
    public bool IsEnabled { get; set; } = true;
    public RuleMatchField MatchField { get; set; } = RuleMatchField.SenderContains;
    public string MatchValue { get; set; } = string.Empty;
    public RuleActionKind ActionKind { get; set; } = RuleActionKind.MarkAsRead;
}

public sealed record RuleEvaluationResult(
    MailMessageItem Message,
    bool ShouldMoveToArchive,
    bool ShouldDelete,
    IReadOnlyList<string> MatchedRuleNames);

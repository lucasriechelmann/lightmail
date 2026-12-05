using LightMail.Core.Models;
using LightMail.Core.Rules;
using LightMail.Core.Theming;
using LightMail.Infrastructure.Storage;
using Xunit;

namespace LightMail.Core.Tests;

public sealed class Phase4Tests
{
    [Theory]
    [InlineData("#4CC2FF", 255, 76, 194, 255)]
    [InlineData("#14FFFFFF", 20, 255, 255, 255)]
    [InlineData("#00000000", 0, 0, 0, 0)]
    [InlineData("#F80", 255, 255, 136, 0)]
    public void ColorMath_HexAndHsvRoundTrip_PreservesColorAndAlpha(
        string hex, byte expectedA, byte expectedR, byte expectedG, byte expectedB)
    {
        Assert.True(ColorMath.TryParseHex(hex, out var parsed));
        Assert.Equal(expectedA, parsed.A);
        Assert.Equal(expectedR, parsed.R);
        Assert.Equal(expectedG, parsed.G);
        Assert.Equal(expectedB, parsed.B);

        var hsv = ColorMath.RgbToHsv(parsed);
        var back = ColorMath.HsvToRgb(hsv);

        Assert.Equal(parsed.A, back.A);
        Assert.InRange(Math.Abs(parsed.R - back.R), 0, 1);
        Assert.InRange(Math.Abs(parsed.G - back.G), 0, 1);
        Assert.InRange(Math.Abs(parsed.B - back.B), 0, 1);
    }

    [Fact]
    public void MailRulesEngine_EvaluatesEnabledRulesAndSkipsDisabledOnes()
    {
        var msg = new MailMessageItem(
            "m1", "acc-1", "Work", "#4CC2FF", "inbox",
            "GitHub CI", "noreply@github.com", ["lucas@contoso.dev"],
            "[CI] Build Succeeded", "All tests passed",
            "Pipeline finished with attached logs.",
            null, DateTimeOffset.UtcNow,
            IsUnread: true, IsFlagged: false, HasAttachments: true, ["build.log"],
            HasRemoteImages: false, HasComplexHtml: false);

        var rules = new List<MailFilterRule>
        {
            new() { Name = "Auto-read CI", IsEnabled = true, MatchField = RuleMatchField.SubjectContains, MatchValue = "[CI]", ActionKind = RuleActionKind.MarkAsRead },
            new() { Name = "Flag attachments", IsEnabled = true, MatchField = RuleMatchField.HasAttachments, MatchValue = "", ActionKind = RuleActionKind.FlagMessage },
            new() { Name = "Archive GitHub", IsEnabled = true, MatchField = RuleMatchField.SenderContains, MatchValue = "github.com", ActionKind = RuleActionKind.MoveToArchive },
            new() { Name = "Disabled delete", IsEnabled = false, MatchField = RuleMatchField.BodyContains, MatchValue = "Pipeline", ActionKind = RuleActionKind.DeleteMessage }
        };

        var result = MailRulesEngine.Evaluate(msg, rules);

        Assert.False(result.Message.IsUnread);
        Assert.True(result.Message.IsFlagged);
        Assert.True(result.ShouldMoveToArchive);
        Assert.False(result.ShouldDelete);
        Assert.Equal(3, result.MatchedRuleNames.Count);
    }

    [Fact]
    public async Task SqliteMailStore_PersistsRulesAndSignatures()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"lightmail_p4_{Guid.NewGuid():N}.db");
        try
        {
            var store = new SqliteMailStore(dbPath);
            await store.InitializeAsync();

            var rule = new MailFilterRule
            {
                Name = "Mute newsletters",
                IsEnabled = true,
                MatchField = RuleMatchField.SenderContains,
                MatchValue = "newsletter@",
                ActionKind = RuleActionKind.MarkAsRead
            };
            await store.UpsertRuleAsync(rule);

            var rules = await store.GetRulesAsync();
            Assert.Single(rules);
            Assert.Equal("Mute newsletters", rules[0].Name);

            await store.SaveSignatureAsync("default", "Best regards,\nLucas");
            var sig = await store.GetSignatureAsync("acc-without-custom-sig");
            Assert.Equal("Best regards,\nLucas", sig);

            await store.DeleteRuleAsync(rule.Id);
            Assert.Empty(await store.GetRulesAsync());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(dbPath))
            {
                File.Delete(dbPath);
            }
        }
    }
}

using AgentUsage.Providers;
using Xunit;

namespace AgentUsage.Tests;

/// <summary>
/// The `/usage` text layout is the one thing here that is not a contract. These tests pin the
/// shapes the widget must keep understanding, and the shapes it must refuse rather than
/// misread — a wrong percentage is worse than no percentage.
/// </summary>
public class ParseLimitsTests
{
    private const string RealOutput = """
        You are currently using your subscription to power your Claude Code usage

        Current session: 2% used · resets Aug 15, 3am (Europe/Rome)
        Current week (all models): 93% used · resets Aug 15, 12pm (Europe/Rome)
        Current week (Fable): 63% used · resets Aug 15, 12pm (Europe/Rome)

        What's contributing to your limits usage?
        Approximate, based on local sessions on this machine.

        Last 24h · 301 requests · 2 sessions
          100% of your usage was at >150k context
        """;

    [Fact]
    public void ReadsEveryLimitRowFromRealOutput()
    {
        var rows = ClaudeProvider.ParseLimits(RealOutput);

        Assert.Equal(3, rows.Count);

        Assert.Equal("Current session", rows[0].Label);
        Assert.Equal(2, rows[0].Percent);
        Assert.Equal("Aug 15, 3am (Europe/Rome)", rows[0].Resets);

        Assert.Equal("Current week (all models)", rows[1].Label);
        Assert.Equal(93, rows[1].Percent);

        Assert.Equal("Current week (Fable)", rows[2].Label);
        Assert.Equal(63, rows[2].Percent);
    }

    // Claude Code 2.1.353: a progress segment between "used" and "resets" on the windows the CLI
    // can measure, none on the model-specific one.
    private const string OutputWithProgress = """
        You are currently using your subscription to power your Claude Code usage

        Current session: 1% used · 47m of 5h · resets Dec 19, 4:30am (Europe/Rome)
        Current week (all models): 4% used · day 1 of 7 · resets Dec 25, 8pm (Europe/Rome)
        Current week (Fable): 0% used · resets Dec 25, 8pm (Europe/Rome)

        What's contributing to your usage?
        Approximate · sessions on this machine only · shares overlap

        Last 24h · 158 requests · 5 sessions
          65%  Turn off MCP servers you don't use · 42k tokens per request
        """;

    [Fact]
    public void ReadsRowsThatCarryAProgressSegment()
    {
        var rows = ClaudeProvider.ParseLimits(OutputWithProgress);

        Assert.Equal(3, rows.Count);
        Assert.False(ClaudeProvider.MissedRows(OutputWithProgress, rows));

        Assert.Equal("Current session", rows[0].Label);
        Assert.Equal(1, rows[0].Percent);
        Assert.Equal("Dec 19, 4:30am (Europe/Rome)", rows[0].Resets);

        Assert.Equal("Current week (all models)", rows[1].Label);
        Assert.Equal(4, rows[1].Percent);
        Assert.Equal("Dec 25, 8pm (Europe/Rome)", rows[1].Resets);

        Assert.Equal("Current week (Fable)", rows[2].Label);
        Assert.Equal(0, rows[2].Percent);
        Assert.Equal("Dec 25, 8pm (Europe/Rome)", rows[2].Resets);
    }

    [Fact]
    public void AcceptsAProgressSegmentWithNoResetTime()
    {
        var row = Assert.Single(ClaudeProvider.ParseLimits("Current session: 40% used · 2h of 5h"));

        Assert.Equal(40, row.Percent);
        Assert.Null(row.Resets);
    }

    [Fact]
    public void ReportsLimitLinesItCouldNotRead()
    {
        // One row in a layout the pattern does not know, next to one it does: the panel must not
        // show the readable row alone as though it were the whole picture.
        const string text = """
            Current session: about 40 percent used
            Current week (Fable): 0% used · resets Dec 25, 8pm (Europe/Rome)
            """;

        var rows = ClaudeProvider.ParseLimits(text);

        Assert.Single(rows);
        Assert.True(ClaudeProvider.MissedRows(text, rows));
    }

    [Fact]
    public void IgnoresThePercentagesInTheContributingSection()
    {
        // "100% of your usage was at >150k context" is a percentage on its own line and would
        // be a plausible false positive for a looser pattern.
        var rows = ClaudeProvider.ParseLimits(RealOutput);

        Assert.DoesNotContain(rows, r => r.Percent == 100);
    }

    [Fact]
    public void PicksUpLimitRowsThisVersionHasNeverSeen()
    {
        // New model-specific windows appear without warning; they must not need a code change.
        var rows = ClaudeProvider.ParseLimits(
            "Current week (Some Future Model): 12% used · resets Sep 1, 9am (UTC)");

        var row = Assert.Single(rows);
        Assert.Equal("Current week (Some Future Model)", row.Label);
        Assert.Equal(12, row.Percent);
    }

    [Fact]
    public void AcceptsARowWithNoResetTime()
    {
        var row = Assert.Single(ClaudeProvider.ParseLimits("Current session: 40% used"));

        Assert.Equal(40, row.Percent);
        Assert.Null(row.Resets);
    }

    [Theory]
    [InlineData("")]
    [InlineData("You are currently using your subscription to power your Claude Code usage")]
    [InlineData("Session usage: 40%")]                    // renamed label
    [InlineData("Current session: forty percent used")]   // non-numeric
    public void ReturnsNothingRatherThanGuessing(string text)
    {
        Assert.Empty(ClaudeProvider.ParseLimits(text));
    }
}

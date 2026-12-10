using Mags.Voice.Llm;

namespace Mags.Tests.Voice;

/// <summary>
/// The number check as <c>measure-llm</c> runs it on a whole answer (docs/voice-llm-checking.md "Checking the Answer"): what a query's run allows, and every
/// failing sentence reported with its figure and kind.
/// </summary>
public sealed class AnswerCheckTests
{
    private static readonly DateOnly Thirtieth = new(2026, 11, 30);

    private static StoreQueryRun Ran(string sql, IReadOnlyList<string>? allowed = null, IReadOnlyList<string>? names = null, string? refused = null) =>
        new(sql, ReadOnlyMemory<byte>.Empty, names ?? [], allowed ?? [], refused, TimeSpan.Zero);

    private static IReadOnlyList<CheckCut> Failures(string sentence, params StoreQueryRun[] runs)
    {
        var check = new AnswerCheck(Thirtieth);
        foreach (var run in runs)
        {
            check.Ran(run);
        }

        return check.Failures([sentence]);
    }

    [Fact]
    public void Failures_TheLimitAQueryWasMadeWith_Passes() =>
        Assert.Empty(Failures("Of your last 4 runs, mining made 41,000 aUEC.", Ran("SELECT activity, profit_auec FROM runs ORDER BY run DESC LIMIT 4", ["41,000"])));

    [Fact]
    public void Failures_TheMonthAQueryWasMadeWith_Passes() =>
        Assert.Empty(Failures("In 2026-10 mining made 41,000 aUEC.", Ran("SELECT sum(profit_auec) AS profit_auec FROM runs WHERE activity = 'mining' AND month = '2026-10'", ["41,000"])));

    [Theory]
    [InlineData("Today, 2026-11-30, you made 12,400 aUEC.", true)]
    [InlineData("In 2026-11 you made 12,400 aUEC.", true)]
    [InlineData("Your run on 2026-11-28 made 12,400.", true)]
    [InlineData("Your run on 2026-11-29 made 12,400.", false)]
    [InlineData("You made 30 aUEC.", false)]
    [InlineData("Your run on the 28th made 12,400.", false)]
    [InlineData("In November 2026 you made 12,400 aUEC.", true)]
    [InlineData("In December 2026 you made 12,400 aUEC.", false)]
    public void Failures_OnTheThirtieth_AllowsTodaysDateOnlyWhole(string sentence, bool passes) =>
        Assert.Equal(passes, Failures(sentence, Ran("SELECT day, profit_auec FROM runs ORDER BY run DESC LIMIT 1", ["2026-11-28", "12,400"])).Count == 0);

    [Fact]
    public void Failures_ANameARunSent_IsNotReadAsAFigure() =>
        Assert.Empty(Failures("You are at HUR-L2.", Ran("SELECT place FROM now", names: ["HUR-L2"])));

    [Fact]
    public void Failures_ANameTheNamesLineSent_IsNotReadAsAFigure_WholeOrByItsDesignation()
    {
        var check = new AnswerCheck(Thirtieth);
        check.Ran(Ran("SELECT l.slot, l.item FROM stock_loadouts l JOIN ships s ON s.ship_id = l.ship_id WHERE s.name LIKE '%Super Hornet%'"));
        check.Named(["Anvil F7C-M Super Hornet"]);

        Assert.Empty(check.Failures(["All as listed in my books for the stock Anvil F7C-M Super Hornet.", "The F7C-M carries its stock guns."]));
    }

    [Fact]
    public void Failures_NoNamesLine_StillReadsTheNamesDigitAsAFigure() =>
        Assert.Equal("7", Assert.Single(Failures("That is the stock Anvil F7C-M Super Hornet.", Ran("SELECT item FROM stock_loadouts"))).Failed);

    [Fact]
    public void Failures_ARefusedRun_AllowsNothing() =>
        Assert.Single(Failures("Mining made 41,000 aUEC.", Ran("SELECT 1", ["41,000"], refused: "not allowed")));

    [Theory]
    [InlineData("That is 98,765 an hour.", "98,765", FigureKind.Digits)]
    [InlineData("That is ninety-eight thousand an hour.", "ninety-eight thousand", FigureKind.Words)]
    [InlineData("It was your twenty-third run.", "twenty-third", FigureKind.Ordinal)]
    [InlineData("That is about three quarters of salvage.", "three quarters", FigureKind.FractionOrMultiple)]
    [InlineData("That is twice what salvage made.", "twice", FigureKind.FractionOrMultiple)]
    [InlineData("You flew two dozen runs.", "two dozen", FigureKind.FractionOrMultiple)]
    [InlineData("On 2026-10-17 it made more.", "2026-10-17", FigureKind.DateOrMonth)]
    [InlineData("In October 2026 it made more.", "2026", FigureKind.Digits)]
    public void Failures_GivesTheFigureAsWritten_AndItsKind(string sentence, string figure, FigureKind kind) =>
        Assert.Equal(new CheckCut(figure, kind, sentence), Assert.Single(Failures(sentence, Ran("SELECT x FROM runs", ["41,000"]))));

    [Theory]
    [InlineData("In March 1500 aUEC went on fuel.", true)]
    [InlineData("It was founded in 2945.", true)]
    [InlineData("It was founded in March 2945.", true)]
    [InlineData("In May 2026 it made 1500.", false)]
    public void Failures_AMonthByItsName_NeverFailsWhatItsYearAlonePasses_AndAResultsMonthByNameAllowsBoth(string sentence, bool passes) =>
        Assert.Equal(passes, Failures(sentence, Ran("SELECT description, spent FROM places", ["founded in March 2945", "1500"])).Count == 0);

    [Fact]
    public void Failures_ReportsEverySentenceThatFails_InOrder_AndNotThoseThatPass()
    {
        var check = new AnswerCheck(Thirtieth);
        check.Ran(Ran("SELECT activity, profit_auec FROM runs", ["41,000"]));

        var failures = check.Failures(["Mining made 41,000 aUEC.", "That is about 25,000 an hour.", "Well done.", "Yes, you made 50,000."]);

        Assert.Equal(
            [new CheckCut("25,000", FigureKind.Digits, "That is about 25,000 an hour."), new CheckCut("50,000", FigureKind.Digits, "Yes, you made 50,000.")],
            failures);
    }
}

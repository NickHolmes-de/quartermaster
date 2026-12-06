using Quartermaster.Voice.Llm;

namespace Quartermaster.Tests.Voice;

public sealed class NumberCheckTests
{
    private readonly NumberCheck _check = new();

    public NumberCheckTests()
    {
        _check.AllowResult("""{"groups": [{"activity": "mining", "profit": "41,000", "hours": "2.5", "rate": "16,400"}], "total_runs": "3", "faction": "Area18 Guard"}""");
    }

    [Theory]
    [InlineData("Mining made 41,000 aUEC in 2.5 hours, 16,400 an hour.")]
    [InlineData("That was over 3 runs.")]
    [InlineData("You made forty one thousand aUEC over three runs.")]
    [InlineData("The best one was for Area18 Guard.")]
    [InlineData("Nothing else to report.")]
    public void Passes_ASentenceOfFiguresReturned(string sentence) =>
        Assert.True(_check.Passes(sentence));

    [Theory]
    [InlineData("Mining made 42,000 aUEC.")]
    [InlineData("That is about 16,000 an hour.")]
    [InlineData("You made twelve thousand aUEC.")]
    [InlineData("It was your fifth best month.")]
    [InlineData("Area18 paid 18 more.")]
    public void Fails_ASentenceWithANumberNoQueryGave(string sentence) =>
        Assert.False(_check.Passes(sentence));

    [Fact]
    public void Numbers_ReadsWordsAndDigits()
    {
        Assert.Equal([12_400m, 0.6m], NumberCheck.Numbers("twelve thousand four hundred, then zero point six"));
        Assert.Equal([1_005m], NumberCheck.Numbers("1,005"));
        Assert.Empty(NumberCheck.Numbers("the best one"));
    }

    [Theory]
    [InlineData("one hundred and three", new[] { 103 })]
    [InlineData("two thousand and five", new[] { 2_005 })]
    [InlineData("two thousand and twenty six", new[] { 2_026 })]
    [InlineData("five and three", new[] { 5, 3 })]
    [InlineData("one hundred and three and five", new[] { 103, 5 })]
    [InlineData("twenty and thirty", new[] { 20, 30 })]
    [InlineData("five and one", new[] { 5, 1 })]
    [InlineData("two hundred, and five", new[] { 200, 5 })]
    [InlineData("you and one other", new int[0])]
    public void Numbers_JoinsAndOnlyAfterAScale(string text, int[] numbers) =>
        Assert.Equal(numbers.Select(n => (decimal)n), NumberCheck.Numbers(text));

    [Fact]
    public void Passes_TwoCountsJoinedByAnd()
    {
        var check = new NumberCheck();
        check.AllowValues(["5", "3", "1"]);

        Assert.True(check.Passes("Contracts and mining rest on five and three runs, and trade on just one, so the trade figure is thin."));
        Assert.False(check.Passes("Mining made five and seven contracts."));
    }

    [Fact]
    public void Fails_AOneAfterACountAndAndNoQueryGave()
    {
        var check = new NumberCheck();
        check.AllowValues(["5"]);

        Assert.False(check.Passes("Mining made five and one contracts."));
    }

    [Theory]
    [InlineData("You made １２,４００ aUEC on ２０２６-１１-２８.")]
    [InlineData("You made ١٢٤٠٠ aUEC on ٢٠٢٦-١١-٢٨.")]
    public void Numbers_AUnicodeDigit_IsReadAsNoFigure(string text)
    {
        Assert.Empty(NumberCheck.Numbers(text));
        Assert.True(new NumberCheck().Passes(text));
    }

    [Theory]
    [InlineData("about half the tank", 0.5)]
    [InlineData("three quarters of it", 0.75)]
    [InlineData("a quarter of an hour", 0.25)]
    [InlineData("twice what salvage made", 2)]
    [InlineData("double the fuel", 2)]
    [InlineData("a couple of runs", 2)]
    [InlineData("triple the profit", 3)]
    [InlineData("a dozen runs", 12)]
    [InlineData("two dozen runs", 24)]
    [InlineData("your thirteenth visit", 13)]
    [InlineData("the nineteenth run", 19)]
    [InlineData("your thirtieth visit", 30)]
    [InlineData("the twenty-third stop", 23)]
    [InlineData("the ninetieth", 90)]
    [InlineData("the hundredth run", 100)]
    [InlineData("the thousandth contract", 1_000)]
    [InlineData("the second run", 2)]
    [InlineData("your second best month", 2)]
    [InlineData("every second run", 2)]
    [InlineData("a second contract", 2)]
    [InlineData("each second leg", 2)]
    public void Numbers_ReadsFractionsMultiplesAndOrdinals(string text, double number) =>
        Assert.Equal([(decimal)number], NumberCheck.Numbers(text));

    [Theory]
    [InlineData("regenerating at points per second")]
    [InlineData("per second regeneration")]
    [InlineData("a per-second rate")]
    [InlineData("points Per  Second")]
    [InlineData("points a second.")]
    [InlineData("points each second, while boosting")]
    [InlineData("points every second")]
    public void Numbers_SecondAsAUnitOfTime_IsReadAsNoFigure(string text) =>
        Assert.Empty(NumberCheck.Numbers(text));

    [Fact]
    public void Passes_ARegenerationPerSecondReturned_True()
    {
        var check = new NumberCheck();
        check.AllowValues(["2160000", "21600"]);

        Assert.True(check.Passes("Its shields hold 2,160,000 points, regenerating at 21,600 points per second."));
    }

    [Fact]
    public void Passes_AnOrdinalSecondBesideARatePerSecond_False()
    {
        var check = new NumberCheck();
        check.AllowValues(["21600"]);

        Assert.False(check.Passes("It was the second fastest, at 21,600 points per second."));
    }

    [Fact]
    public void Fails_AFractionOrAMultipleNoQueryGave()
    {
        var check = new NumberCheck();
        check.AllowResult("""{"left_after_median": "48%", "visits": "13"}""");

        Assert.False(check.Passes("About half the tank is left."));
        Assert.False(check.Passes("That is twice what salvage made."));
        Assert.False(check.Passes("A dozen runs this week."));
        Assert.True(check.Passes("Your thirteenth visit."));

        check.AllowResult("""{"hours": "0.5"}""");
        Assert.True(check.Passes("It took half an hour."));
    }

    [Fact]
    public void Passes_TheMiddleHalfOfARoutesLegs_OnlyWhereTheResultWordsTheSpread()
    {
        const string Sentence = "The run from Everus Harbor to Lorville usually takes about 12% of the tank in hydrogen, with the middle half of the legs falling between 10% and 14%.";
        const string Columns = """{"columns": ["usual_hydrogen_share", "low_hydrogen_share", "high_hydrogen_share"], "rows": [["12%", "10%", "14%"]], "count": "1"}""";

        var check = new NumberCheck();
        check.AllowResult(Columns.Replace("}", $", \"middle_half\": \"{StoreQueryTool.MiddleHalf}\"}}", StringComparison.Ordinal));
        Assert.True(check.Passes(Sentence));

        var unworded = new NumberCheck();
        unworded.AllowResult(Columns);
        Assert.Equal(new FailedFigure("half", FigureKind.FractionOrMultiple), unworded.FirstFailure(Sentence));
    }

    [Fact]
    public void Numbers_ReadsASignWithTheNumber()
    {
        Assert.Equal([-12m, -3_400m, -1_230m], NumberCheck.Numbers("-12%, −3,400 and -1,230 aUEC"));
        Assert.Equal([-12m, -3_400m], NumberCheck.Numbers("minus 12%, then negative 3,400"));
        Assert.Equal([-12m, -1m], NumberCheck.Numbers("minus twelve percent, Negative one"));
        Assert.Equal([2m], NumberCheck.Numbers("on 2026-11-28 at tier-2"));
        Assert.Equal([12m, 5m], NumberCheck.Numbers("12 - 5"));
        Assert.Equal([0m], NumberCheck.Numbers("-0%"));
    }

    [Fact]
    public void Fails_ASentenceThatDropsTheSign()
    {
        var check = new NumberCheck();
        check.AllowResult("""{"left_after_median": "-12%", "profit": "-3,400"}""");

        Assert.False(check.Passes("You'll have 12% left."));
        Assert.False(check.Passes("A profit of 3,400 aUEC."));
        Assert.True(check.Passes("You'd have -12% left, so the tank would run dry."));
        Assert.True(check.Passes("That leaves minus 12 percent, a loss of minus three thousand four hundred."));
    }

    [Fact]
    public void ReadsADateAsOneFigure_AllowedOnlyWhereTodayACallOrAResultGaveIt()
    {
        var check = new NumberCheck();
        check.AllowToday(new DateOnly(2026, 11, 30));
        check.AllowInputs(new SqlQueryCall("id", "SELECT profit_auec FROM runs WHERE month = '2026-10' LIMIT 3"));
        check.AllowResult("""{"date": "2026-11-28", "period": "this_month (2026-11)"}""");

        Assert.True(check.Passes("Today is 2026-11-30, in 2026-11."));
        Assert.True(check.Passes("In 2026-10, over 3 runs, and on 2026-11-28."));
        Assert.False(check.Passes("On 2026-11-29."));
        Assert.False(check.Passes("On the 30th."));
        Assert.False(check.Passes("You made 28 aUEC."));
        Assert.False(check.Passes("On 2026-09."));
    }

    [Fact]
    public void Fails_ASentenceThatAddsASign()
    {
        var check = new NumberCheck();
        check.AllowResult("""{"left_after_median": "12%"}""");

        Assert.False(check.Passes("You'd have -12% left."));
        Assert.False(check.Passes("You'd have minus twelve percent left."));
    }

    [Theory]
    [InlineData("The F7C-M Super carries 4 missiles.")]
    [InlineData("The Anvil F7C-M is underpowered.")]
    [InlineData("Your F7CM Super has 4 missiles.")]
    [InlineData("The (F7C-M), with 4 missiles.")]
    public void Passes_ANameSaidInPart_WhoseWordHoldsADigit(string sentence)
    {
        var check = new NumberCheck();
        check.AllowValues(["4"]);
        check.AllowNames(["Anvil F7C-M Super Hornet", "Hornet F7CM Super"]);

        Assert.True(check.Passes(sentence));
    }

    [Fact]
    public void Fails_AFigureBesideANameSaidInPart()
    {
        var check = new NumberCheck();
        check.AllowNames(["Anvil F7C-M Super Hornet", "Stanton 3", "Tacit 4x Scope", "Origin 125a", "Crusader C2 Hercules"]);

        Assert.Equal("7", check.FirstFailure("The F7C-M Super carries 7 missiles.")?.Written);
        Assert.Equal("3", check.FirstFailure("It made 3 runs.")?.Written);
        Assert.Equal("4", check.FirstFailure("That route pays 4x the last.")?.Written);
        Assert.Equal("125", check.FirstFailure("You earned 125aUEC.")?.Written);
        Assert.Equal("20", check.FirstFailure("The C20 is ready.")?.Written);
        Assert.Null(check.FirstFailure("The C2 is ready."));
    }

    [Fact]
    public void DesignationsOf_GivesTheWordsWithALetterBeforeTheirFirstDigit_WithoutPunctuation() =>
        Assert.Equal(["F7C-M", "Mk2"], NumberCheck.DesignationsOf("Anvil F7C-M (Mk2) Super 3 Hornet 4x 125a"));

    [Fact]
    public void FirstFailure_NamesTheFirstNumberOrDateThatFails_AsWritten()
    {
        var check = new NumberCheck();
        check.AllowToday(new DateOnly(2026, 11, 30));
        check.AllowResult("""{"used_median": "12%", "profit": "41,000"}""");

        Assert.Null(check.FirstFailure("It uses 12%, and made 41,000 on 2026-11-30."));
        Assert.Equal("48%", check.FirstFailure("It uses 12%, leaving 48%, then 7%.")?.Written);
        Assert.Equal("twelve thousand", check.FirstFailure("It made 41,000, twelve thousand an hour, and 7 more.")?.Written);
        Assert.Equal("minus three", check.FirstFailure("That leaves minus three percent.")?.Written);
        Assert.Equal("2026-11-29", check.FirstFailure("On 2026-11-29 it made 9.")?.Written);
        Assert.Equal("5", check.FirstFailure("It made 5 runs on 2026-11-29.")?.Written);
    }

    [Theory]
    [InlineData("It leaves 48%.", FigureKind.Digits)]
    [InlineData("That is -3,400.", FigureKind.Digits)]
    [InlineData("That is twelve thousand an hour.", FigureKind.Words)]
    [InlineData("That leaves minus three percent.", FigureKind.Words)]
    [InlineData("It was your third run.", FigureKind.Ordinal)]
    [InlineData("It was your twenty-third run.", FigureKind.Ordinal)]
    [InlineData("It was the hundredth jump.", FigureKind.Ordinal)]
    [InlineData("About half the tank.", FigureKind.FractionOrMultiple)]
    [InlineData("About three quarters of the tank.", FigureKind.FractionOrMultiple)]
    [InlineData("That is twice what salvage made.", FigureKind.FractionOrMultiple)]
    [InlineData("It made double that.", FigureKind.FractionOrMultiple)]
    [InlineData("A couple of runs.", FigureKind.FractionOrMultiple)]
    [InlineData("A dozen runs.", FigureKind.FractionOrMultiple)]
    [InlineData("Two dozen runs.", FigureKind.FractionOrMultiple)]
    [InlineData("On 2026-11-29 it made more.", FigureKind.DateOrMonth)]
    [InlineData("In 2026-10 it made more.", FigureKind.DateOrMonth)]
    public void FirstFailure_GivesTheKindOfTheFigure_FromHowItWasRead(string sentence, FigureKind kind)
    {
        var check = new NumberCheck();
        check.AllowToday(new DateOnly(2026, 11, 30));

        Assert.Equal(kind, check.FirstFailure(sentence)?.Kind);
    }
}

using Quartermaster.Ledger;

namespace Quartermaster.Tests.Ledger;

public sealed class ContractsNowTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid First = new("0b9e6f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b");
    private static readonly Guid Second = new("6a7b8c9d-0e1f-4a2b-9c3d-4e5f6a7b8c9d");
    private static readonly Guid DefinitionId = new("1c2d3e4f-5a6b-4c7d-8e9f-0a1b2c3d4e5f");

    private readonly ContractsNow _contracts = new();

    private static IEnumerable<GameEvent> APlay() =>
    [
        new GameStarted(T0, "LIVE", "4.10.0.1"),
        new ContractAccepted(T0.AddMinutes(1), First),
        new ObjectiveMarked(T0.AddMinutes(1), First, "Example_Bounty_Hard", DefinitionId),
        new ContractAccepted(T0.AddMinutes(5), Second),
    ];

    private void Take(IEnumerable<GameEvent> inputs)
    {
        foreach (var input in inputs)
        {
            _contracts.Take(input);
        }
    }

    [Fact]
    public void Now_ContractsTaken_AreHeldOldestFirst_WithTheirDefinitionsOnceMarked()
    {
        Take(APlay());

        Assert.Equal(
            new HeldContracts("LIVE", [new HeldContract(First, "Example_Bounty_Hard", DefinitionId.ToString("D"), T0.AddMinutes(1)), new HeldContract(Second, null, null, T0.AddMinutes(5))]),
            _contracts.Now,
            HeldEquals);
    }

    [Fact]
    public void Now_AContractEnded_IsNoLongerHeld_AndIsNotTakenAgainByARepeatedAccept()
    {
        Take([.. APlay(), new ContractEnded(T0.AddMinutes(30), First, ContractEnding.Completed), new ContractAccepted(T0.AddMinutes(31), First)]);

        Assert.Equal([Second], _contracts.Now.Contracts.Select(held => held.Id));
    }

    [Fact]
    public void Now_ARepeatedAccept_KeepsTheTimeItWasFirstTaken()
    {
        Take([.. APlay(), new ContractAccepted(T0.AddMinutes(20), First)]);

        Assert.Equal(T0.AddMinutes(1), Assert.Single(_contracts.Now.Contracts, held => held.Id == First).Taken);
    }

    [Fact]
    public void Now_ALaterMarker_KeepsTheFirstDefinition_AsARunDoes()
    {
        Take([.. APlay(), new ObjectiveMarked(T0.AddMinutes(2), First, "Example_Bounty_VeryHard", Guid.NewGuid())]);

        var held = Assert.Single(_contracts.Now.Contracts, held => held.Id == First);
        Assert.Equal(("Example_Bounty_Hard", DefinitionId.ToString("D")), (held.Definition, held.DefinitionId));
    }

    [Fact]
    public void Now_AnAcceptWithNoId_IsNoContract()
    {
        _contracts.Take(new ContractAccepted(T0, null));

        Assert.Empty(_contracts.Now.Contracts);
    }

    [Fact]
    public void Now_TheGameStopped_HoldsNone_AndAStartedGameHoldsOnlyWhatItsRunShows()
    {
        Take([.. APlay(), new GameStopped()]);
        Assert.Equal(new HeldContracts(null, []), _contracts.Now, HeldEquals);

        Take([new GameStarted(T0.AddHours(1), "PTU", null), new ContractAccepted(T0.AddHours(1), Second)]);
        Assert.Equal(new HeldContracts("PTU", [new HeldContract(Second, null, null, T0.AddHours(1))]), _contracts.Now, HeldEquals);
    }

    [Fact]
    public void Now_AfterTheAppRestarts_TheLogReadAgainRebuildsTheSameContracts()
    {
        Take(APlay());
        var before = _contracts.Now;

        // The app started again: a new holder is fed the game's start and the log read again from its start.
        var again = new ContractsNow();
        foreach (var input in APlay())
        {
            again.Take(input);
        }

        Assert.Equal(before, again.Now, HeldEquals);
    }

    private static bool HeldEquals(HeldContracts? expected, HeldContracts? actual) =>
        expected?.Channel == actual?.Channel && (expected?.Contracts ?? []).SequenceEqual(actual?.Contracts ?? []);
}

using Quartermaster.App;
using Quartermaster.GameState;
using Quartermaster.Ledger;
using Quartermaster.Logging;
using Quartermaster.Scheduling;
using Quartermaster.Voice.Speaking;

namespace Quartermaster.Tests.App;

public sealed class CalloutFeedTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private const string Ship = "DRAK_Cutlass_Black";

    private readonly string _folder = Directory.CreateTempSubdirectory("quartermaster-feed-").FullName;
    private readonly StringWriter _logText = new();
    private readonly ManualTime _time = new(T0);
    private readonly CurrentTrip _trip = new();
    /// <summary>What was fed, by its case of <see cref="CalloutInput"/>.</summary>
    private readonly List<object> _fed = [];
    private readonly CalloutFeed _feed;

    public CalloutFeedTests() => _feed = new CalloutFeed(_trip, _time, input => _fed.Add(input.Value!));

    public void Dispose()
    {
        _logText.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void ARefuelClimbingOneStepAtATime_ArmsTheTripCalloutAgain()
    {
        var log = new AppLog(_logText, TimeProvider.System, profile: null);
        var recorder = new Recorder(
            new LedgerWriter(Path.Combine(_folder, LedgerFile.FileName), (_, _) => Task.CompletedTask, log),
            _time,
            new Scheduler(new Dispatcher(log), TimeProvider.System, log));
        var callouts = new Callouts();
        var feed = new CalloutFeed(_trip, _time, input => callouts.Take(input));
        recorder.Refilled += feed.Refilled;
        void Take(GameEvent input)
        {
            recorder.Take(input);
            feed.Take(input);
        }

        Take(new GameStarted(T0, "LIVE", "4.10.0.1"));
        Take(new SessionPhase(PhaseKind.Joined, At(1)));
        Take(Seated(landed: true, at: 2));
        Moment(5);
        recorder.Confirm();

        var notEnough = new TripKind(FuelKind.Hydrogen, -0.1, -0.2);
        Assert.Equal(["hydrogen_not_enough"], callouts.Take(new TripFuel(At(10), "Lorville", [notEnough])));
        Assert.Empty(callouts.Take(new TripFuel(At(60), "Lorville", [notEnough])));

        // One step of 0.01 at a time, which no single reading counts as a refill.
        Take(Hydrogen(0.30, 70));
        Take(Hydrogen(0.31, 71));
        Take(Hydrogen(0.32, 72));
        Moment(78);
        recorder.Confirm();

        Assert.Equal(["hydrogen_not_enough"], callouts.Take(new TripFuel(At(120), "Lorville", [notEnough])));
    }

    [Fact]
    public void Take_ATakeOff_StartsTheMeasuringAgain()
    {
        _feed.Take(Seated(landed: false, at: 0));
        _feed.Take(Hydrogen(0.50, 0));
        _feed.Take(Hydrogen(0.49, 30));
        _feed.Take(Hydrogen(0.48, 60));
        _feed.Take(Hydrogen(0.47, 90));
        Assert.NotNull(_feed.Reading(At(90)).MinutesLeft);

        _feed.Take(Seated(landed: true, at: 100));
        Assert.True(_feed.Reading(At(100)).Landed);
        _feed.Take(Hydrogen(0.80, 110));
        _feed.Take(Seated(landed: false, at: 120));

        Assert.Null(_feed.Reading(At(120)).MinutesLeft);
        Assert.Equal(new FlightState(At(120), Pilot: true, Landed: false, InUniverse: true), _fed.OfType<FlightState>().Last());
    }

    [Fact]
    public void Take_LeavingTheServer_ForgetsTheShipForTheToolAndTheCalloutsAtOnce()
    {
        _feed.Take(Seated(landed: false, at: 0));
        Assert.Equal((Ship, true), (_feed.Reading(At(0)).Ship, _feed.Reading(At(0)).Pilot));

        _feed.Take(new SessionPhase(PhaseKind.Left, At(10)));

        var reading = _feed.Reading(At(10));
        Assert.Equal((null, false), (reading.Ship, reading.Pilot));
        Assert.False(_fed.OfType<FlightState>().Last().Pilot);
    }

    [Fact]
    public void Take_TheStreamEnding_IsOutOfTheUniverse()
    {
        _feed.Take(Seated(landed: false, at: 0));
        _feed.Take(new StreamChanged(Up: false));

        Assert.False(_fed.OfType<FlightState>().Last().InUniverse);
    }

    [Fact]
    public void Take_OnlyAChangeOfTheFlight_IsPassedOn()
    {
        _feed.Take(Seated(landed: false, at: 0));
        _feed.Take(Seated(landed: false, at: 5));
        _feed.Take(new ZoneCrossed(ZoneKind.Armistice, Inside: true, At(6)));

        Assert.Single(_fed.OfType<FlightState>());
    }

    [Fact]
    public void Again_HandsTheFlightAsItIs()
    {
        _feed.Take(Seated(landed: true, at: 0));
        _fed.Clear();

        _feed.Again();

        Assert.Equal(new FlightState(T0, Pilot: true, Landed: true, InUniverse: true), Assert.Single(_fed.OfType<FlightState>()));
    }

    [Fact]
    public void Refilled_OfEitherFuel_IsPassedOn()
    {
        _feed.Refilled(FuelKind.Quantum, At(5));

        Assert.Equal(new Refilled(At(5)), Assert.Single(_fed));
    }

    private static DateTimeOffset At(double seconds) => T0.AddSeconds(seconds);

    private void Moment(int seconds) => _time.Advance(At(seconds) - _time.GetUtcNow());

    private static ShipFacts Seated(bool landed, double at) => new(Seats.Seated, CrewRoles.Pilot, Ship, landed, Power: true, At(at));

    private static FuelRead Hydrogen(double value, double seconds) => new(FuelKind.Hydrogen, new Sample(value, At(seconds)));
}

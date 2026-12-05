using Quartermaster.GameState;

namespace Quartermaster.Ledger;

/// <summary>What the game shows now for the next trip: the ship, the stop, the target, the fuel in the tank, the jurisdiction and the route's start.</summary>
/// <param name="Ship">The ship's class while the player sits in it; null on foot or when not known.</param>
/// <param name="Pilot">Whether the player sits in it as its pilot.</param>
/// <param name="Stop">The stop the ship is at, named as a stop is on 4.10: the destination of the last jump's arrival in this session; null with none.</param>
/// <param name="Target">The quantum target's destination while one is set, until the jump arrives; null with none, or one with no name.</param>
/// <param name="Hydrogen">The hydrogen in the tank, as a fraction; null with no reading.</param>
/// <param name="Quantum">The quantum fuel in the tank, as a fraction; null with no reading.</param>
/// <param name="Jurisdiction">The name of the jurisdiction <c>Game.log</c> last said the player entered in this session; null with none.</param>
/// <param name="Landed">Whether the ship the player sits in has landed, by the frame's flag as it is, not held for 2 s as the ledger's is, so that the callouts see a landing at once; false with no ship.</param>
/// <param name="Start">The start of the last route line in this session, a display name, until a jump arrives; null with none, or one with no name. A start that is set is newer than the stop (docs/locations.md "Where the Player Is").</param>
/// <param name="HydrogenSeen">Whether the hydrogen has been above 0 since the player sat down, the ledger's rule for a fuel that is a reading (docs/ledger.md "The Ship's Fuel").</param>
/// <param name="QuantumSeen">The same for the quantum fuel, which 4.10 never sends.</param>
public sealed record TripNow(string? Ship, bool Pilot, string? Stop, string? Target, double? Hydrogen, double? Quantum, string? Jurisdiction = null, bool Landed = false, string? Start = null, bool HydrogenSeen = false, bool QuantumSeen = false);

/// <summary>
/// Follows what the recorder takes (ADR 0010) to know what the game shows now for the next trip (docs/ledger.md "The
/// Fuel a Leg Usually Takes"): the ship the player sits in, whether as its pilot and landed, the stop it is at, the quantum target's destination and the
/// fuel in the tank, the jurisdiction last entered (docs/voice.md "The Places' Views and Functions"), and the start of the last
/// route since the last arrival (docs/locations.md "Where the Player Is"). The game-state layer holds only states and numbers, never a name (docs/game.md "The Game-State
/// Layer"), so the names come from the same input as the ledger's, and a stop is named the way a leg's is. It is the one
/// owner of the seat, the role, the ship and the landing for the tools and the callouts (docs/app.md "The Wiring"), so that
/// they agree and forget at the same moment. It is fed on the dispatcher and read from any thread.
/// </summary>
public sealed class CurrentTrip
{
    private readonly Lock _gate = new();
    private string? _seat;
    private string? _role;
    private string? _ship;
    private bool _landed;
    private string? _lastTarget;
    private string? _stop;
    private string? _target;
    private double? _hydrogen;
    private double? _quantum;
    private bool _hydrogenSeen;
    private bool _quantumSeen;
    private string? _jurisdiction;
    private string? _start;

    /// <summary>What the game shows now.</summary>
    public TripNow Now
    {
        get
        {
            lock (_gate)
            {
                var seated = _seat == Seats.Seated ? _ship : null;
                return new TripNow(seated, seated is not null && Seats.IsPilotSeated(_seat, _role), _stop, _target, _hydrogen, _quantum, _jurisdiction, seated is not null && _landed, _start, _hydrogenSeen, _quantumSeen);
            }
        }
    }

    /// <summary>Follows one input, as the recorder takes it.</summary>
    public void Take(GameEvent input)
    {
        lock (_gate)
        {
            switch (input)
            {
                case GameStarted or GameStopped:
                case ServerJoined or ServerLeft or GameQuit:
                    Forget();
                    break;
                case QuantumTargeted target:
                    _lastTarget = target.Destination;
                    _target = target.Destination;
                    break;
                case RouteCalculated route:
                    // A line whose start is no name leaves none, so that an older start is not taken for this one.
                    _start = route.Start;
                    break;
                case QuantumArrived:
                    // An arrival names no place: the stop is the target the jump was made to, as for a leg. It is
                    // newer than any start, which named where the ship left from.
                    _stop = _lastTarget;
                    _target = null;
                    _start = null;
                    break;
                case ShipFacts facts:
                    _seat = facts.Seat;
                    _role = facts.Role;
                    _ship = facts.Ship;
                    _landed = facts.Landed ?? false;
                    if (facts.Ship is null)
                    {
                        // The ship is gone, so the next one's fuel is read afresh, as the recorder's is.
                        _hydrogenSeen = _quantumSeen = false;
                    }

                    break;
                case StreamChanged { Up: false }:
                    _seat = _role = _ship = null;
                    _landed = false;
                    _hydrogen = _quantum = null;
                    _hydrogenSeen = _quantumSeen = false;
                    break;
                case FuelRead { Fuel: FuelKind.Hydrogen } fuel:
                    _hydrogen = fuel.Value?.Number;
                    _hydrogenSeen |= _hydrogen > 0;
                    break;
                case FuelRead fuel:
                    _quantum = fuel.Value?.Number;
                    _quantumSeen |= _quantum > 0;
                    break;
                case JurisdictionEntered zone:
                    _jurisdiction = zone.Jurisdiction;
                    break;
            }
        }
    }

    private void Forget()
    {
        _seat = _role = _ship = null;
        _landed = false;
        _lastTarget = _stop = _target = _jurisdiction = _start = null;
        _hydrogen = _quantum = null;
        _hydrogenSeen = _quantumSeen = false;
    }
}

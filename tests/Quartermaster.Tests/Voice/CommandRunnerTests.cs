using Quartermaster.Game.Input;
using Quartermaster.Logging;
using Quartermaster.Voice.Commands;
using Quartermaster.Voice.Phrases;

namespace Quartermaster.Tests.Voice;

public sealed class CommandRunnerTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly FakeGameCommands _game = new();
    private readonly TimerTime _time = new();
    private readonly List<Reply> _replies = [];
    private readonly CommandRunner _runner;

    public CommandRunnerTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _runner = new CommandRunner(_game, _replies.Add, work => work(), _time, _log);
    }

    public void Dispose()
    {
        _runner.Dispose();
        _log.Dispose();
        _logText.Dispose();
    }

    [Fact]
    public void Heard_ACommand_IsSentOnceWithTheTone()
    {
        _runner.Heard(PhraseMatcher.Match("Deploy landing gear."));

        Assert.Equal(["deploy_landing_gear"], _game.Sent);
        Assert.Equal([ReplyKind.Sent], Kinds());
        Assert.Contains("The command deploy_landing_gear was sent", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Heard_ACommandWithoutTheFocus_IsNotSentAndSaysWhy()
    {
        _game.Outcomes["toggle_lights"] = SendOutcome.NoFocus;

        _runner.Heard(PhraseMatcher.Match("Toggle lights."));

        Assert.Empty(_game.Sent);
        Assert.Equal([ReplyKind.NoFocus], Kinds());
        Assert.Equal("no_focus", _replies[0].Clip);
        Assert.Contains("The command toggle_lights was not sent: the game lacked the focus", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Heard_SeveralWithOneNotSent_SendsTheRestAndSaysTheFirstReason()
    {
        _game.Outcomes["deploy_landing_gear"] = SendOutcome.NotBound;
        _game.Outcomes["lights_on"] = SendOutcome.Refused;

        _runner.Heard(PhraseMatcher.Match("Gear down, lights on and then enable VTOL."));

        Assert.Equal(["enable_vtol"], _game.Sent);
        Assert.Equal(["deploy_landing_gear", "lights_on", "enable_vtol"], _game.Asked);
        Assert.Equal([ReplyKind.NotBound], Kinds());
    }

    [Fact]
    public void Heard_MoreThanThree_SendsTheFirstThreeAndSaysSo()
    {
        _runner.Heard(PhraseMatcher.Match("Gear down, lights on, open the doors and launch decoys."));

        Assert.Equal(["deploy_landing_gear", "lights_on", "open_the_doors"], _game.Sent);
        Assert.Equal([ReplyKind.Sent, ReplyKind.OnlyFirstThree], Kinds());
        Assert.Contains("Only the first 3 of 4 commands are carried out", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Heard_NoGame_SendsNothing()
    {
        _game.GameRunning = false;

        _runner.Heard(PhraseMatcher.Match("Eject."));

        Assert.Empty(_game.Asked);
        Assert.Equal([ReplyKind.NoGame], Kinds());
    }

    [Fact]
    public void Heard_ADestructiveCommandConfirmed_IsSentOnlyThen()
    {
        _runner.Heard(PhraseMatcher.Match("Eject."));

        Assert.Empty(_game.Asked);
        var question = Assert.Single(_replies);
        Assert.Equal(ReplyKind.Question, question.Kind);
        Assert.Equal("confirm_eject", question.Clip);
        Assert.Equal(CommandRunner.ConfirmationTimeout, _time.LastDue);

        _runner.Heard(PhraseMatcher.Match("Confirm."));

        Assert.Equal(["eject"], _game.Sent);
        Assert.Equal([ReplyKind.Question, ReplyKind.Sent], Kinds());
        Assert.Equal(0, _time.Pending);

        // A second confirmation is no command, so that one never carries over.
        _runner.Heard(PhraseMatcher.Match("Confirm."));
        Assert.Equal(["eject"], _game.Sent);
        Assert.Equal(ReplyKind.SayAgain, _replies[^1].Kind);
    }

    [Fact]
    public void Heard_ADestructiveCommandNotConfirmedInTime_IsDropped()
    {
        _runner.Heard(PhraseMatcher.Match("Self destruct."));

        _time.FireAll();
        _runner.Heard(PhraseMatcher.Match("Confirm."));

        Assert.Empty(_game.Asked);
        Assert.Equal([ReplyKind.Question, ReplyKind.Cancelled, ReplyKind.SayAgain], Kinds());
        Assert.Contains("The confirmation of self_destruct timed out", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Heard_AnotherUtteranceWhileOneWaits_DropsItAndIsHandledAsItself()
    {
        _runner.Heard(PhraseMatcher.Match("Eject."));

        _runner.Heard(PhraseMatcher.Match("Launch decoys."));
        _runner.Heard(PhraseMatcher.Match("Confirm."));

        Assert.Equal(["launch_decoys"], _game.Sent);
        Assert.Equal([ReplyKind.Question, ReplyKind.Cancelled, ReplyKind.Sent, ReplyKind.SayAgain], Kinds());
    }

    [Fact]
    public void Heard_Cancel_DropsTheCommandWaiting()
    {
        _runner.Heard(PhraseMatcher.Match("Eject."));

        _runner.Heard(PhraseMatcher.Match("Cancel."));

        Assert.Empty(_game.Asked);
        Assert.Equal([ReplyKind.Question, ReplyKind.Cancelled], Kinds());
        Assert.Equal(0, _time.Pending);
    }

    [Fact]
    public void Heard_ADestructiveCommandAmongOthers_SendsThemAndWaitsForTheConfirmation()
    {
        _runner.Heard(PhraseMatcher.Match("Lights off and eject."));

        Assert.Equal(["lights_off"], _game.Sent);
        Assert.Equal([ReplyKind.Question, ReplyKind.Sent], Kinds());
    }

    [Fact]
    public void Heard_ASecondDestructiveCommand_ReplacesTheFirst()
    {
        _runner.Heard(PhraseMatcher.Match("Eject."));
        _runner.Heard(PhraseMatcher.Match("Self destruct."));

        _runner.Heard(PhraseMatcher.Match("Confirmed."));

        Assert.Equal(["self_destruct"], _game.Sent);
    }

    [Fact]
    public void Heard_Unmatched_IsNotUnderstoodAndSendsNothing()
    {
        _runner.Heard(PhraseMatcher.Match("Put the wheels down."));

        Assert.Empty(_game.Asked);
        Assert.Equal([ReplyKind.SayAgain], Kinds());
    }

    [Fact]
    public void Heard_NoSpeech_SaysNothing()
    {
        _runner.Heard(PhraseMatcher.Match("[BLANK_AUDIO]"));

        Assert.Empty(_replies);
    }

    private List<ReplyKind> Kinds() => [.. _replies.Select(r => r.Kind)];

    private sealed class FakeGameCommands : IGameCommands
    {
        public bool GameRunning { get; set; } = true;

        /// <summary>The outcome of each command by its name; sent when none is given.</summary>
        public Dictionary<string, SendOutcome> Outcomes { get; } = [];

        public List<string> Asked { get; } = [];

        public List<string> Sent { get; } = [];

        public void Send(FixedPhrase command, Action<SendOutcome> done)
        {
            Asked.Add(command.Name);
            var outcome = Outcomes.GetValueOrDefault(command.Name, SendOutcome.Sent);
            if (outcome == SendOutcome.Sent)
            {
                Sent.Add(command.Name);
            }

            done(outcome);
        }
    }
}

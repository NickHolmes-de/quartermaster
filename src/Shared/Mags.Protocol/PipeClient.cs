using System.IO.Pipes;

namespace Mags.Protocol;

/// <summary>The handshake was made: <paramref name="Stream"/> is the open connection, which the caller disposes.</summary>
public sealed record HandshakeOpened(Stream Stream);

/// <summary>
/// No background app answered: none is running, another client holds its one connection, it closed the pipe without a
/// word, or its answer did not come in time. Each may pass, so the caller may try again.
/// </summary>
public sealed record HandshakeUnreached;

/// <summary>
/// The background app, or a pipe of its name, refused the connection, with the reason, which is one of the protocol's
/// own sentences.
/// </summary>
public sealed record HandshakeRefused(string Reason);

/// <summary>What became of a client's handshake (docs/app-pipe.md "The Handshake").</summary>
public union PipeHandshake(HandshakeOpened, HandshakeUnreached, HandshakeRefused);

/// <summary>
/// The UI process's end of the pipe (ADR 0043, docs/app-pipe.md): it opens the background app's pipe, refusing one
/// another account made, and makes the version handshake, speaking first.
/// </summary>
/// <param name="name">The pipe's name; <see cref="Contract.PipeName"/> unless a test gives another.</param>
/// <param name="connectWait">How long to wait for the pipe to accept the client; <see cref="ConnectWait"/> unless a test gives another.</param>
/// <param name="answerWait">How long to wait for the app's answer to the hello; <see cref="AnswerWait"/> unless a test gives another.</param>
public sealed class PipeClient(string name, TimeSpan? connectWait = null, TimeSpan? answerWait = null)
{
    /// <summary>How long a client waits for the pipe to accept it.</summary>
    public static readonly TimeSpan ConnectWait = TimeSpan.FromSeconds(1);

    /// <summary>How long a client waits for the app's answer to its hello.</summary>
    public static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(5);

    private readonly TimeSpan _connectWait = connectWait ?? ConnectWait;
    private readonly TimeSpan _answerWait = answerWait ?? AnswerWait;

    /// <summary>
    /// Opens the pipe and makes the handshake. The stream of a <see cref="HandshakeOpened"/> is the caller's; every
    /// other outcome leaves nothing open.
    /// </summary>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    public async Task<PipeHandshake> ConnectAsync(CancellationToken cancellationToken)
    {
        // CurrentUserOnly refuses a pipe whose owner is not this process's account, so that another account's process
        // can't stand in for the app.
        var stream = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        PipeHandshake outcome = new HandshakeUnreached();
        try
        {
            await stream.ConnectAsync(_connectWait, cancellationToken);
            await PipeFraming.WriteAsync(stream, new Hello(PipeFraming.Version), cancellationToken);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            wait.CancelAfter(_answerWait);
            outcome = await PipeFraming.ReadAsync(stream, wait.Token) switch
            {
                Hello { Version: PipeFraming.Version } => new HandshakeOpened(stream),
                Hello other => new HandshakeRefused($"The background app speaks protocol {other.Version}, not {PipeFraming.Version}"),
                Refused refused => new HandshakeRefused(refused.Reason),
                null => new HandshakeUnreached(),
                _ => new HandshakeRefused("The background app's first message was no hello"),
            };
        }
        catch (PipeProtocolException e)
        {
            outcome = new HandshakeRefused(e.Message);
        }
        catch (UnauthorizedAccessException)
        {
            outcome = new HandshakeRefused("The pipe belongs to another account");
        }
        catch (Exception e) when (e is TimeoutException or IOException or ObjectDisposedException
            || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // No pipe of the name, its one connection held, the pipe closed within the handshake, or no answer in
            // time: each may pass, so the caller may try again.
        }
        finally
        {
            if (outcome is not HandshakeOpened)
            {
                await stream.DisposeAsync();
            }
        }

        // A cancellation that surfaced as the pipe failing is still a cancellation.
        if (outcome is not HandshakeOpened)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        return outcome;
    }
}

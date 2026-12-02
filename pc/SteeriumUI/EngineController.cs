using Steerium;

namespace SteeriumUI;

/// <summary>
/// Owns the receiver's lifetime for the window: starts it on a background thread,
/// stops it cleanly, and hands back the live <see cref="EngineState"/> to read.
///
/// The receiver is a blocking loop that reconnects on its own, so "stop" is not a
/// cancellation token it polls at convenient moments - it is the same
/// <c>RunState.Running</c> flag the console build's Ctrl+C sets, checked at the
/// top of each iteration. Stopping therefore takes up to about one connect
/// timeout, which is why <see cref="StopAsync"/> exists rather than a Stop() that
/// would block the UI thread while the window is closing.
/// </summary>
public sealed class EngineController
{
    private readonly object _gate = new();
    private RunState? _state;
    private Thread? _thread;

    public EngineState State { get; } = new();

    /// <summary>Raised on the receiver thread when the loop exits, for any reason.</summary>
    public event Action<int>? Stopped;

    public bool IsRunning
    {
        get { lock (_gate) return _thread is { IsAlive: true }; }
    }

    public void Start(string[] args)
    {
        lock (_gate)
        {
            if (_thread is { IsAlive: true }) return;

            var options = Options.Parse(args);
            var state = new RunState();
            _state = state;

            var thread = new Thread(() =>
            {
                var code = -1;
                try
                {
                    code = Program.Run(options, state, State);
                }
                catch (Exception ex)
                {
                    // The loop is meant to handle its own failures; anything
                    // reaching here is a bug, and silently killing the thread
                    // would leave the window claiming to be running forever.
                    State.LastError = ex.Message;
                    Ui.Log($"ERROR  receiver stopped unexpectedly: {ex.Message}");
                }
                finally
                {
                    State.ClearLive();
                    State.Running = false;
                    Stopped?.Invoke(code);
                }
            })
            {
                IsBackground = true,
                Name = "steerium-receiver"
            };

            _thread = thread;
            thread.Start();
        }
    }

    /// <summary>
    /// Asks the loop to stop and waits up to <paramref name="timeoutMs"/> for it,
    /// off the UI thread. Returns whether it actually finished in time; a false
    /// return is safe to ignore at shutdown, since the thread is a background one
    /// and will not hold the process open.
    /// </summary>
    public async Task<bool> StopAsync(int timeoutMs = 4000)
    {
        Thread? thread;
        lock (_gate)
        {
            if (_state is not null) _state.Running = false;
            thread = _thread;
        }

        if (thread is null) return true;

        var finished = await Task.Run(() => thread.Join(timeoutMs)).ConfigureAwait(false);

        lock (_gate)
        {
            if (ReferenceEquals(_thread, thread))
            {
                _thread = null;
                _state = null;
            }
        }

        return finished;
    }
}

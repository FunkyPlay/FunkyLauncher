using System.Windows.Threading;

namespace FunkyLauncher.Core;

/// <summary>(support: "Checking the game…" hung on the screen while the install had long stopped with an error).
/// Progress&lt;T&gt; puts every report into the window's queue, even one made by the window's own thread. When the work then failed
/// at once, the error text was written first and the queued report wrote the old step over it. Here a report made on the
/// window's thread is shown at once; one from another thread goes into the queue as before (its order is kept there).</summary>
public sealed class UiProgress<T>(Action<T> show) : IProgress<T>
{
    private readonly Dispatcher? _ui = Dispatcher.FromThread(Thread.CurrentThread);
    private readonly IProgress<T> _queued = new Progress<T>(show);

    public void Report(T value)
    {
        if (_ui != null && _ui.CheckAccess()) show(value);
        else _queued.Report(value);
    }
}

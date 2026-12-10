using System.Threading;
using Avalonia.Threading;

namespace Spat;

// A second instance would register its own global hotkeys for the same keys, so every press would
// trigger dictation in both windows. A named mutex is released by the OS when the owning process
// dies, so a crash never locks the next launch out. The named event is how a launch that cannot
// take the mutex asks the holder to un-tray its window instead of dying silently.
internal sealed class SingleInstanceLock : IDisposable
{
    private const string MutexName = @"Local\Spat.SingleInstance";
    private const string WakeEventName = @"Local\Spat.SingleInstance.Wake";

    internal static SingleInstanceLock? Held { get; private set; }

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _wakeEvent;
    private CancellationTokenSource? _wakeWatch;

    private SingleInstanceLock(Mutex mutex, EventWaitHandle wakeEvent)
    {
        _mutex = mutex;
        _wakeEvent = wakeEvent;
    }

    public static SingleInstanceLock? TryAcquire()
    {
        var mutex = new Mutex(false, MutexName);

        try
        {
            // WaitOne returns true on a clean acquisition. An AbandonedMutexException means the
            // previous holder died and this process now owns the mutex. A false return with no
            // exception means another live process holds it.
            if (!mutex.WaitOne(TimeSpan.Zero))
            {
                return null;
            }
        }
        catch (AbandonedMutexException)
        {
            // Ownership transferred after the prior holder died; fall through and keep it.
        }

        var wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);
        return Held = new SingleInstanceLock(mutex, wakeEvent);
    }

    public static void WakeRunningInstance()
    {
        try
        {
            using var wakeEvent = EventWaitHandle.OpenExisting(WakeEventName);
            wakeEvent.Set();
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            // No live holder to wake.
        }
    }

    // Waits on a pool thread for a second launch's signal, then hands the show request to the UI
    // thread. Every process other than the holder exits immediately, so signals simply coalesce.
    public void StartWakeWatch(Action onWake)
    {
        _wakeWatch = new CancellationTokenSource();
        var token = _wakeWatch.Token;

        ThreadPool.QueueUserWorkItem(_ =>
        {
            while (_wakeEvent.WaitOne())
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                Dispatcher.UIThread.Post(() =>
                {
                    if (!token.IsCancellationRequested)
                    {
                        onWake();
                    }
                });
            }
        });
    }

    public void Dispose()
    {
        _wakeWatch?.Cancel();
        _wakeWatch?.Dispose();
        _wakeWatch = null;

        // Unblock the pool thread parked in WaitOne.
        _wakeEvent.Set();
        _wakeEvent.Dispose();
        _mutex.ReleaseMutex();
        _mutex.Dispose();

        Held = null;
    }
}
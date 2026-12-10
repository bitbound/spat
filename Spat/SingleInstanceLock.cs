using System.Threading;

namespace Spat;

// A second instance would register its own global hotkeys for the same keys, so every press would
// trigger dictation in both windows. A named mutex is released by the OS when the owning process
// dies, so a crash never locks the next launch out.
internal sealed class SingleInstanceLock : IDisposable
{
    private const string MutexName = @"Local\Spat.SingleInstance";

    private readonly Mutex _mutex;

    private SingleInstanceLock(Mutex mutex)
    {
        _mutex = mutex;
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

        return new SingleInstanceLock(mutex);
    }

    public void Dispose()
    {
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
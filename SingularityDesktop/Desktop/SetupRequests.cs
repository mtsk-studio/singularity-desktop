using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SingularityDesktop;

// WM_TIMER messages can starve behind continuous rendering. Watch the named
// events independently, then marshal a single request onto the UI thread.
internal sealed class SetupRequests : IDisposable
{
    readonly Control target;
    readonly Action<bool> shutdown;
    readonly RegisteredWaitHandle updateWait, removeWait;
    volatile bool disposed;
    int pending;

    internal SetupRequests(Control target, WaitHandle update, WaitHandle remove, Action<bool> shutdown)
    {
        this.target = target;
        this.shutdown = shutdown;
        // Create the marshaling handle on its owner thread before starting either wait.
        _ = target.Handle;
        updateWait = ThreadPool.RegisterWaitForSingleObject(update, Queue, false, Timeout.Infinite, false);
        try
        {
            removeWait = ThreadPool.RegisterWaitForSingleObject(remove, Queue, true, Timeout.Infinite, false);
        }
        catch
        {
            updateWait.Unregister(null);
            throw;
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeWaitHandle OpenMutex(uint access, bool inherit, string name);

    internal static bool RemovalPending()
    {
        // The uninstaller may be elevated. Query existence only, without
        // requesting permission to modify or take ownership of its mutex.
        const uint synchronize = 0x00100000;
        using var active = OpenMutex(synchronize, false, @"Global\SingularityDesktop-Removing-v1");
        return !active.IsInvalid || Marshal.GetLastWin32Error() == 5; // access denied
    }

    void Queue(object? state, bool timedOut)
    {
        if (disposed)
            return;
        int request = state is true ? 2 : 1;
        if (Interlocked.Or(ref pending, request) != 0)
            return;
        try
        {
            target.BeginInvoke((Action)DispatchPending);
        }
        catch (InvalidOperationException)
        {
            // The window may have been destroyed between the signal and dispatch.
            Interlocked.Exchange(ref pending, 0);
        }
    }

    // The regular UI loop can also drain a request while a posted callback is
    // delayed. A second dispatch observes zero and cannot repeat the shutdown.
    internal void DispatchPending()
    {
        if (Volatile.Read(ref pending) == 0 || disposed || target.IsDisposed)
            return;
        int requests = Interlocked.Exchange(ref pending, 0);
        if ((requests & 2) != 0 && RemovalPending())
            shutdown(true);
        else if ((requests & 1) != 0)
            shutdown(false);
    }

    public void Dispose()
    {
        disposed = true;
        updateWait.Unregister(null);
        removeWait.Unregister(null);
    }
}

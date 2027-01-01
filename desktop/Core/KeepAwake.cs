// OpenJamboree desktop launcher. AGPL v3, see LICENSE.txt and NOTICE.txt.
using System.Runtime.InteropServices;

namespace OpenJamboree.Desktop.Core;

/// <summary>Keeps Windows from sleeping during the half-hour build (the screen may still turn off).</summary>
sealed class KeepAwake : IDisposable
{
    // the request belongs to the thread that makes it, and awaits move between threads: this one lives as long as the build
    readonly ManualResetEventSlim done = new();

    public KeepAwake()
    {
        if (!OperatingSystem.IsWindows()) return;
        new Thread(() => { SetThreadExecutionState(0x80000001); done.Wait(); }) { IsBackground = true }.Start();
    }

    public void Dispose() => done.Set();

    [DllImport("kernel32.dll")]
    static extern uint SetThreadExecutionState(uint flags);
}

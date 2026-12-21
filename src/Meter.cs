using System.Runtime.InteropServices;
using Raylib_cs;

/// <summary>What a frame costs: time spent preparing it, and garbage made. The test bot's own work is left out.</summary>
static unsafe class Meter
{
    static readonly delegate* unmanaged<void> finish = OperatingSystem.IsLinux() && NativeLibrary.TryLoad("libGL.so.1", out nint gl) ? (delegate* unmanaged<void>)NativeLibrary.GetExport(gl, "glFinish") : null;
    static double start, skipped;
    static long bytes, spared;
    public static readonly List<double> Work = new(20000);
    public static readonly List<double> Whole = new(20000);
    public static readonly List<long> Garbage = new(20000);

    public static void Begin()
    {
        (skipped, spared) = (0, 0);
        bytes = GC.GetAllocatedBytesForCurrentThread();
        start = Raylib.GetTime();
    }

    public static void Skip(Bot other)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        double from = Raylib.GetTime();
        other.Think();
        skipped += Raylib.GetTime() - from;
        spared += GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>Everything is submitted; what follows is the driver and the wait for the screen.</summary>
    public static void Mark()
    {
        if (start == 0) return;
        Work.Add((Raylib.GetTime() - start - skipped) * 1000);
        Garbage.Add(GC.GetAllocatedBytesForCurrentThread() - bytes - spared);
        if (finish != null)
        {
            // Wait for the graphics chip, before the desktop adds work of its own.
            Rlgl.DrawRenderBatchActive();
            finish();
            Whole.Add((Raylib.GetTime() - start - skipped) * 1000);
        }
        start = 0;
    }
}

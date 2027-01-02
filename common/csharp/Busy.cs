// What a command that takes long is doing, and how it is cancelled. Every wait of a driver calls Halt ( or Sleep ): a
// command is cancelled by `wj n cancel` ( MCP ), Ctrl+C or `adhocscope wj cancel` ( command line ) and ends there as a
// failed one does - what it had set goes back. A command line that takes over 3 s says on stderr what it waits for.

using System.Diagnostics;

namespace AdHocScope;

/// <summary>The command was cancelled. Not a ScopeException: a driver that tries again or goes on after an error of the
/// instrument does not swallow it.</summary>
public sealed class CancelledException() : Exception("cancelled");

internal static class Busy
{
    /// <summary>One command that runs.</summary>
    internal sealed class Run
    {
        public CancellationToken Stop;
        public bool ByFile; // a command line: `wj cancel` of another process reaches it
        public volatile bool Asked;
        public bool Delivered; // thrown once: what cleans up after it waits for the instrument undisturbed
        public int Kept; // > 0: not to be cancelled now
        public string? Why;
        public string Name = "", What = "";
        public readonly long Began = Environment.TickCount64;
        public readonly DateTime Since = DateTime.UtcNow;
        public long StepSince = Environment.TickCount64;
        public double Limit, Part = -1; // seconds the step may take; 0..1 done, -1: not known
        long looked;

        public bool Wanted
        {
            get
            {
                if (Asked || Stop.IsCancellationRequested)
                    return true;
                if (!ByFile || Environment.TickCount64 - looked < 300)
                    return false;
                looked = Environment.TickCount64;
                var flag = CancelFile;
                return File.Exists(flag) && File.GetLastWriteTimeUtc(flag) > Since && (Asked = true);
            }
        }

        /// <summary>What it does now, one short line; "": nothing to tell.</summary>
        public string Line()
        {
            var spent = (Environment.TickCount64 - StepSince) / 1000.0;
            var what = What;
            if (what.Length == 0)
                return "";
            var how = Part >= 0 ? $" {Part * 100:0}%" + (Part is > 0.02 and < 1 && spent > 2 ? $", ~{spent / Part * (1 - Part):0}s left" : "")
                : Limit > spent ? $", {Limit - spent:0}s left of {Limit:0}" : $", {spent:0}s so far";
            return what + how + (Kept > 0 && Why != null ? $" ( cannot be cancelled now: {Why} )" : "");
        }
    }

    static readonly AsyncLocal<Run?> current = new();

    internal static Run? Current => current.Value;

    /// <summary>A command begins; what was running before it comes back at the end ( a command run by a command ).</summary>
    internal static IDisposable Command(string name, CancellationToken stop = default, bool byFile = false)
    {
        var was = current.Value;
        current.Value = new Run { Name = name, Stop = stop, ByFile = byFile };
        return new Back(() => current.Value = was);
    }

    /// <summary>Here a cancelled command ends.</summary>
    public static void Halt()
    {
        if (current.Value is { Delivered: false, Kept: 0 } run && run.Wanted)
        {
            run.Delivered = true;
            throw new CancelledException();
        }
    }

    /// <summary>Thread.Sleep that a cancel ends.</summary>
    public static void Sleep(double milliseconds)
    {
        var until = Environment.TickCount64 + (long)milliseconds;
        do
        {
            Halt();
            Thread.Sleep((int)Math.Clamp(until - Environment.TickCount64, 0, 100));
        } while (Environment.TickCount64 < until);
    }

    /// <summary>The result of a task, waited for so that a cancel ends the wait.</summary>
    public static T Await<T>(Task<T> task)
    {
        while (!((IAsyncResult)task).AsyncWaitHandle.WaitOne(200))
            Halt();
        return task.GetAwaiter().GetResult();
    }

    /// <summary>A file that is written: a cancel on the way leaves no half of it.</summary>
    public static void Writing(string path, Action write)
    {
        try
        {
            write();
        }
        catch (CancelledException)
        {
            File.Delete(path);
            throw;
        }
    }

    /// <summary>What the command waits for or does from here on, and how long it may take at most ( 0: not known ).</summary>
    public static IDisposable Step(string what, double seconds = 0)
    {
        if (current.Value is not { } run)
            return new Back(() => { });
        var was = (run.What, run.StepSince, run.Limit, run.Part);
        (run.What, run.StepSince, run.Limit, run.Part) = (what, Environment.TickCount64, seconds, -1);
        return new Back(() => (run.What, run.StepSince, run.Limit, run.Part) = was);
    }

    /// <summary>The share of the present step that is done, 0..1.</summary>
    public static void Done(double part)
    {
        if (current.Value is { } run)
            run.Part = Math.Clamp(part, 0, 1);
    }

    /// <summary>Not cancellable until disposed: why, for one who asks. A part written half would leave the instrument
    /// worse off; a restore after a cancel must run to its end.</summary>
    public static IDisposable Keep(string? why = null)
    {
        if (current.Value is not { } run)
            return new Back(() => { });
        var was = run.Why;
        run.Kept++;
        run.Why = why ?? was;
        return new Back(() =>
        {
            run.Kept--;
            run.Why = was;
        });
    }

    sealed class Back(Action back) : IDisposable
    {
        public void Dispose() => back();
    }

    // ------------------------------------------------------------------------------------------- the command line

    static string CancelFile => Path.Combine(Scope.Folder, ".cancel");
    static string StatusFile(int process) => Path.Combine(Scope.Folder, $".busy-{process}");

    /// <summary>A command line: says on stderr what it waits for ( from 3 s on, then every 10 s ) and keeps it for `wj` of
    /// another process; Ctrl+C cancels it, a second Ctrl+C ends the program.</summary>
    internal static IDisposable Shown(TextWriter to)
    {
        if (current.Value is not { } run)
            return new Back(() => { });
        var file = StatusFile(Environment.ProcessId);
        long said = 0;
        var written = false;
        var timer = new Timer(_ =>
        {
            var line = run.Line();
            var now = Environment.TickCount64;
            if (line.Length == 0 || now - run.Began < 3000)
                return;
            try
            {
                Directory.CreateDirectory(Scope.Folder);
                File.WriteAllText(file, $"{run.Name}: {line}");
                written = true;
                if (said == 0 || now - said >= 10_000)
                {
                    said = now;
                    to.WriteLine($"... {line} ( Ctrl+C or `adhocscope wj cancel` cancels )");
                    to.Flush();
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
                // status only
            }
        }, null, 1000, 500);
        ConsoleCancelEventHandler stop = (_, e) =>
        {
            if (run.Kept > 0)
            {
                e.Cancel = true;
                to.WriteLine($"... not cancelled: {run.Why ?? "it is setting the instrument back"}");
            }
            else if (!run.Asked)
            {
                e.Cancel = true;
                run.Asked = true;
                to.WriteLine("... cancelling; Ctrl+C again ends the program at once");
            }
        };
        try
        {
            Console.CancelKeyPress += stop;
        }
        catch (Exception e) when (e is IOException or PlatformNotSupportedException)
        {
            // no console to listen at
        }

        return new Back(() =>
        {
            timer.Dispose();
            try
            {
                Console.CancelKeyPress -= stop;
                if (written)
                    File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
            }
        });
    }

    /// <summary>`wj [cancel]` of a command line: what other command lines of this folder of captures do, or cancel them.</summary>
    internal static string Others(bool cancel)
    {
        var lines = new List<string>();
        if (Directory.Exists(Scope.Folder))
            foreach (var file in Directory.EnumerateFiles(Scope.Folder, ".busy-*"))
                try
                {
                    var id = int.Parse(Path.GetFileName(file)[6..]);
                    if (id == Environment.ProcessId)
                        continue;
                    using var process = Process.GetProcessById(id); // throws: it has gone
                    lines.Add($"{id}: {File.ReadAllText(file)}");
                }
                catch (ArgumentException)
                {
                    File.Delete(file); // left by a command that was killed
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException)
                {
                }

        if (cancel)
        {
            Directory.CreateDirectory(Scope.Folder);
            File.WriteAllText(CancelFile, "");
        }

        return lines.Count == 0 ? cancel ? "cancel asked; no command of this folder has run longer than 3 s" : "no command of this folder runs longer than 3 s"
            : string.Join('\n', lines) + (cancel ? "\ncancel asked: each ends at its next wait and sets back what it had set" : "\n( wj cancel cancels them )");
    }
}

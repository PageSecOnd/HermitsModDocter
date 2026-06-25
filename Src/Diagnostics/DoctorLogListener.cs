using System.Collections.Concurrent;
using System.Text;
using Godot;
using Godot.Collections;

namespace HermitsModDoctor.Diagnostics;

internal sealed record LiveLogEntry(DateTimeOffset Timestamp, bool IsError, string Message);

public partial class DoctorLogListener : Godot.Logger
{
    private const int MaximumEntries = 1200;
    private static readonly ConcurrentQueue<LiveLogEntry> Entries = new();
    private static int _entryCount;

    public override void _LogMessage(string message, bool error)
    {
        Add(error, message);
    }

    public override void _LogError(
        string function,
        string file,
        int line,
        string code,
        string rationale,
        bool editorNotify,
        int errorType,
        Array<ScriptBacktrace> scriptBacktraces)
    {
        StringBuilder builder = new();
        builder.Append(rationale).AppendLine();
        if (!string.IsNullOrWhiteSpace(code))
            builder.AppendLine(code);
        builder.Append(file).Append(':').Append(line).Append(" @ ").Append(function);
        try
        {
            foreach (ScriptBacktrace backtrace in scriptBacktraces)
            {
                if (!backtrace.IsEmpty())
                    builder.AppendLine().Append(backtrace.Format());
            }
        }
        catch
        {
            // Logger callbacks must never throw.
        }
        Add(true, builder.ToString());
    }

    internal static List<LiveLogEntry> Snapshot(int maxEntries = 500) =>
        Entries.Reverse().Take(Math.Max(1, maxEntries)).Reverse().ToList();

    private static void Add(bool error, string message)
    {
        Entries.Enqueue(new LiveLogEntry(DateTimeOffset.Now, error, message));
        int count = Interlocked.Increment(ref _entryCount);
        while (count > MaximumEntries && Entries.TryDequeue(out _))
            count = Interlocked.Decrement(ref _entryCount);
    }
}

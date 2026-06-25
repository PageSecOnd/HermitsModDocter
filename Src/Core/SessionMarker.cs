using System.Diagnostics;
using System.Text.Json;
using HermitsModDoctor.Config;

namespace HermitsModDoctor.Core;

internal static class SessionMarker
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static string LockPath => Path.Combine(DoctorSettings.SettingsDirectory, "session.lock.json");
    internal static string PreviousUncleanPath => Path.Combine(DoctorSettings.SettingsDirectory, "previous-unclean-session.json");
    internal static string LastUnhandledPath => Path.Combine(DoctorSettings.SettingsDirectory, "last-unhandled-exception.json");

    internal static void Start()
    {
        try
        {
            Directory.CreateDirectory(DoctorSettings.SettingsDirectory);
            if (File.Exists(LockPath))
            {
                bool wasCurrentProcess = false;
                try
                {
                    using JsonDocument old = JsonDocument.Parse(File.ReadAllText(LockPath));
                    if (old.RootElement.TryGetProperty("processId", out JsonElement pidElement) && pidElement.TryGetInt32(out int pid))
                        wasCurrentProcess = pid == Environment.ProcessId;
                }
                catch
                {
                    // Treat unreadable lock as unclean evidence.
                }

                if (!wasCurrentProcess)
                    File.Copy(LockPath, PreviousUncleanPath, overwrite: true);
            }

            File.WriteAllText(LockPath, JsonSerializer.Serialize(new
            {
                processId = Environment.ProcessId,
                startedAt = DateTimeOffset.Now,
                executable = Environment.ProcessPath,
                processName = Process.GetCurrentProcess().ProcessName
            }, JsonOptions));
        }
        catch (Exception e)
        {
            ModEntry.Logger.Warn($"Could not create session marker. {e.Message}");
        }
    }

    internal static void MarkClean()
    {
        try
        {
            if (File.Exists(LockPath))
                File.Delete(LockPath);
        }
        catch
        {
            // Best effort during shutdown.
        }
    }

    internal static void RecordUnhandled(Exception? exception, string origin)
    {
        try
        {
            Directory.CreateDirectory(DoctorSettings.SettingsDirectory);
            File.WriteAllText(LastUnhandledPath, JsonSerializer.Serialize(new
            {
                recordedAt = DateTimeOffset.Now,
                origin,
                exceptionType = exception?.GetType().FullName ?? "unknown",
                message = exception?.Message ?? "No exception object was provided.",
                stackTrace = exception?.ToString() ?? string.Empty
            }, JsonOptions));
        }
        catch
        {
            // There is nothing safer to do inside an unhandled-exception path.
        }
    }
}

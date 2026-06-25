namespace HermitsModDoctor.Core;

internal static class CrashCapture
{
    private static bool _installed;

    internal static void Install()
    {
        if (_installed)
            return;
        _installed = true;

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            SessionMarker.RecordUnhandled(args.ExceptionObject as Exception, "AppDomain.UnhandledException");
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            SessionMarker.RecordUnhandled(args.Exception, "TaskScheduler.UnobservedTaskException");
        };
    }
}

using Godot;
using HermitsModDoctor.Config;
using HermitsModDoctor.Core;
using HermitsModDoctor.Diagnostics;
using HermitsModDoctor.UI;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;

namespace HermitsModDoctor;

[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    public const string ModId = "HermitsModDoctor";

    public static MegaCrit.Sts2.Core.Logging.Logger Logger { get; } = new(ModId, LogType.Generic);
    private static readonly DoctorLogListener LiveLogListener = new();

    public static void Initialize()
    {
        DoctorSettings.Load();
        Loc.SetLanguage(DoctorSettings.Current.Language);
        CrashCapture.Install();
        OS.AddLogger(LiveLogListener);
        DoctorRoot.DeferredAttach();
        ModConfigBridge.DeferredRegister();
        Logger.Info("Initialized. Press F8 or use the dev-console command 'moddoctor'.");
    }
}

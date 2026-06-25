using HermitsModDoctor.Core;
using HermitsModDoctor.UI;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;

namespace HermitsModDoctor.Commands;

public sealed class ModDoctorCommand : AbstractConsoleCmd
{
    public override string CmdName => "moddoctor";
    public override string Args => "[open|scan|export|tools|clear]";
    public override string Description => Loc.T("command.description", "Open or run Hermit's Mod Doctor");
    public override bool IsNetworked => false;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        DoctorRoot? root = DoctorRoot.Instance;
        if (root == null)
            return new CmdResult(false, Loc.T("command.not_attached", "Mod Doctor UI has not attached to the scene tree yet."));

        string action = args.FirstOrDefault()?.ToLowerInvariant() ?? "open";
        switch (action)
        {
            case "open":
                root.OpenWindow();
                return new CmdResult(true, Loc.T("command.opened", "Opened Mod Doctor."));
            case "scan":
                root.RequestScan();
                root.OpenWindow();
                return new CmdResult(true, Loc.T("command.scan_queued", "Queued a Mod Doctor scan."));
            case "export":
                return root.ExportLatest() is { } report
                    ? new CmdResult(true, Loc.F("command.exported", "Exported report: {0}", report.MarkdownPath))
                    : new CmdResult(false, Loc.T("command.scan_first_export", "Run a scan before exporting."));
            case "tools":
                return root.GenerateTools() is { } tools
                    ? new CmdResult(true, Loc.F("command.tools_generated", "Generated recovery tools: {0}", tools.Directory))
                    : new CmdResult(false, Loc.T("command.scan_first_tools", "Run a scan before generating tools."));
            case "clear":
                root.ClearOldMarkers();
                return new CmdResult(true, Loc.T("command.cleared", "Cleared old Mod Doctor crash markers."));
            default:
                return new CmdResult(false, Loc.F("command.unknown", "Unknown action '{0}'. Expected: open, scan, export, tools, or clear.", action));
        }
    }
}

using HermitsModDoctor.UI;
using MegaCrit.Sts2.Core.DevConsole;
using MegaCrit.Sts2.Core.DevConsole.ConsoleCommands;
using MegaCrit.Sts2.Core.Entities.Players;

namespace HermitsModDoctor.Commands;

public sealed class ModDoctorCommand : AbstractConsoleCmd
{
    public override string CmdName => "moddoctor";
    public override string Args => "[open|scan|export|tools|clear]";
    public override string Description => "Open or run Hermit's Mod Doctor";
    public override bool IsNetworked => false;

    public override CmdResult Process(Player? issuingPlayer, string[] args)
    {
        DoctorRoot? root = DoctorRoot.Instance;
        if (root == null)
            return new CmdResult(false, "Mod Doctor UI has not attached to the scene tree yet.");

        string action = args.FirstOrDefault()?.ToLowerInvariant() ?? "open";
        switch (action)
        {
            case "open":
                root.OpenWindow();
                return new CmdResult(true, "Opened Mod Doctor.");
            case "scan":
                root.RequestScan();
                root.OpenWindow();
                return new CmdResult(true, "Queued a Mod Doctor scan.");
            case "export":
                return root.ExportLatest() is { } report
                    ? new CmdResult(true, $"Exported report: {report.MarkdownPath}")
                    : new CmdResult(false, "Run a scan before exporting.");
            case "tools":
                return root.GenerateTools() is { } tools
                    ? new CmdResult(true, $"Generated recovery tools: {tools.Directory}")
                    : new CmdResult(false, "Run a scan before generating tools.");
            case "clear":
                root.ClearOldMarkers();
                return new CmdResult(true, "Cleared old Mod Doctor crash markers.");
            default:
                return new CmdResult(false, $"Unknown action '{action}'. Expected: open, scan, export, tools, or clear.");
        }
    }
}

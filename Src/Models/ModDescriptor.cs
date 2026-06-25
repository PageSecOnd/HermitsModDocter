namespace HermitsModDoctor.Models;

internal enum ModSourceKind
{
    Loaded,
    Local,
    Workshop,
    Extra,
    Unknown
}

internal sealed class ModDependency
{
    public required string Id { get; init; }
    public string? MinimumVersion { get; init; }
    public string? MaximumVersion { get; init; }
    public string? ExactVersion { get; init; }
}

internal sealed class ModDescriptor
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public string Version { get; set; } = string.Empty;
    public string? MinimumGameVersion { get; set; }
    public string DirectoryPath { get; set; } = string.Empty;
    public string ManifestPath { get; set; } = string.Empty;
    public ModSourceKind Source { get; set; }
    public bool IsLoaded { get; set; }
    public bool IsManifestValid { get; set; } = true;
    public bool? DeclaresDll { get; set; }
    public bool? DeclaresPck { get; set; }
    public bool? AffectsGameplay { get; set; }
    public List<ModDependency> Dependencies { get; set; } = [];
    public List<string> DllFiles { get; set; } = [];
    public List<string> PckFiles { get; set; } = [];
    public List<string> AssemblyNames { get; set; } = [];
    public List<string> ParseWarnings { get; set; } = [];

    public string DisplayName => string.IsNullOrWhiteSpace(Name) ? Id : Name;
}

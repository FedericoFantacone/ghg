namespace GHG.AntiCheat.Core.Models;

public sealed class ModuleSnapshot
{
    public string Name { get; set; } = string.Empty;
    public string? FilePath { get; set; }
    public long BaseAddress { get; set; }
    public long Size { get; set; }
    public bool IsGameModule { get; set; }
    public bool IsSystemModule { get; set; }
    public bool IsSteamModule { get; set; }
    public bool IsGhgModule { get; set; }
    public bool IsSigned { get; set; }
    public bool IsSignatureChecked { get; set; }
    public SecurityLevel Level { get; set; } = SecurityLevel.Clean;
    public string? Reason { get; set; }

    public string SizeText => Size <= 0 ? "—" : $"{Size / 1024.0 / 1024.0:0.0} MB";
    public string BaseText => $"0x{BaseAddress:X8}";
}

public sealed class ProcessSnapshot
{
    public int Pid { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Path { get; set; }
    public string? Company { get; set; }
    public long WorkingSetBytes { get; set; }
    public SecurityLevel Level { get; set; } = SecurityLevel.Warning;
    public string Reason { get; set; } = string.Empty;
}

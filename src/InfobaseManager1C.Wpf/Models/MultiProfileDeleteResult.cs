namespace InfobaseManager1C.Wpf.Models;

public sealed class MultiProfileDeleteResult
{
    public int ProfilesChecked { get; set; }
    public int ProfilesChanged { get; set; }
    public int ProfilesWithoutFile { get; set; }
    public int ProfilesUnchanged { get; set; }
    public int BasesRemoved { get; set; }
    public int Errors { get; set; }
    public List<string> BackupPaths { get; set; } = new();
    public Dictionary<string, string> ProfileStatuses { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

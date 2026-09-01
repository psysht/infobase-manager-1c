namespace InfobaseManager1C.Wpf.Models;

public sealed record WebPublicationSourceItem(IbaseSection Section, string Origin)
{
    public string DisplayName => $"{Section.Name} · {Origin} · {ConnectionSummary}";

    private string ConnectionSummary => Section.ConnectType switch
    {
        IbaseConnectType.Server => $"{Section.Server} / {Section.Ref}",
        IbaseConnectType.File => Section.ConnectValue,
        _ => Section.ConnectValue
    };
}

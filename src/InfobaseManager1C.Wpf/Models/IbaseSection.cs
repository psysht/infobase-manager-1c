namespace InfobaseManager1C.Wpf.Models;

public sealed class IbaseSection
{
    public string Name { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public IbaseConnectType ConnectType { get; set; }
    public UserProfileComparisonStatus CurrentProfileStatus { get; set; }
    public string CurrentProfileConnection { get; set; } = string.Empty;
    public string CurrentProfileBaseName { get; set; } = string.Empty;

    public string ConnectTypeLabel => ConnectType switch
    {
        IbaseConnectType.Server => "Серверная",
        IbaseConnectType.File => "Файловая",
        IbaseConnectType.Web => "Web",
        _ => "Другая"
    };

    public string CurrentProfileStatusLabel => CurrentProfileStatus switch
    {
        UserProfileComparisonStatus.ExactMatch => "Уже есть",
        UserProfileComparisonStatus.Different => "Есть, но отличается",
        _ => "Нет"
    };

    public string ConnectValue { get; set; } = string.Empty;
    public string Server { get; set; } = string.Empty;
    public string Ref { get; set; } = string.Empty;
    public string BlockText => $"[{Name}]{Environment.NewLine}{Body}";
}

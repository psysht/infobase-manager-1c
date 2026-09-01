namespace InfobaseManager1C.Core.WebPublishing;

public enum OneCPlatformArchitecture
{
    X86,
    X64
}

public enum WebPublicationIssueSeverity
{
    Information,
    Warning,
    Error
}

public enum WebPublicationOperationKind
{
    Publish,
    Delete
}

public sealed record OneCPlatformInstallation(
    string Version,
    OneCPlatformArchitecture Architecture,
    string WebinstPath)
{
    public string DisplayName => $"{Version} · {(Architecture == OneCPlatformArchitecture.X86 ? "x86" : "x64")}";
}

public sealed record IisApplicationPoolInfo(
    string Name,
    OneCPlatformArchitecture Architecture,
    string State)
{
    public string DisplayName =>
        $"{Name} · {(Architecture == OneCPlatformArchitecture.X86 ? "x86" : "x64")} · {State}";
}

public sealed record IisSiteInfo(
    string Name,
    string Bindings,
    string State,
    string PhysicalPath = "");

public sealed record IisWebPublication(
    string Name,
    string IisApplication,
    string SiteName,
    string ApplicationPath,
    string Directory,
    string ConnectionString,
    string DescriptorPath,
    string HealthCheckUrl,
    string ApplicationPool,
    string CurrentPlatformVersion,
    OneCPlatformArchitecture CurrentArchitecture,
    string WsIsapiPath,
    bool IsExisting,
    bool ContainsForbiddenSecret);

public sealed record IisWebPublicationSnapshot(
    IReadOnlyList<IisWebPublication> Publications,
    IReadOnlyList<IisApplicationPoolInfo> ApplicationPools,
    IReadOnlyList<IisSiteInfo> Sites,
    IReadOnlyList<string> Warnings);

public sealed record WebPublicationIssue(
    WebPublicationIssueSeverity Severity,
    string Code,
    string Message);

public sealed record WebPublicationPlanItem(
    IisWebPublication Publication,
    OneCPlatformInstallation? TargetPlatform,
    IReadOnlyList<WebPublicationIssue> Issues)
{
    public bool CanApply => Issues.All(issue => issue.Severity != WebPublicationIssueSeverity.Error);
}

public sealed record WebPublicationPlan(
    OneCPlatformInstallation? TargetPlatform,
    IReadOnlyList<WebPublicationPlanItem> Items,
    IReadOnlyList<WebPublicationIssue> GlobalIssues)
{
    public bool CanApply =>
        Items.Count > 0 &&
        GlobalIssues.All(issue => issue.Severity != WebPublicationIssueSeverity.Error) &&
        Items.All(item => item.CanApply);
}

public sealed record WebPublicationExecutionRequest(
    int Version,
    IReadOnlyList<WebPublicationOperation> Operations,
    string BackupRoot,
    bool RecycleApplicationPools,
    int HealthTimeoutSeconds = 15,
    int HealthRetries = 3,
    int HealthRetryDelaySeconds = 5,
    IReadOnlyList<int>? AllowedHttpStatusCodes = null);

public sealed record WebPublicationOperation(
    WebPublicationOperationKind Kind,
    OneCPlatformInstallation? TargetPlatform,
    IisWebPublication Publication);

public sealed record WebPublicationItemResult(
    string Name,
    WebPublicationOperationKind OperationKind,
    bool Success,
    bool PublicationApplied,
    int? WebinstExitCode,
    int? HttpStatusCode,
    string Message,
    IReadOnlyList<string> MissingDescriptorParts);

public sealed record WebPublicationExecutionResult(
    bool Success,
    string BackupDirectory,
    string IisBackupName,
    IReadOnlyList<WebPublicationItemResult> Items,
    string? FatalError = null);

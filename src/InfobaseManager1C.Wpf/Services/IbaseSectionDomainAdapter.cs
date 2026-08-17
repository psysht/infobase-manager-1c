using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

internal static class IbaseSectionDomainAdapter
{
    private static readonly InfobaseMergeService MergeService = new();

    public static bool AreEquivalent(IbaseSection left, IbaseSection right) =>
        InfobaseIdentityComparer.AreEquivalent(ToIdentity(left), ToIdentity(right));

    public static bool IsSameLogicalBase(IbaseSection left, IbaseSection right) =>
        InfobaseIdentityComparer.IsSameLogicalBase(ToIdentity(left), ToIdentity(right));

    public static bool AreExactlySame(IbaseSection left, IbaseSection right) =>
        string.Equals(left.Name.Trim(), right.Name.Trim(), StringComparison.CurrentCultureIgnoreCase) &&
        string.Equals(left.Body.Trim(), right.Body.Trim(), StringComparison.OrdinalIgnoreCase);

    public static InfobaseIdentity ToIdentity(IbaseSection section) => new(
        ToCoreKind(section.ConnectType),
        section.ConnectValue,
        section.Server,
        section.Ref,
        section.Body);

    public static InfobaseSectionData ToCoreSection(IbaseSection section) => new(
        section.Name,
        section.Body,
        ToCoreKind(section.ConnectType),
        section.ConnectValue,
        section.Server,
        section.Ref);

    public static IbaseSection FromCoreSection(InfobaseSectionData section) => new()
    {
        Name = section.Name,
        Body = section.Body,
        ConnectType = FromCoreKind(section.Kind),
        ConnectValue = section.ConnectionValue,
        Server = section.Server,
        Ref = section.Reference
    };

    public static InfobaseConnectionKind ToCoreKind(IbaseConnectType kind) => kind switch
    {
        IbaseConnectType.Server => InfobaseConnectionKind.Server,
        IbaseConnectType.File => InfobaseConnectionKind.File,
        IbaseConnectType.Web => InfobaseConnectionKind.Web,
        _ => InfobaseConnectionKind.Other
    };

    public static IbaseSection Merge(
        IbaseSection existing,
        IbaseSection template,
        SyncUpdateOptions options) =>
        FromCoreSection(MergeService.Merge(
            ToCoreSection(existing),
            ToCoreSection(template),
            new InfobaseUpdateOptions(
                options.UpdateName,
                options.UpdateRef,
                options.UpdateConnection,
                options.UpdateAdditionalLines)));

    public static IbaseSection Clone(IbaseSection source) => new()
    {
        Name = source.Name,
        Body = source.Body,
        ConnectType = source.ConnectType,
        ConnectValue = source.ConnectValue,
        Server = source.Server,
        Ref = source.Ref
    };

    private static IbaseConnectType FromCoreKind(InfobaseConnectionKind kind) => kind switch
    {
        InfobaseConnectionKind.Server => IbaseConnectType.Server,
        InfobaseConnectionKind.File => IbaseConnectType.File,
        InfobaseConnectionKind.Web => IbaseConnectType.Web,
        _ => IbaseConnectType.Other
    };
}

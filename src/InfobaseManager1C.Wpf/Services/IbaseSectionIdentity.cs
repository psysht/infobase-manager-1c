using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

internal static class IbaseSectionIdentity
{
    private static readonly InfobaseMergeService MergeService = new();

    public static bool AreEquivalent(IbaseSection left, IbaseSection right) =>
        InfobaseIdentityComparer.AreEquivalent(ToIdentity(left), ToIdentity(right));

    public static bool IsSameLogicalBase(IbaseSection left, IbaseSection right) =>
        InfobaseIdentityComparer.IsSameLogicalBase(ToIdentity(left), ToIdentity(right));

    public static InfobaseIdentity ToIdentity(IbaseSection section) => new(
        section.ConnectType switch
        {
            IbaseConnectType.Server => InfobaseConnectionKind.Server,
            IbaseConnectType.File => InfobaseConnectionKind.File,
            IbaseConnectType.Web => InfobaseConnectionKind.Web,
            _ => InfobaseConnectionKind.Other
        },
        section.ConnectValue,
        section.Server,
        section.Ref,
        section.Body);

    public static IbaseSection Merge(IbaseSection existing, IbaseSection template, SyncUpdateOptions options)
    {
        return FromData(MergeService.Merge(
            ToData(existing),
            ToData(template),
            new InfobaseUpdateOptions(
                options.UpdateName,
                options.UpdateRef,
                options.UpdateConnection,
                options.UpdateAdditionalLines)));
    }

    private static InfobaseSectionData ToData(IbaseSection section) => new(
        section.Name,
        section.Body,
        ToKind(section.ConnectType),
        section.ConnectValue,
        section.Server,
        section.Ref);

    private static IbaseSection FromData(InfobaseSectionData section) => new()
    {
        Name = section.Name,
        Body = section.Body,
        ConnectType = section.Kind switch
        {
            InfobaseConnectionKind.Server => IbaseConnectType.Server,
            InfobaseConnectionKind.File => IbaseConnectType.File,
            InfobaseConnectionKind.Web => IbaseConnectType.Web,
            _ => IbaseConnectType.Other
        },
        ConnectValue = section.ConnectionValue,
        Server = section.Server,
        Ref = section.Reference
    };

    private static InfobaseConnectionKind ToKind(IbaseConnectType kind) => kind switch
    {
        IbaseConnectType.Server => InfobaseConnectionKind.Server,
        IbaseConnectType.File => InfobaseConnectionKind.File,
        IbaseConnectType.Web => InfobaseConnectionKind.Web,
        _ => InfobaseConnectionKind.Other
    };
}

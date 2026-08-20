using System.IO;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

public sealed partial class IbaseMutationService
{
    public OperationPreviewDetails PreviewAddBasesDetailsForSelectedProfiles(
        IEnumerable<IbaseSection> sections,
        SyncUpdateOptions options,
        IEnumerable<WindowsProfileItem> profiles)
    {
        return PreviewAddBasesDetails(
            sections.ToList(),
            options,
            profiles.Select(profile => new DirectoryInfo(profile.ProfilePath)));
    }
}

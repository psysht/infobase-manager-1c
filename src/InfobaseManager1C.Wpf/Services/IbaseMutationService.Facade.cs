using System.IO;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

public sealed partial class IbaseMutationService
{
    public OperationPreviewDetails PreviewAddBasesDetailsForSelectedProfiles(
        IEnumerable<IbaseSection> sections,
        SyncUpdateOptions options,
        IEnumerable<WindowsProfileItem> profiles,
        IReadOnlyDictionary<string, ProfileIbasesReadOperationResult>? reads = null)
    {
        return PreviewAddBasesDetails(
            sections.ToList(),
            options,
            profiles, reads);
    }
}

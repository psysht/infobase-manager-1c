using System.Collections.ObjectModel;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Maintenance;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;

namespace InfobaseManager1C.Wpf;

public partial class MainWindow
{
    private async Task<IReadOnlyList<ProfileIbasesMutationOperationResult>> ApplyMassRequestsAsync(
        IReadOnlyList<ProfileIbasesMutationRequest> requests, bool requiresElevation, CancellationToken cancellationToken)
    {
        var results = await _profileMutationCoordinator.ApplyAsync(requests, requiresElevation, cancellationToken);
        if (requiresElevation || ProcessElevationService.IsElevated()) return results;
        var denied = results.Where(result => result.Error == ProfileIbasesMutationError.AccessDenied)
            .Select(result => result.ProfilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (denied.Count == 0) return results;
        try
        {
            var retried = await _profileMutationCoordinator.ApplyAsync(
                requests.Where(request => denied.Contains(request.ProfilePath)).ToList(), true, cancellationToken);
            var replacements = retried.ToDictionary(result => result.ProfilePath, StringComparer.OrdinalIgnoreCase);
            return results.Select(result => replacements.GetValueOrDefault(result.ProfilePath, result)).ToList();
        }
        catch (OperationCanceledException)
        {
            // Preserve successes if the user cancels elevation for the remaining profiles.
            return results;
        }
    }

    private Func<SyncUpdateOptions, bool, CancellationToken, Task<OperationPreviewDetails>> CreateMassPreviewReader(
        IReadOnlyList<IbaseSection> sections, IReadOnlyList<WindowsProfileItem> profiles, bool delete = false)
    {
        var reads = new Dictionary<string, ProfileIbasesReadOperationResult>(StringComparer.OrdinalIgnoreCase);
        var elevatedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return async (options, elevate, cancellationToken) =>
        {
            var paths = elevate
                ? reads.Values.Where(read => read.Error == ProfileIbasesMutationError.AccessDenied).Select(read => read.ProfilePath).ToList()
                : profiles.Select(profile => profile.ProfilePath).ToList();
            var results = paths.Count == 0 ? [] : elevate
                ? await Task.Run(() => _profileMutationCoordinator.ReadAsync(paths, cancellationToken), cancellationToken)
                : await _profileMutationCoordinator.ReadWithCurrentPermissionsAsync(paths, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (!elevate) elevatedPaths.Clear();
            foreach (var read in results)
            {
                reads[read.ProfilePath] = read;
                if (elevate && read.Error == ProfileIbasesMutationError.None) elevatedPaths.Add(read.ProfilePath);
            }
            var preview = _previewMutationService.PreviewAddBasesDetailsForSelectedProfiles(sections, options, profiles, reads);
            var rows = preview.Rows.Select(row => new PreviewDiffRow
            {
                Target = row.Target,
                ProfilePath = row.ProfilePath,
                ItemName = row.ItemName,
                BeforeValue = row.BeforeValue,
                AfterValue = delete ? "Удалить запись" : row.AfterValue,
                Status = delete && row.ExistingSection is not null ? "Будет удалена" : row.Status,
                CanSelect = row.ExistingSection is not null || (!delete && row.CanSelect),
                IsSelected = row.ExistingSection is not null || (!delete && row.IsSelected),
                SourceSection = row.SourceSection,
                ExistingSection = row.ExistingSection,
                ExpectedContentHash = row.ExpectedContentHash,
                RequiresElevation = elevatedPaths.Contains(row.ProfilePath)
            }).Where(row => !delete || row.ExistingSection is not null).ToList();
            var denied = reads.Values.Count(read => read.Error == ProfileIbasesMutationError.AccessDenied);
            var failed = reads.Values.Count(read => read.Error != ProfileIbasesMutationError.None && read.Error != ProfileIbasesMutationError.AccessDenied);
            return new OperationPreviewDetails
            {
                Rows = new ObservableCollection<PreviewDiffRow>(rows),
                ShowCreateMissingFiles = preview.ShowCreateMissingFiles,
                ReadSummary = $"Прочитано: {reads.Values.Count(read => read.Error == ProfileIbasesMutationError.None)} · Нет доступа: {denied} · Ошибок: {failed}",
                HasInaccessibleProfiles = denied > 0
            };
        };
    }
}

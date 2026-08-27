using InfobaseManager1C.Core.Maintenance;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;

namespace InfobaseManager1C.Wpf;

public partial class MainWindow
{
    private async Task<ProfileIbasesMutationResult> ApplyProfileMutationAsync(
        ProfileIbasesMutationRequest request,
        CancellationToken cancellationToken = default)
    {
        var requiresElevation = _viewModel.SelectedUserProfile is { } profile &&
                                string.Equals(profile.ProfilePath, request.ProfilePath, StringComparison.OrdinalIgnoreCase) &&
                                profile.RequiresElevationForIbases;
        var results = await _profileMutationCoordinator.ApplyAsync(
            [request],
            requiresElevation,
            cancellationToken);
        var operation = results.Single();
        if (operation.Error == ProfileIbasesMutationError.AccessDenied &&
            !requiresElevation &&
            !ProcessElevationService.IsElevated())
        {
            requiresElevation = true;
            operation = (await _profileMutationCoordinator.ApplyAsync(
                [request],
                requiresElevation: true,
                cancellationToken)).Single();
        }
        if (operation.Error != ProfileIbasesMutationError.None || operation.Result is null)
        {
            throw new InvalidOperationException(operation.Error switch
            {
                ProfileIbasesMutationError.AccessDenied =>
                    "Нет доступа к списку баз пользователя даже с доступными правами. ACL не изменялись.",
                ProfileIbasesMutationError.FileChanged =>
                    "Файл ibases.v8i изменился во время операции. Обновите список и повторите действие.",
                ProfileIbasesMutationError.InvalidRequest =>
                    "Операция неприменима к текущему содержимому ibases.v8i. Обновите список и повторите действие.",
                _ => "Не удалось изменить список баз пользователя."
            });
        }

        if (_viewModel.SelectedUserProfile is not null && string.Equals(
                _viewModel.SelectedUserProfile.ProfilePath,
                request.ProfilePath,
                StringComparison.OrdinalIgnoreCase))
        {
            _viewModel.ApplySelectedUserProfileSnapshot(
                exists: true,
                operation.Result.ContentHash,
                operation.Result.Sections,
                requiresElevation);
        }
        else
        {
            _viewModel.ReloadUserProfiles();
        }

        InitializeCollectionViews();
        SetAddSourceMode(_addSourceMode);
        RefreshAllViews();
        return operation.Result;
    }

    private void AppendProfileAudit(
        string operation,
        string profileName,
        IReadOnlyList<OperationAuditDetail> details,
        bool createBackup)
    {
        _auditLogService.TryAppend(new OperationAuditEntry(
            DateTimeOffset.Now,
            operation,
            [profileName],
            details.Count,
            details.Count,
            Errors: 0,
            CreateBackup: createBackup,
            Details: details));
    }

    private static string FormatSectionForAudit(IbaseSection section) =>
        $"Имя: {section.Name}; тип: {section.ConnectTypeLabel}; подключение: {BuildConnectionPreview(section)}";
}

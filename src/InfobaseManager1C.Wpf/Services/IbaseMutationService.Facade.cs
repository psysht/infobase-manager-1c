using System.IO;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

public sealed partial class IbaseMutationService
{
    public OperationResult ChangeServerForCurrentProfile(string targetRef, string newServer, string appDirectory)
    {
        return ChangeServerForProfiles(
            targetRef,
            newServer,
            new[] { _profileService.GetCurrentProfile() },
            "Текущий пользователь Windows",
            "wpf_change_server_current_profile_log",
            appDirectory);
    }

    public OperationResult ChangeServerForAllProfiles(string targetRef, string newServer, string appDirectory)
    {
        return ChangeServerForProfiles(
            targetRef,
            newServer,
            _profileService.GetAllProfiles(),
            "Все пользователи Windows",
            "wpf_change_server_all_profiles_log",
            appDirectory);
    }

    public OperationResult AddBasesToCurrentProfile(IEnumerable<IbaseSection> sections, SyncUpdateOptions options, string appDirectory)
    {
        return AddBasesToProfiles(
            sections.ToList(),
            options,
            new[] { _profileService.GetCurrentProfile() },
            "Текущий пользователь Windows",
            "wpf_add_bases_current_profile_log",
            appDirectory);
    }

    public OperationResult AddBasesToAllProfiles(IEnumerable<IbaseSection> sections, SyncUpdateOptions options, string appDirectory)
    {
        return AddBasesToProfiles(
            sections.ToList(),
            options,
            _profileService.GetAllProfiles(),
            "Все пользователи Windows",
            "wpf_add_bases_all_profiles_log",
            appDirectory);
    }

    public OperationPreviewResult PreviewChangeServerForCurrentProfile(string targetRef, string newServer)
    {
        return PreviewChangeServerForProfiles(targetRef, newServer, new[] { _profileService.GetCurrentProfile() });
    }

    public OperationPreviewResult PreviewChangeServerForAllProfiles(string targetRef, string newServer)
    {
        return PreviewChangeServerForProfiles(targetRef, newServer, _profileService.GetAllProfiles());
    }

    public OperationPreviewResult PreviewAddBasesToCurrentProfile(IEnumerable<IbaseSection> sections, SyncUpdateOptions options)
    {
        return PreviewAddBasesToProfiles(sections.ToList(), options, new[] { _profileService.GetCurrentProfile() });
    }

    public OperationPreviewResult PreviewAddBasesToAllProfiles(IEnumerable<IbaseSection> sections, SyncUpdateOptions options)
    {
        return PreviewAddBasesToProfiles(sections.ToList(), options, _profileService.GetAllProfiles());
    }

    public OperationPreviewDetails PreviewChangeServerDetailsForCurrentProfile(string targetRef, string newServer)
    {
        return PreviewChangeServerDetails(targetRef, newServer, new[] { _profileService.GetCurrentProfile() });
    }

    public OperationPreviewDetails PreviewChangeServerDetailsForAllProfiles(string targetRef, string newServer)
    {
        return PreviewChangeServerDetails(targetRef, newServer, _profileService.GetAllProfiles());
    }

    public OperationPreviewDetails PreviewAddBasesDetailsForCurrentProfile(IEnumerable<IbaseSection> sections, SyncUpdateOptions options)
    {
        return PreviewAddBasesDetails(sections.ToList(), options, new[] { _profileService.GetCurrentProfile() });
    }

    public OperationPreviewDetails PreviewAddBasesDetailsForAllProfiles(IEnumerable<IbaseSection> sections, SyncUpdateOptions options)
    {
        return PreviewAddBasesDetails(sections.ToList(), options, _profileService.GetAllProfiles());
    }

    public OperationPreviewResult PreviewAddBasesToSelectedProfiles(
        IEnumerable<IbaseSection> sections,
        SyncUpdateOptions options,
        IEnumerable<WindowsProfileItem> profiles)
    {
        return PreviewAddBasesToProfiles(
            sections.ToList(),
            options,
            profiles.Select(profile => new DirectoryInfo(profile.ProfilePath)));
    }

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

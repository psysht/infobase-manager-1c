using System.IO;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Files;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;

namespace InfobaseManager1C.Wpf.ViewModels;

public sealed partial class MainWindowViewModel
{
    private static readonly InfobaseCollectionMutationService CollectionMutations = new();

    public void ReloadUserProfiles()
    {
        var previousPath = SelectedUserProfile?.ProfilePath;
        var currentProfilePath = _profileService.GetCurrentProfile().FullName;
        var profiles = _profileService
            .GetAllProfiles()
            .Select(profile =>
            {
                var ibasesPath = _profileService.GetIbasesPath(profile);
                var hasFile = File.Exists(ibasesPath);
                return new WindowsProfileItem
                {
                    Name = profile.Name,
                    ProfilePath = profile.FullName,
                    IbasesPath = ibasesPath,
                    HasIbasesFile = hasFile,
                    IsIbasesStatusVerified = string.Equals(
                        profile.FullName,
                        currentProfilePath,
                        StringComparison.OrdinalIgnoreCase)
                };
            })
            .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        ReplaceCollection(UserProfiles, profiles);

        SelectedUserProfile = UserProfiles.FirstOrDefault(item =>
                                  string.Equals(item.ProfilePath, previousPath, StringComparison.OrdinalIgnoreCase)) ??
                              UserProfiles.FirstOrDefault(item =>
                                  string.Equals(item.ProfilePath, currentProfilePath, StringComparison.OrdinalIgnoreCase)) ??
                              UserProfiles.FirstOrDefault();
    }

    public void OpenSelectedUserProfileFile()
    {
        if (SelectedUserProfile is null)
        {
            throw new InvalidOperationException("Выберите пользователя Windows.");
        }

        _shellService.OpenInNotepad(SelectedUserProfile.IbasesPath);
    }

    public string CreateSelectedUserIbasesFile()
    {
        if (SelectedUserProfile is null)
        {
            throw new InvalidOperationException("Выберите пользователя Windows.");
        }

        if (File.Exists(SelectedUserProfile.IbasesPath))
        {
            throw new InvalidOperationException("У выбранного пользователя уже есть файл ibases.v8i.");
        }

        var createdPath = SelectedUserProfile.IbasesPath;
        _parserService.SaveSections(Array.Empty<IbaseSection>(), createdPath, createBackup: false);
        ReloadUserProfiles();
        StatusText = $"Создан пустой файл ibases.v8i для пользователя Windows: {SelectedUserProfile?.Name}.";
        return createdPath;
    }

    public string DeleteBasesFromSelectedUserProfile(IReadOnlyList<IbaseSection> sections, bool createBackup = true)
    {
        if (SelectedUserProfile is null)
        {
            throw new InvalidOperationException("Выберите пользователя Windows.");
        }

        if (!SelectedUserProfile.HasIbasesFile || !File.Exists(SelectedUserProfile.IbasesPath))
        {
            throw new InvalidOperationException("У выбранного пользователя не найден файл ibases.v8i.");
        }

        if (sections.Count == 0)
        {
            throw new InvalidOperationException("Выберите хотя бы одну базу для удаления.");
        }

        var currentSections = _parserService.ParseAllSections(SelectedUserProfile.IbasesPath).ToList();
        var removedCount = 0;

        foreach (var selectedSection in sections)
        {
            var index = currentSections.FindIndex(item =>
                string.Equals(item.Name.Trim(), selectedSection.Name.Trim(), StringComparison.CurrentCultureIgnoreCase) &&
                string.Equals(item.Body.Trim(), selectedSection.Body.Trim(), StringComparison.OrdinalIgnoreCase));

            if (index >= 0)
            {
                currentSections.RemoveAt(index);
                removedCount++;
            }
        }

        if (removedCount == 0)
        {
            throw new InvalidOperationException("Не удалось найти выбранные записи в файле пользователя.");
        }

        _parserService.SaveSections(currentSections, SelectedUserProfile.IbasesPath, createBackup);
        ReloadUserProfiles();
        StatusText = $"Удалено баз у пользователя Windows: {removedCount}.";
        return createBackup ? FindLatestBackup(SelectedUserProfile.IbasesPath) : string.Empty;
    }

    public string SaveUserProfileSection(IbaseSection? originalSection, IbaseSection updatedSection, bool createBackup = true)
    {
        if (SelectedUserProfile is null)
        {
            throw new InvalidOperationException("Выберите пользователя Windows.");
        }

        if (!SelectedUserProfile.HasIbasesFile || !File.Exists(SelectedUserProfile.IbasesPath))
        {
            throw new InvalidOperationException("У выбранного пользователя не найден файл ibases.v8i.");
        }

        var currentSections = _parserService.ParseAllSections(SelectedUserProfile.IbasesPath).ToList();
        var replacementIndex = originalSection is null
            ? -1
            : currentSections.FindIndex(item =>
                string.Equals(item.Name.Trim(), originalSection.Name.Trim(), StringComparison.CurrentCultureIgnoreCase) &&
                string.Equals(item.Body.Trim(), originalSection.Body.Trim(), StringComparison.OrdinalIgnoreCase));

        var currentReplacingSection = replacementIndex >= 0 ? currentSections[replacementIndex] : null;
        var conflict = currentSections.FirstOrDefault(item =>
            !ReferenceEquals(item, currentReplacingSection) &&
            IbaseSectionDomainAdapter.IsSameLogicalBase(item, updatedSection));

        if (conflict is not null)
        {
            throw new InvalidOperationException($"У пользователя уже есть база с таким же идентификатором: {conflict.Name}");
        }

        if (replacementIndex >= 0)
        {
            currentSections[replacementIndex] = updatedSection;
        }
        else
        {
            currentSections.Add(updatedSection);
        }

        _parserService.SaveSections(currentSections, SelectedUserProfile.IbasesPath, createBackup);
        ReloadUserProfiles();
        StatusText = replacementIndex >= 0
            ? $"База пользователя Windows сохранена: {updatedSection.Name}."
            : $"База пользователя Windows добавлена: {updatedSection.Name}.";
        return createBackup ? FindLatestBackup(SelectedUserProfile.IbasesPath) : string.Empty;
    }

    public UserProfileApplyResult AddTemplateSectionsToSelectedUserProfile(
        IReadOnlyList<IbaseSection> sections,
        bool createBackup = true)
    {
        if (SelectedUserProfile is null)
        {
            throw new InvalidOperationException("Выберите пользователя Windows.");
        }

        if (!SelectedUserProfile.HasIbasesFile || !File.Exists(SelectedUserProfile.IbasesPath))
        {
            throw new InvalidOperationException("У выбранного пользователя не найден файл ibases.v8i.");
        }

        if (sections.Count == 0)
        {
            throw new InvalidOperationException("Выберите хотя бы одну базу из эталона.");
        }

        var currentSections = _parserService.ParseAllSections(SelectedUserProfile.IbasesPath).ToList();
        var added = 0;
        var updated = 0;
        var unchanged = 0;
        var options = new SyncUpdateOptions
        {
            UpdateName = true,
            UpdateRef = false,
            UpdateConnection = true,
            UpdateAdditionalLines = true
        };

        foreach (var section in sections)
        {
            var matchIndex = currentSections.FindIndex(item =>
                IbaseSectionDomainAdapter.IsSameLogicalBase(item, section));
            if (matchIndex < 0)
            {
                currentSections.Add(IbaseSectionDomainAdapter.Clone(section));
                added++;
                continue;
            }

            var merged = IbaseSectionDomainAdapter.Merge(currentSections[matchIndex], section, options);
            if (IbaseSectionDomainAdapter.AreExactlySame(currentSections[matchIndex], merged))
            {
                unchanged++;
                continue;
            }

            currentSections[matchIndex] = merged;
            updated++;
        }

        _parserService.SaveSections(currentSections, SelectedUserProfile.IbasesPath, createBackup);
        ReloadUserProfiles();
        StatusText = $"Добавление из эталона завершено. Добавлено: {added}, обновлено: {updated}.";
        return new UserProfileApplyResult
        {
            Added = added,
            Updated = updated,
            Unchanged = unchanged,
            BackupPath = createBackup ? FindLatestBackup(SelectedUserProfile.IbasesPath) : string.Empty
        };
    }

    public MultiProfileDeleteResult DeleteBasesFromProfiles(
        IReadOnlyList<WindowsProfileItem> profiles,
        IReadOnlyList<IbaseSection> sections,
        bool createBackup = true,
        IReadOnlyDictionary<string, IbasesFileSnapshot>? expectedSnapshots = null,
        bool reloadProfiles = true,
        CancellationToken cancellationToken = default)
    {
        if (profiles.Count == 0)
        {
            throw new InvalidOperationException("Выберите хотя бы одного пользователя Windows.");
        }

        if (sections.Count == 0)
        {
            throw new InvalidOperationException("Выберите хотя бы одну базу из источника.");
        }

        var distinctProfiles = profiles
            .GroupBy(item => item.ProfilePath, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();

        var result = new MultiProfileDeleteResult
        {
            ProfilesChecked = distinctProfiles.Count
        };

        foreach (var profile in distinctProfiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                if (!profile.HasIbasesFile || !File.Exists(profile.IbasesPath))
                {
                    result.ProfilesWithoutFile++;
                    result.ProfileStatuses[profile.ProfilePath] = "Пропущен: нет файла";
                    continue;
                }

                IbasesFileSnapshot? expectedSnapshot = null;
                expectedSnapshots?.TryGetValue(profile.ProfilePath, out expectedSnapshot);
                var currentSections = _parserService.ParseAllSections(profile.IbasesPath, expectedSnapshot).ToList();
                var removalIndexes = CollectionMutations.FindRemovalIndexes(
                    currentSections.Select(IbaseSectionDomainAdapter.ToIdentity).ToList(),
                    sections.Select(IbaseSectionDomainAdapter.ToIdentity).ToList());
                for (var index = removalIndexes.Count - 1; index >= 0; index--)
                {
                    currentSections.RemoveAt(removalIndexes[index]);
                }

                var removedHere = removalIndexes.Count;

                if (removedHere == 0)
                {
                    result.ProfilesUnchanged++;
                    result.ProfileStatuses[profile.ProfilePath] = "Без изменений";
                    continue;
                }

                _parserService.SaveSections(currentSections, profile.IbasesPath, createBackup);
                result.ProfilesChanged++;
                result.BasesRemoved += removedHere;
                result.ProfileStatuses[profile.ProfilePath] = $"Удалено баз: {removedHere}";

                var backupPath = createBackup ? FindLatestBackup(profile.IbasesPath) : string.Empty;
                if (!string.IsNullOrWhiteSpace(backupPath))
                {
                    result.BackupPaths.Add(backupPath);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                result.Errors++;
                result.ProfileStatuses[profile.ProfilePath] = $"Ошибка: {ex.Message}";
            }
        }

        if (reloadProfiles)
        {
            ReloadUserProfiles();
            StatusText = $"Удаление баз завершено. Изменено пользователей: {result.ProfilesChanged}.";
        }
        return result;
    }

    public IbasesFileSnapshot CaptureIbasesSnapshot(string path)
    {
        return _parserService.CaptureSnapshot(path);
    }

    public void ApplySelectedUserProfileSnapshot(
        bool exists,
        string contentHash,
        IReadOnlyList<InfobaseSectionData> sections,
        bool requiresElevation = false)
    {
        if (SelectedUserProfile is null)
        {
            throw new InvalidOperationException("Пользователь Windows не выбран.");
        }

        SelectedUserProfile.HasIbasesFile = exists;
        SelectedUserProfile.IsIbasesStatusVerified = true;
        SelectedUserProfile.RequiresElevationForIbases = requiresElevation;
        _selectedUserProfileContentHash = exists ? contentHash : string.Empty;
        ReplaceCollection(
            UserProfileSections,
            sections.Select(IbaseSectionDomainAdapter.FromCoreSection));
        RaisePropertyChanged(nameof(SelectedUserProfileFileStatus));
    }

    public void ApplySelectedUserProfileAccessDenied()
    {
        if (SelectedUserProfile is null)
        {
            return;
        }

        SelectedUserProfile.IsIbasesStatusVerified = false;
        SelectedUserProfile.RequiresElevationForIbases = true;
        _selectedUserProfileContentHash = null;
        ReplaceCollection(UserProfileSections, Array.Empty<IbaseSection>());
        RaisePropertyChanged(nameof(SelectedUserProfileFileStatus));
    }

    private void LoadSelectedUserProfileSections()
    {
        if (SelectedUserProfile is null)
        {
            _selectedUserProfileContentHash = null;
            ReplaceCollection(UserProfileSections, Array.Empty<IbaseSection>());
            return;
        }

        if (!SelectedUserProfile.IsIbasesStatusVerified)
        {
            _selectedUserProfileContentHash = null;
            ReplaceCollection(UserProfileSections, Array.Empty<IbaseSection>());
            return;
        }

        if (!SelectedUserProfile.HasIbasesFile || !File.Exists(SelectedUserProfile.IbasesPath))
        {
            _selectedUserProfileContentHash = string.Empty;
            ReplaceCollection(UserProfileSections, Array.Empty<IbaseSection>());
            return;
        }

        ReplaceCollection(UserProfileSections, _parserService.ParseAllSections(SelectedUserProfile.IbasesPath));
        _selectedUserProfileContentHash = _parserService.GetLastSnapshot(SelectedUserProfile.IbasesPath).ContentHash;
    }

    private static string FindLatestBackup(string path)
    {
        var directory = Path.GetDirectoryName(path) ?? AppContext.BaseDirectory;
        var fileName = Path.GetFileName(path);
        return Directory.EnumerateFiles(directory, $"{fileName}.*.bak")
            .OrderByDescending(item => item, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault() ?? string.Empty;
    }
}

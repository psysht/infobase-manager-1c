using System.IO;
using System.Windows;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Maintenance;
using System.Windows.Controls;
using System.Windows.Data;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class MainWindow
{
    private void UserProfileBasesSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _userProfileBasesView?.Refresh();
        UpdateVisibleCounts();
        UpdateUserProfileBasesSummary();
    }

    private async void UserProfilePicker_SelectionChanged(object sender, EventArgs e)
    {
        var readVersion = ++_userProfileReadVersion;
        _viewModel.SelectedUserProfile = UserProfilePicker.SelectedProfile;
        var selectedProfile = _viewModel.SelectedUserProfile;
        _userProfileBasesView = CollectionViewSource.GetDefaultView(_viewModel.UserProfileSections);
        if (_userProfileBasesView is not null)
        {
            _userProfileBasesView.Filter = FilterUserProfileBases;
        }

        UserProfileBasesGrid.UnselectAll();
        if (_addSourceMode == AddSourceMode.ActiveProfile)
        {
            SetAddSourceMode(_addSourceMode);
        }

        RefreshAllViews();

        if (selectedProfile is null || selectedProfile.IsIbasesStatusVerified)
        {
            return;
        }

        try
        {
            var operation = (await _profileMutationCoordinator.ReadWithCurrentPermissionsAsync(
                [selectedProfile.ProfilePath])).Single();
            if (readVersion != _userProfileReadVersion || !ReferenceEquals(
                    selectedProfile,
                    _viewModel.SelectedUserProfile))
            {
                return;
            }

            if (operation.Error == ProfileIbasesMutationError.AccessDenied)
            {
                _viewModel.ApplySelectedUserProfileAccessDenied();
            }
            else if (operation.Error == ProfileIbasesMutationError.None && operation.Result is not null)
            {
                _viewModel.ApplySelectedUserProfileSnapshot(
                    operation.Result.Exists,
                    operation.Result.ContentHash,
                    operation.Result.Sections);
            }
            else
            {
                _viewModel.SetStatus("Не удалось проверить список баз выбранного пользователя.");
            }

            InitializeCollectionViews();
            SetAddSourceMode(_addSourceMode);
            RefreshAllViews();
        }
        catch (Exception ex)
        {
            if (readVersion == _userProfileReadVersion)
            {
                _viewModel.SetStatus($"Не удалось проверить список баз: {ex.Message}");
            }
        }
    }

    private void ReloadUsersButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _viewModel.ReloadUserProfiles();
            InitializeCollectionViews();
            RefreshAllViews();
            _viewModel.SetStatus("Список пользователей Windows обновлён.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Пользователи Windows", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void ReadUserIbasesWithUacButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var profile = _viewModel.SelectedUserProfile ??
                          throw new InvalidOperationException("Выберите пользователя Windows.");
            IsEnabled = false;
            var operation = (await _profileMutationCoordinator.ReadAsync([profile.ProfilePath])).Single();
            if (operation.Error != ProfileIbasesMutationError.None || operation.Result is null)
            {
                throw new InvalidOperationException(operation.Error switch
                {
                    ProfileIbasesMutationError.AccessDenied =>
                        "Нет доступа к ibases.v8i даже после повышения. ACL не изменялись.",
                    ProfileIbasesMutationError.InvalidRequest => "Путь профиля не прошёл проверку безопасности.",
                    _ => "Не удалось прочитать ibases.v8i выбранного пользователя."
                });
            }

            _viewModel.ApplySelectedUserProfileSnapshot(
                operation.Result.Exists,
                operation.Result.ContentHash,
                operation.Result.Sections,
                requiresElevation: true);
            InitializeCollectionViews();
            SetAddSourceMode(_addSourceMode);
            RefreshAllViews();
            _viewModel.SetStatus(operation.Result.Exists
                ? $"Список баз пользователя '{profile.Name}' прочитан."
                : $"У пользователя '{profile.Name}' файл ibases.v8i не найден.");
        }
        catch (OperationCanceledException)
        {
            MessageBox.Show(this, "Чтение отменено: запрос прав администратора не подтверждён.", "Чтение ibases.v8i", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Чтение ibases.v8i", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private async void AddTemplateToSelectedUserButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_viewModel.SelectedUserProfile is null)
            {
                throw new InvalidOperationException("Выберите пользователя Windows.");
            }

            var picker = new TemplatePickerWindow(_viewModel)
            {
                Owner = this
            };

            if (picker.ShowDialog() != true)
            {
                return;
            }

            var confirmation = new OperationConfirmationWindow(
                "Добавление из эталона",
                $"Добавить или обновить выбранные базы у пользователя Windows '{_viewModel.SelectedUserProfile.Name}'?{Environment.NewLine}{Environment.NewLine}Выбрано баз: {picker.SelectedSections.Count}.",
                "Применить")
            {
                Owner = this
            };

            if (confirmation.ShowDialog() != true)
            {
                return;
            }

            var result = await ApplyProfileMutationAsync(new ProfileIbasesMutationRequest(
                _viewModel.SelectedUserProfile.ProfilePath,
                ProfileIbasesMutationKind.Merge,
                picker.SelectedSections.Select(IbaseSectionDomainAdapter.ToCoreSection).ToList(),
                UpdateOptions: new InfobaseUpdateOptions(true, false, true, true),
                CreateBackup: confirmation.CreateBackup,
                ExpectedContentHash: _viewModel.SelectedUserProfileContentHash));

            var profileName = _viewModel.SelectedUserProfile.Name;
            var resultText = $"Добавлено: {result.Added}; обновлено: {result.Updated}; без изменений: {result.Unchanged}";
            AppendProfileAudit(
                "Добавление баз пользователю из эталона",
                profileName,
                picker.SelectedSections.Select(section => new OperationAuditDetail(
                    profileName,
                    section.Name,
                    "Текущее значение проверено при выполнении",
                    FormatSectionForAudit(section),
                    resultText)).ToList(),
                confirmation.CreateBackup);

            var backupMessage = confirmation.CreateBackup
                ? $"{Environment.NewLine}{Environment.NewLine}Резервная копия:{Environment.NewLine}{result.BackupPath}"
                : $"{Environment.NewLine}{Environment.NewLine}Резервная копия не создавалась.";

            MessageBox.Show(
                this,
                $"Добавлено: {result.Added}{Environment.NewLine}" +
                $"Обновлено: {result.Updated}{Environment.NewLine}" +
                $"Без изменений: {result.Unchanged}" +
                backupMessage,
                "Добавление из эталона",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Добавление из эталона", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void UserProfileBasesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateVisibleCounts();
        UpdateUserProfileBasesSummary();
    }

    private void SelectAllUserBasesButton_Click(object sender, RoutedEventArgs e)
    {
        UserProfileBasesGrid.SelectAll();
    }

    private void ClearUserBasesSelectionButton_Click(object sender, RoutedEventArgs e)
    {
        UserProfileBasesGrid.UnselectAll();
    }

    private void UserProfileBasesGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (UserProfileBasesGrid.SelectedItem is IbaseSection)
        {
            OpenUserProfileEditButton_Click(sender, new RoutedEventArgs());
        }
    }

    private void OpenSelectedUserProfileFileButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _viewModel.OpenSelectedUserProfileFile();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Файл пользователя", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void OpenUserBackupsButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var profile = _viewModel.SelectedUserProfile
                ?? throw new InvalidOperationException("Выберите пользователя Windows.");

            if (profile.RequiresElevationForIbases && !ProcessElevationService.IsElevated())
            {
                var previousCount = _viewModel.UserProfileSections.Count;
                IsEnabled = false;
                try
                {
                    var session = await _profileBackupSessionCoordinator.RunElevatedAsync(profile.ProfilePath);
                    _viewModel.ApplySelectedUserProfileSnapshot(
                        session.Snapshot.Exists,
                        session.Snapshot.ContentHash,
                        session.Snapshot.Sections,
                        requiresElevation: true);
                    foreach (var restore in session.Restores)
                    {
                        AppendProfileAudit(
                            "Восстановление списка баз из резервной копии",
                            profile.Name,
                            [new OperationAuditDetail(
                                profile.Name,
                                restore.BackupFileName,
                                $"Список до открытия окна: баз {previousCount}",
                                $"Текущий список после восстановления: баз {session.Snapshot.Sections.Count}",
                                string.IsNullOrWhiteSpace(restore.SafetyBackupPath)
                                    ? "Восстановлено"
                                    : $"Восстановлено; страховочная копия: {Path.GetFileName(restore.SafetyBackupPath)}")],
                            createBackup: !string.IsNullOrWhiteSpace(restore.SafetyBackupPath));
                    }

                    InitializeCollectionViews();
                    SetAddSourceMode(_addSourceMode);
                    RefreshAllViews();
                    _viewModel.SetStatus(session.Restores.Count == 0
                        ? "Резервные копии пользователя просмотрены с правами администратора."
                        : "Список баз пользователя восстановлен из резервной копии.");
                }
                finally
                {
                    IsEnabled = true;
                }

                return;
            }

            var window = new BackupManagerWindow(
                profile.IbasesPath,
                $"Резервные копии списка баз пользователя Windows '{profile.Name}'.",
                async cancellationToken =>
                {
                    var operation = await _profileMutationCoordinator.GetBackupsWithCurrentPermissionsAsync(
                        profile.ProfilePath,
                        cancellationToken);
                    if (operation.Error == ProfileIbasesMutationError.AccessDenied)
                    {
                        throw new ElevationRequiredException();
                    }
                    if (operation.Error != ProfileIbasesMutationError.None || operation.Backups is null)
                    {
                        throw new InvalidOperationException(GetBackupOperationError(operation.Error));
                    }

                    var directory = Path.GetDirectoryName(profile.IbasesPath)!;
                    return operation.Backups.Select(item => new BackupFileItem
                    {
                        FullPath = Path.Combine(directory, item.FileName),
                        FileName = item.FileName,
                        ModifiedAt = item.ModifiedAt,
                        SizeBytes = item.SizeBytes
                    }).ToList();
                },
                async cancellationToken =>
                {
                    var operation = await _profileMutationCoordinator.GetBackupsElevatedAsync(
                        profile.ProfilePath,
                        cancellationToken);
                    if (operation.Error != ProfileIbasesMutationError.None || operation.Backups is null)
                    {
                        throw new InvalidOperationException(GetBackupOperationError(operation.Error));
                    }

                    var directory = Path.GetDirectoryName(profile.IbasesPath)!;
                    return operation.Backups.Select(item => new BackupFileItem
                    {
                        FullPath = Path.Combine(directory, item.FileName),
                        FileName = item.FileName,
                        ModifiedAt = item.ModifiedAt,
                        SizeBytes = item.SizeBytes
                    }).ToList();
                },
                async (backup, cancellationToken) =>
                {
                    var previousCount = _viewModel.UserProfileSections.Count;
                    var operation = await _profileMutationCoordinator.RestoreBackupAsync(
                        profile.ProfilePath,
                        backup.FileName,
                        _viewModel.SelectedUserProfileContentHash,
                        cancellationToken);
                    if (operation.Error != ProfileIbasesMutationError.None || operation.Result is null)
                    {
                        throw new InvalidOperationException(GetBackupOperationError(operation.Error));
                    }

                    _viewModel.ApplySelectedUserProfileSnapshot(
                        exists: true,
                        operation.Result.ContentHash,
                        operation.Result.Sections,
                        profile.RequiresElevationForIbases);
                    AppendProfileAudit(
                        "Восстановление списка баз из резервной копии",
                        profile.Name,
                        [new OperationAuditDetail(
                            profile.Name,
                            backup.FileName,
                            $"Текущий список: баз {previousCount}",
                            $"Восстановленный список: баз {operation.Result.Sections.Count}",
                            string.IsNullOrWhiteSpace(operation.Result.SafetyBackupPath)
                                ? "Восстановлено"
                                : $"Восстановлено; страховочная копия: {Path.GetFileName(operation.Result.SafetyBackupPath)}")],
                        createBackup: !string.IsNullOrWhiteSpace(operation.Result.SafetyBackupPath));
                    return operation.Result.SafetyBackupPath;
                },
                backupsDeleted => AppendProfileAudit(
                    "Удаление резервных копий списка баз",
                    profile.Name,
                    backupsDeleted.Select(backup => new OperationAuditDetail(
                        profile.Name,
                        backup.FileName,
                        $"Размер: {backup.SizeLabel}; изменён: {backup.ModifiedAtLabel}",
                        "Резервная копия удалена",
                        "Успешно")).ToList(),
                    createBackup: false))
            {
                Owner = this
            };
            window.ShowDialog();

            if (window.HasRestoredBackup)
            {
                InitializeCollectionViews();
                SetAddSourceMode(_addSourceMode);
                RefreshAllViews();
                _viewModel.SetStatus("Список баз пользователя восстановлен из резервной копии.");
            }
        }
        catch (OperationCanceledException)
        {
            MessageBox.Show(
                this,
                "Открытие резервных копий отменено: запрос прав администратора не подтверждён.",
                "Резервные копии пользователя",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Резервные копии пользователя", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string GetBackupOperationError(ProfileIbasesMutationError error) => error switch
    {
        ProfileIbasesMutationError.AccessDenied =>
            "Нет доступа к резервным копиям даже после повышения прав. ACL не изменялись.",
        ProfileIbasesMutationError.FileChanged =>
            "Файл ibases.v8i изменился после проверки. Обновите данные и повторите восстановление.",
        ProfileIbasesMutationError.InvalidRequest =>
            "Выбранная резервная копия не относится к этому списку баз.",
        _ => "Операция с резервными копиями завершилась с ошибкой."
    };

    private async void CreateUserIbasesButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var userName = _viewModel.SelectedUserProfile?.Name ?? "выбранного пользователя";
            var confirm = MessageBox.Show(
                $"Создать пустой файл ibases.v8i для пользователя Windows '{userName}'?",
                "Создание ibases.v8i",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes)
            {
                return;
            }

            var profile = _viewModel.SelectedUserProfile ??
                          throw new InvalidOperationException("Выберите пользователя Windows.");
            var result = await ApplyProfileMutationAsync(new ProfileIbasesMutationRequest(
                profile.ProfilePath,
                ProfileIbasesMutationKind.CreateEmpty,
                [],
                ExpectedContentHash: _viewModel.SelectedUserProfileContentHash));
            AppendProfileAudit(
                "Создание списка баз пользователя",
                profile.Name,
                [new OperationAuditDetail(
                    profile.Name,
                    "ibases.v8i",
                    "Файл отсутствовал",
                    "Создан пустой файл ibases.v8i",
                    "Успешно")],
                createBackup: false);
            var createdPath = result.FilePath;
            MessageBox.Show(
                $"Файл создан:{Environment.NewLine}{createdPath}",
                "Создание ibases.v8i",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Создание ibases.v8i", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenUserProfileNewButton_Click(object sender, RoutedEventArgs e)
    {
        OpenUserProfileEditor(null);
    }

    private void OpenUserProfileEditButton_Click(object sender, RoutedEventArgs e)
    {
        if (UserProfileBasesGrid.SelectedItem is not IbaseSection section)
        {
            MessageBox.Show(
                "Выберите базу пользователя для редактирования.",
                "Базы пользователя Windows",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        OpenUserProfileEditor(section);
    }

    private void AddUserBaseToTemplateButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (UserProfileBasesGrid.SelectedItems.Count != 1 ||
                UserProfileBasesGrid.SelectedItem is not IbaseSection selectedSection)
            {
                throw new InvalidOperationException("Выберите одну базу пользователя для добавления в эталон.");
            }

            var preview = _viewModel.PreviewAddUserBaseToTemplate(selectedSection);
            if (preview.Disposition == InfobaseTemplateImportDisposition.AlreadyExists)
            {
                MessageBox.Show(
                    this,
                    $"База '{preview.Candidate.Name}' уже есть в эталоне и полностью совпадает с выбранной записью.",
                    "Добавление в эталон",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            if (preview.Disposition == InfobaseTemplateImportDisposition.Conflict)
            {
                var conflictDescription = preview.ConflictKind == InfobaseTemplateImportConflictKind.Name
                    ? "совпадает имя, но отличаются параметры"
                    : "совпадает Ref или подключение";
                MessageBox.Show(
                    this,
                    $"База не будет добавлена автоматически: {conflictDescription}.{Environment.NewLine}{Environment.NewLine}" +
                    $"Выбрано у пользователя: {preview.Candidate.Name}{Environment.NewLine}" +
                    $"Найдено в эталоне: {preview.Existing?.Name}{Environment.NewLine}{Environment.NewLine}" +
                    "Проверьте записи и при необходимости измените эталон вручную.",
                    "Конфликт с эталоном",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            var profileName = _viewModel.SelectedUserProfile?.Name ?? "выбранный пользователь";
            var confirmation = new OperationConfirmationWindow(
                "Предпросмотр добавления в эталон",
                $"Добавить выбранную базу пользователя в эталонный список?{Environment.NewLine}{Environment.NewLine}" +
                $"Пользователь Windows: {profileName}{Environment.NewLine}" +
                $"База: {preview.Candidate.Name}{Environment.NewLine}" +
                $"Тип: {preview.Candidate.ConnectTypeLabel}{Environment.NewLine}" +
                $"Подключение: {BuildConnectionPreview(preview.Candidate)}{Environment.NewLine}{Environment.NewLine}" +
                "Совпадений и конфликтов в эталоне не найдено.",
                "Добавить")
            {
                Owner = this
            };

            if (confirmation.ShowDialog() != true)
            {
                return;
            }

            var backupPath = _viewModel.AddUserBaseToTemplate(preview, confirmation.CreateBackup);
            _auditLogService.TryAppend(new OperationAuditEntry(
                DateTimeOffset.Now,
                "Добавление базы пользователя в эталон",
                [profileName],
                SelectedOperations: 1,
                SuccessfulOperations: 1,
                Errors: 0,
                confirmation.CreateBackup,
                [new OperationAuditDetail(
                    profileName,
                    preview.Candidate.Name,
                    "База отсутствует в эталоне",
                    BuildConnectionPreview(preview.Candidate),
                    "Добавлено в эталон")]));
            InitializeCollectionViews();
            SetAddSourceMode(_addSourceMode);
            RefreshAllViews();
            var backupMessage = confirmation.CreateBackup
                ? $"{Environment.NewLine}{Environment.NewLine}Резервная копия:{Environment.NewLine}{backupPath}"
                : $"{Environment.NewLine}{Environment.NewLine}Резервная копия не создавалась.";
            MessageBox.Show(
                this,
                $"База '{preview.Candidate.Name}' добавлена в эталон.{backupMessage}",
                "Добавление в эталон",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Добавление в эталон", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string BuildConnectionPreview(IbaseSection section) => section.ConnectType switch
    {
        IbaseConnectType.Server => $"сервер {section.Server}, Ref {section.Ref}",
        _ => section.ConnectValue
    };

    private async void DeleteUserProfileBaseButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var selected = UserProfileBasesGrid.SelectedItems.Cast<IbaseSection>().ToList();
            if (selected.Count == 0)
            {
                throw new InvalidOperationException("Выберите хотя бы одну базу пользователя для удаления.");
            }

            var profileName = _viewModel.SelectedUserProfile?.Name ?? "выбранного пользователя";
            var confirmation = new OperationConfirmationWindow(
                "Подтверждение удаления",
                $"Удалить выбранные базы у пользователя Windows '{profileName}'?{Environment.NewLine}{Environment.NewLine}Будет удалено баз: {selected.Count}.",
                "Удалить")
            {
                Owner = this
            };

            if (confirmation.ShowDialog() != true)
            {
                return;
            }

            var profile = _viewModel.SelectedUserProfile ??
                          throw new InvalidOperationException("Выберите пользователя Windows.");
            var result = await ApplyProfileMutationAsync(new ProfileIbasesMutationRequest(
                profile.ProfilePath,
                ProfileIbasesMutationKind.Delete,
                selected.Select(IbaseSectionDomainAdapter.ToCoreSection).ToList(),
                CreateBackup: confirmation.CreateBackup,
                ExpectedContentHash: _viewModel.SelectedUserProfileContentHash));
            AppendProfileAudit(
                "Удаление баз пользователя",
                profile.Name,
                selected.Select(section => new OperationAuditDetail(
                    profile.Name,
                    section.Name,
                    FormatSectionForAudit(section),
                    "База удалена из ibases.v8i",
                    "Успешно")).ToList(),
                confirmation.CreateBackup);
            var backupPath = result.BackupPath;
            var backupMessage = confirmation.CreateBackup
                ? $"{Environment.NewLine}{Environment.NewLine}Резервная копия:{Environment.NewLine}{backupPath}"
                : $"{Environment.NewLine}{Environment.NewLine}Резервная копия не создавалась.";
            MessageBox.Show(
                $"Выбранные базы удалены.{backupMessage}",
                "Готово",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Удаление баз пользователя", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

}

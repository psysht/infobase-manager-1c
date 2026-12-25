using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using InfobaseManager1C.Core.Maintenance;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;
using CheckBox = System.Windows.Controls.CheckBox;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class MainWindow
{
    private readonly ObservableCollection<CacheCleanupProfileRow> _cacheCleanupRows = [];
    private ICollectionView? _cacheCleanupView;
    private bool _cacheCleanupLoaded;
    private bool _cacheCleanupLoading;
    private bool _cacheCleanupFiltering;

    private async void MainTabControl_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (e.Source != sender)
        {
            return;
        }

        if (MainTabControl.SelectedItem == CacheCleanupTab && !_cacheCleanupLoaded && !_cacheCleanupLoading)
        {
            await RefreshCacheCleanupRowsAsync();
        }
        else if (MainTabControl.SelectedItem == WebPublishingTab && !_webPublicationsLoaded && !_webPublicationsLoading)
        {
            await RefreshWebPublicationsAsync(useElevation: false);
        }
    }

    private async void ClearOneCCacheButton_Click(object sender, RoutedEventArgs e)
    {
        MainTabControl.SelectedItem = CacheCleanupTab;
        if (!_cacheCleanupLoaded && !_cacheCleanupLoading)
        {
            await RefreshCacheCleanupRowsAsync();
        }
    }

    private async Task RefreshCacheCleanupRowsAsync()
    {
        if (_cacheCleanupLoading)
        {
            return;
        }

        _cacheCleanupLoading = true;
        CacheCleanupGrid.IsEnabled = false;
        CacheCleanupLoadingOverlay.Visibility = Visibility.Visible;
        CacheCleanupLoadingProgressBar.Value = 0;
        CacheCleanupLoadingProgressBar.Maximum = 1;
        CacheCleanupLoadingTextBlock.Text = "Подготовка списка пользователей...";
        _viewModel.SetStatus("Проверяется кэш пользователей Windows...");
        try
        {
            var profiles = _viewModel.UserProfiles.ToList();
            var currentProfilePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var rows = new List<CacheCleanupProfileRow>();
            CacheCleanupLoadingProgressBar.Maximum = Math.Max(1, profiles.Count);
            var completedProfiles = 0;
            foreach (var profile in profiles)
            {
                rows.Add(await BuildCacheCleanupProfileRowAsync(profile, currentProfilePath));
                completedProfiles++;
                CacheCleanupLoadingProgressBar.Value = completedProfiles;
                CacheCleanupLoadingTextBlock.Text =
                    $"Проверено профилей: {completedProfiles} из {profiles.Count}";
            }

            _cacheCleanupRows.Clear();
            foreach (var row in rows)
            {
                row.PropertyChanged += CacheCleanupRow_PropertyChanged;
                _cacheCleanupRows.Add(row);
            }

            CacheCleanupGrid.ItemsSource = _cacheCleanupRows;
            _cacheCleanupView = CollectionViewSource.GetDefaultView(_cacheCleanupRows);
            _cacheCleanupView.Filter = FilterCacheCleanupProfile;
            _cacheCleanupLoaded = true;
            UpdateCacheCleanupSelectionSummary();
            _viewModel.SetStatus($"Кэш 1С проверен: профилей {rows.Count}.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Проверка кэша 1С", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            CacheCleanupLoadingOverlay.Visibility = Visibility.Collapsed;
            CacheCleanupGrid.IsEnabled = true;
            _cacheCleanupLoading = false;
        }
    }

    private async Task<CacheCleanupProfileRow> BuildCacheCleanupProfileRowAsync(
        WindowsProfileItem profile,
        string currentProfilePath)
    {
        var isCurrent = string.Equals(
            Path.GetFullPath(profile.ProfilePath),
            Path.GetFullPath(currentProfilePath),
            StringComparison.OrdinalIgnoreCase);
        var isElevated = ProcessElevationService.IsElevated();
        var row = new CacheCleanupProfileRow
        {
            Name = profile.Name,
            ProfilePath = profile.ProfilePath
        };

        var roaming = await PreviewCacheScopeAsync(profile.ProfilePath, OneCCacheScope.Roaming);
        var local = await PreviewCacheScopeAsync(profile.ProfilePath, OneCCacheScope.Local);
        ApplyPreview(row, roaming, OneCCacheScope.Roaming, isCurrent, isElevated);
        ApplyPreview(row, local, OneCCacheScope.Local, isCurrent, isElevated);
        UpdateOverallCacheStatus(row);
        return row;
    }

    private async Task<CacheScopePreview> PreviewCacheScopeAsync(string profilePath, OneCCacheScope scope)
    {
        try
        {
            var preview = await Task.Run(() => _cacheCleanupCoordinator.Preview(profilePath, scope));
            return new CacheScopePreview(preview);
        }
        catch (UnauthorizedAccessException)
        {
            return new CacheScopePreview(RequiresElevation: true);
        }
        catch (IOException ex)
        {
            return new CacheScopePreview(Error: ex.Message);
        }
        catch (Exception ex)
        {
            return new CacheScopePreview(Error: ex.Message);
        }
    }

    private static void ApplyPreview(
        CacheCleanupProfileRow row,
        CacheScopePreview state,
        OneCCacheScope scope,
        bool isCurrentProfile,
        bool isElevated)
    {
        var requiresElevation = !isElevated && state.RequiresElevation;
        var canSelect = state.Preview?.HasCache == true || requiresElevation;
        var accessStatus = state.Preview?.HasCache == true
            ? "Доступен с текущими правами"
            : state.Preview is { CacheDirectories: > 0 }
                ? "Кэш пуст"
            : requiresElevation
                ? "Нет доступа — требуются права администратора"
                : state.RequiresElevation
                    ? "Недоступен с повышенными правами"
                    : state.Error is not null
                        ? "Ошибка проверки"
                        : "Каталог не найден";
        var summary = state.Preview?.HasCache == true
            ? $"{FormatByteSize(state.Preview.Bytes)} · каталогов {state.Preview.CacheDirectories}"
            : state.Preview is { CacheDirectories: > 0 }
                ? $"0 Б · каталогов {state.Preview.CacheDirectories}"
            : state.Error is not null
                ? state.Error
                : requiresElevation
                    ? "Размер не определён"
                    : "0 Б";

        if (scope == OneCCacheScope.Roaming)
        {
            row.CanSelectRoaming = canSelect;
            row.RoamingBytes = state.Preview?.Bytes ?? 0;
            row.RoamingAccessStatus = accessStatus;
            row.RoamingSummary = summary;
            row.IsRoamingSelected = canSelect && isCurrentProfile;
        }
        else
        {
            row.CanSelectLocal = canSelect;
            row.LocalBytes = state.Preview?.Bytes ?? 0;
            row.LocalAccessStatus = accessStatus;
            row.LocalSummary = summary;
            row.IsLocalSelected = canSelect && isCurrentProfile;
        }
    }

    private void CacheCleanupRow_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CacheCleanupProfileRow.IsRoamingSelected) or
            nameof(CacheCleanupProfileRow.IsLocalSelected))
        {
            UpdateCacheCleanupSelectionSummary();
        }
    }

    private void SelectCurrentProfileCacheButton_Click(object sender, RoutedEventArgs e)
    {
        var currentProfilePath = Path.GetFullPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        CacheCleanupGrid.UnselectAll();
        foreach (var row in _cacheCleanupRows)
        {
            var isCurrent = string.Equals(Path.GetFullPath(row.ProfilePath), currentProfilePath, StringComparison.OrdinalIgnoreCase);
            row.IsRoamingSelected = isCurrent && row.CanSelectRoaming;
            row.IsLocalSelected = isCurrent && row.CanSelectLocal;
            if (isCurrent)
            {
                CacheCleanupGrid.SelectedItems.Add(row);
            }
        }
    }

    private void SelectAllCacheButton_Click(object sender, RoutedEventArgs e)
    {
        CacheCleanupGrid.SelectAll();
        var shownRows = _cacheCleanupView?.Cast<CacheCleanupProfileRow>() ?? _cacheCleanupRows;
        foreach (var row in shownRows)
        {
            SetCacheRowSelection(row, isSelected: true);
        }
    }

    private void ClearCacheSelectionButton_Click(object sender, RoutedEventArgs e)
    {
        CacheCleanupGrid.UnselectAll();
        foreach (var row in _cacheCleanupRows)
        {
            SetCacheRowSelection(row, isSelected: false);
        }
    }

    private void CacheCleanupGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_cacheCleanupFiltering)
        {
            return;
        }

        foreach (var row in e.RemovedItems.OfType<CacheCleanupProfileRow>())
        {
            SetCacheRowSelection(row, isSelected: false);
        }

        foreach (var row in e.AddedItems.OfType<CacheCleanupProfileRow>())
        {
            SetCacheRowSelection(row, isSelected: true);
        }
    }

    private void CacheCleanupSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_cacheCleanupView is null)
        {
            return;
        }

        _cacheCleanupFiltering = true;
        try
        {
            _cacheCleanupView.Refresh();
        }
        finally
        {
            _cacheCleanupFiltering = false;
        }

        UpdateCacheCleanupSelectionSummary();
    }

    private bool FilterCacheCleanupProfile(object item) =>
        item is CacheCleanupProfileRow row &&
        MatchesSearch(CacheCleanupSearchTextBox?.Text, row.Name, row.ProfilePath);

    private void CacheCleanupGrid_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source)
        {
            return;
        }

        var checkBox = FindVisualParent<CheckBox>(source);
        var cell = FindVisualParent<DataGridCell>(source);
        if (checkBox?.DataContext is not CacheCleanupProfileRow row || cell is null)
        {
            return;
        }

        if (cell.Column.DisplayIndex == 1 && row.CanSelectRoaming)
        {
            row.IsRoamingSelected = !row.IsRoamingSelected;
            e.Handled = true;
        }
        else if (cell.Column.DisplayIndex == 2 && row.CanSelectLocal)
        {
            row.IsLocalSelected = !row.IsLocalSelected;
            e.Handled = true;
        }
    }

    private static void SetCacheRowSelection(CacheCleanupProfileRow row, bool isSelected)
    {
        row.IsRoamingSelected = isSelected && row.CanSelectRoaming;
        row.IsLocalSelected = isSelected && row.CanSelectLocal;
    }

    private async void RefreshSelectedCacheButton_Click(object sender, RoutedEventArgs e) =>
        await RefreshSelectedCacheAsync(useElevation: false);

    private async void RefreshSelectedCacheWithUacButton_Click(object sender, RoutedEventArgs e) =>
        await RefreshSelectedCacheAsync(useElevation: true);

    private async Task RefreshSelectedCacheAsync(bool useElevation)
    {
        var selections = BuildCacheSelections();
        if (useElevation)
        {
            selections = selections.Where(selection => selection.RequiresElevation).ToList();
        }

        if (selections.Count == 0)
        {
            MessageBox.Show(
                this,
                useElevation
                    ? "Среди отмеченных папок нет папок, требующих прав администратора."
                    : "Отметьте хотя бы одну папку кэша.",
                "Обновление размеров кэша",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        try
        {
            var usedUac = useElevation && !ProcessElevationService.IsElevated();
            IsEnabled = false;
            var results = useElevation
                ? await _cacheCleanupCoordinator.PreviewSelectionsElevatedAsync(selections)
                : await Task.Run(() => _cacheCleanupCoordinator.PreviewSelections(selections));
            ApplyCacheInspections(results, usedUac);
            var errors = results.Count(result => result.Error != OneCCacheCleanupError.None);
            _viewModel.SetStatus(
                useElevation
                    ? $"С правами администратора проверено папок кэша: {results.Count}, ошибок: {errors}."
                    : $"Размеры выбранного кэша обновлены: папок кэша {results.Count}, ошибок: {errors}.");
        }
        catch (OperationCanceledException)
        {
            MessageBox.Show(
                this,
                "Обновление отменено: запрос прав администратора не подтверждён.",
                "Обновление размеров кэша",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Обновление размеров кэша", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private void ApplyCacheInspections(
        IReadOnlyList<OneCCacheInspectionResult> results,
        bool usedUac)
    {
        foreach (var result in results)
        {
            var row = _cacheCleanupRows.FirstOrDefault(item => string.Equals(
                item.ProfilePath,
                result.ProfilePath,
                StringComparison.OrdinalIgnoreCase));
            if (row is null)
            {
                continue;
            }

            var isElevated = ProcessElevationService.IsElevated();
            var accessStatus = GetInspectionAccessStatus(result, usedUac, isElevated);
            var summary = result.Error == OneCCacheCleanupError.None && result.Files > 0
                ? $"{FormatByteSize(result.Bytes)} · каталогов {result.CacheDirectories}"
                : result.Error == OneCCacheCleanupError.None
                    ? result.CacheDirectories > 0
                        ? $"0 Б · каталогов {result.CacheDirectories}"
                        : "0 Б"
                    : "Размер не определён";
            var canSelect = result.Error == OneCCacheCleanupError.None
                ? result.Files > 0
                : result.Error == OneCCacheCleanupError.AccessDenied && !usedUac && !isElevated;
            if (result.Scope == OneCCacheScope.Roaming)
            {
                row.RoamingBytes = result.Bytes;
                row.RoamingAccessStatus = accessStatus;
                row.RoamingSummary = summary;
                row.CanSelectRoaming = canSelect;
                if (!canSelect)
                {
                    row.IsRoamingSelected = false;
                }
            }
            else
            {
                row.LocalBytes = result.Bytes;
                row.LocalAccessStatus = accessStatus;
                row.LocalSummary = summary;
                row.CanSelectLocal = canSelect;
                if (!canSelect)
                {
                    row.IsLocalSelected = false;
                }
            }

            UpdateOverallCacheStatus(row);
        }

        _cacheCleanupView?.Refresh();
        UpdateCacheCleanupSelectionSummary();
    }

    private static string GetInspectionAccessStatus(
        OneCCacheInspectionResult result,
        bool usedUac,
        bool isElevated)
    {
        if (result.Error == OneCCacheCleanupError.None)
        {
            if (result.Files == 0 && result.CacheDirectories > 0)
            {
                return usedUac ? "Проверено с правами администратора — кэш пуст" : "Кэш пуст";
            }

            if (result.Files == 0)
            {
                return usedUac ? "Проверено с правами администратора — каталог не найден" : "Каталог не найден";
            }

            return usedUac ? "Проверено с правами администратора" : "Доступен с текущими правами";
        }

        return result.Error switch
        {
            OneCCacheCleanupError.AccessDenied when usedUac => "Нет доступа даже с правами администратора",
            OneCCacheCleanupError.AccessDenied when isElevated => "Недоступен с повышенными правами",
            OneCCacheCleanupError.AccessDenied => "Нет доступа — требуются права администратора",
            OneCCacheCleanupError.InUse => "Кэш занят или недоступен",
            OneCCacheCleanupError.UnsafePath => "Обнаружен небезопасный путь",
            _ => "Ошибка проверки"
        };
    }

    private static void UpdateOverallCacheStatus(CacheCleanupProfileRow row)
    {
        var statuses = new[] { row.RoamingAccessStatus, row.LocalAccessStatus };
        row.Status = statuses.Any(status => status.Contains("требуются права администратора", StringComparison.OrdinalIgnoreCase))
            ? "Требуются права администратора"
            : statuses.Any(status =>
                status.Contains("Недоступен", StringComparison.OrdinalIgnoreCase) ||
                status.Contains("Ошибка", StringComparison.OrdinalIgnoreCase) ||
                status.Contains("небезопас", StringComparison.OrdinalIgnoreCase))
                ? "Ошибка"
                : "Готов";
    }

    private async void ApplyCacheCleanupButton_Click(object sender, RoutedEventArgs e)
    {
        var selections = BuildCacheSelections();
        if (selections.Count == 0)
        {
            MessageBox.Show(this, "Выберите хотя бы одну папку кэша.", "Очистка кэша 1С", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var selectedUsers = selections.Select(item => item.ProfilePath).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var knownBytes = _cacheCleanupRows.Sum(row =>
            (row.IsRoamingSelected ? row.RoamingBytes : 0) +
            (row.IsLocalSelected ? row.LocalBytes : 0));
        var unknownSizes = _cacheCleanupRows.Any(row =>
            (row.IsRoamingSelected && row.RoamingAccessStatus.Contains("требуются права администратора", StringComparison.OrdinalIgnoreCase)) ||
            (row.IsLocalSelected && row.LocalAccessStatus.Contains("требуются права администратора", StringComparison.OrdinalIgnoreCase)));
        var sizeText = unknownSizes
            ? $"Известный объём: {FormatByteSize(knownBytes)}; часть будет определена с правами администратора."
            : $"Общий объём: {FormatByteSize(knownBytes)}.";
        var confirmation =
            $"Пользователей: {selectedUsers}. Папок кэша: {selections.Count}.{Environment.NewLine}" +
            $"{sizeText}{Environment.NewLine}{Environment.NewLine}" +
            "Закройте все приложения 1С. Продолжить очистку?";
        if (MessageBox.Show(this, confirmation, "Подтверждение очистки кэша 1С", MessageBoxButton.YesNo, MessageBoxImage.Warning) !=
            MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            IsEnabled = false;
            var results = await _cacheCleanupCoordinator.ClearAsync(selections);
            ApplyCacheCleanupResults(results);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Очистка кэша 1С", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private List<OneCCacheSelection> BuildCacheSelections()
    {
        var selections = new List<OneCCacheSelection>();
        foreach (var row in _cacheCleanupRows)
        {
            if (row.IsRoamingSelected)
            {
                selections.Add(new OneCCacheSelection(
                    row.ProfilePath,
                    OneCCacheScope.Roaming,
                    RequiresElevationForCacheOperation(row.RoamingAccessStatus)));
            }

            if (row.IsLocalSelected)
            {
                selections.Add(new OneCCacheSelection(
                    row.ProfilePath,
                    OneCCacheScope.Local,
                    RequiresElevationForCacheOperation(row.LocalAccessStatus)));
            }
        }

        return selections;
    }

    private static bool RequiresElevationForCacheOperation(string accessStatus) =>
        accessStatus.Contains("права администратора", StringComparison.OrdinalIgnoreCase) ||
        accessStatus.Contains("правами администратора", StringComparison.OrdinalIgnoreCase);

    private void ApplyCacheCleanupResults(IReadOnlyList<OneCCacheProfileResult> results)
    {
        foreach (var row in _cacheCleanupRows)
        {
            var rowResults = results.Where(result => string.Equals(
                result.ProfilePath,
                row.ProfilePath,
                StringComparison.OrdinalIgnoreCase)).ToList();
            if (rowResults.Count == 0)
            {
                continue;
            }

            foreach (var result in rowResults)
            {
                var previousAccessStatus = result.Scope == OneCCacheScope.Roaming
                    ? row.RoamingAccessStatus
                    : row.LocalAccessStatus;
                var accessDeniedWithCurrentRights = result.Error == OneCCacheCleanupError.AccessDenied &&
                                                    !ProcessElevationService.IsElevated() &&
                                                    !RequiresElevationForCacheOperation(previousAccessStatus);
                var scopeSummary = result.Error == OneCCacheCleanupError.None
                    ? $"Очищено · {FormatByteSize(result.FreedBytes)}"
                    : accessDeniedWithCurrentRights
                        ? "Размер известен, но для удаления требуются права администратора"
                    : GetCacheCleanupErrorText(result.Error);
                if (result.Scope == OneCCacheScope.Roaming)
                {
                    row.RoamingAccessStatus = result.Error == OneCCacheCleanupError.None
                        ? "Очищено"
                        : accessDeniedWithCurrentRights ? "Нет доступа — требуются права администратора" : "Ошибка очистки";
                    row.RoamingSummary = scopeSummary;
                    row.CanSelectRoaming = accessDeniedWithCurrentRights;
                    row.IsRoamingSelected = accessDeniedWithCurrentRights;
                }
                else
                {
                    row.LocalAccessStatus = result.Error == OneCCacheCleanupError.None
                        ? "Очищено"
                        : accessDeniedWithCurrentRights ? "Нет доступа — требуются права администратора" : "Ошибка очистки";
                    row.LocalSummary = scopeSummary;
                    row.CanSelectLocal = accessDeniedWithCurrentRights;
                    row.IsLocalSelected = accessDeniedWithCurrentRights;
                }
            }

            var stillRequiresUac = row.RoamingAccessStatus.Contains("требуются права администратора", StringComparison.OrdinalIgnoreCase) ||
                                   row.LocalAccessStatus.Contains("требуются права администратора", StringComparison.OrdinalIgnoreCase);
            row.Status = stillRequiresUac
                ? "Требуются права администратора"
                : rowResults.Any(result => result.Error != OneCCacheCleanupError.None)
                    ? "Очистка завершена с ошибками"
                    : "Очистка завершена";
        }

        UpdateCacheCleanupSelectionSummary();

        var errors = results.Count(result => result.Error != OneCCacheCleanupError.None);
        var deletedFiles = results.Sum(result => result.DeletedFiles);
        var freedBytes = results.Sum(result => result.FreedBytes);
        var users = results.Select(result => result.ProfilePath).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        _auditLogService.TryAppend(new OperationAuditEntry(
            DateTimeOffset.Now,
            "Очистка кэша 1С",
            _cacheCleanupRows
                .Where(row => results.Any(result => string.Equals(result.ProfilePath, row.ProfilePath, StringComparison.OrdinalIgnoreCase)))
                .Select(row => row.Name)
                .ToList(),
            results.Count,
            results.Count - errors,
            errors,
            CreateBackup: false,
            results.Select(result =>
            {
                var profileName = _cacheCleanupRows.FirstOrDefault(row => string.Equals(
                    row.ProfilePath,
                    result.ProfilePath,
                    StringComparison.OrdinalIgnoreCase))?.Name ?? result.ProfilePath;
                var scopeName = result.Scope == OneCCacheScope.Roaming
                    ? "Пользовательский кэш (Roaming)"
                    : "Технический кэш (Local)";
                var outcome = result.Error == OneCCacheCleanupError.None
                    ? $"Удалено файлов: {result.DeletedFiles}; освобождено: {FormatByteSize(result.FreedBytes)}"
                    : GetCacheCleanupErrorText(result.Error);
                return new OperationAuditDetail(
                    profileName,
                    scopeName,
                    "Выбрано для очистки",
                    outcome,
                    result.Error == OneCCacheCleanupError.None ? "Успешно" : "Ошибка");
            }).ToList()));
        var resultSummary =
            $"Пользователей: {users}. Операций: {results.Count}. Удалено файлов: {deletedFiles}. " +
            $"Освобождено: {FormatByteSize(freedBytes)}. Ошибок: {errors}.";
        _viewModel.SetStatus($"Очистка кэша завершена: {resultSummary}");
        MessageBox.Show(
            this,
            resultSummary,
            "Результат очистки кэша 1С",
            MessageBoxButton.OK,
            errors == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void UpdateCacheCleanupSelectionSummary()
    {
        if (CacheCleanupSelectionTextBlock is null || CacheCleanupCountTextBlock is null)
        {
            return;
        }

        var selectedRows = _cacheCleanupRows.Where(row => row.IsRoamingSelected || row.IsLocalSelected).ToList();
        var operations = selectedRows.Sum(row =>
            (row.IsRoamingSelected ? 1 : 0) + (row.IsLocalSelected ? 1 : 0));
        CacheCleanupSelectionTextBlock.Text =
            $"Выбрано пользователей: {selectedRows.Count} · папок кэша: {operations}. Ctrl и Shift расширяют выбор.";
        CacheCleanupCountTextBlock.Text =
            $"Показано: {_cacheCleanupView?.Cast<CacheCleanupProfileRow>().Count() ?? _cacheCleanupRows.Count} · Выбрано: {selectedRows.Count}";
        if (RefreshSelectedCacheWithUacButton is not null)
        {
            var requiresElevation = !ProcessElevationService.IsElevated() && selectedRows.Any(row =>
                row.IsRoamingSelected && row.RoamingAccessStatus.Contains("требуются права администратора", StringComparison.OrdinalIgnoreCase) ||
                row.IsLocalSelected && row.LocalAccessStatus.Contains("требуются права администратора", StringComparison.OrdinalIgnoreCase));
            RefreshSelectedCacheWithUacButton.Visibility = requiresElevation
                ? Visibility.Visible
                : Visibility.Collapsed;
            if (CacheCleanupUacBanner is not null)
            {
                CacheCleanupUacBanner.Visibility = requiresElevation
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        }
    }

    private static string GetCacheCleanupErrorText(OneCCacheCleanupError error) => error switch
    {
        OneCCacheCleanupError.AccessDenied => "Ошибка: нет доступа; права не изменялись",
        OneCCacheCleanupError.InUse => "Ошибка: кэш занят или недоступен",
        OneCCacheCleanupError.UnsafePath => "Ошибка: небезопасный путь или ссылка",
        _ => "Ошибка: очистка не выполнена"
    };

    private static string FormatByteSize(long bytes)
    {
        string[] units = ["Б", "КБ", "МБ", "ГБ", "ТБ"];
        var value = Math.Max(0, bytes);
        var unitIndex = 0;
        var displayValue = (double)value;
        while (displayValue >= 1024 && unitIndex < units.Length - 1)
        {
            displayValue /= 1024;
            unitIndex++;
        }

        return unitIndex == 0 ? $"{value} {units[unitIndex]}" : $"{displayValue:N1} {units[unitIndex]}";
    }

    private sealed record CacheScopePreview(
        OneCCachePreview? Preview = null,
        bool RequiresElevation = false,
        string? Error = null);
}

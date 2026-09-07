using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using InfobaseManager1C.Core.WebPublishing;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class MainWindow
{
    private readonly ObservableCollection<WebPublicationRow> _webPublicationRows = [];
    private readonly WebPublicationCoordinator _webPublicationCoordinator = new();
    private readonly OneCPlatformDiscoveryService _webPlatformDiscoveryService = new();
    private readonly WebPublicationPlanService _webPublicationPlanService = new();
    private IisWebPublicationSnapshot? _webPublicationSnapshot;
    private IReadOnlyList<OneCPlatformInstallation> _webPlatformInstallations = [];
    private ICollectionView? _webPublicationsView;
    private bool _webPublicationsLoaded;
    private bool _webPublicationsLoading;
    private bool _webPublicationsRequireElevation;
    private bool _syncingWebPublicationSelection;

    private void InitializeWebPublishing()
    {
        _webPublicationsView = CollectionViewSource.GetDefaultView(_webPublicationRows);
        _webPublicationsView.Filter = FilterWebPublication;
        WebPublicationsGrid.ItemsSource = _webPublicationsView;
        RefreshWebPlatformList();
        UpdateWebPublicationToolbarStatus();
        UpdateWebPublishingUacBanner();
    }

    private void RefreshWebPlatformList()
    {
        _webPlatformInstallations = _webPlatformDiscoveryService.Discover();
    }

    private async void RefreshWebPublicationsButton_Click(object sender, RoutedEventArgs e) =>
        await RefreshWebPublicationsAsync(useElevation: ProcessElevationService.IsElevated());

    private async void RefreshWebPublicationsWithUacButton_Click(object sender, RoutedEventArgs e) =>
        await RefreshWebPublicationsAsync(useElevation: true);

    private async Task RefreshWebPublicationsAsync(bool useElevation)
    {
        if (_webPublicationsLoading)
        {
            return;
        }

        _webPublicationsLoading = true;
        WebPublishingTab.IsEnabled = false;
        _viewModel.SetStatus("Читаются публикации и пулы локального IIS...");
        try
        {
            RefreshWebPlatformList();
            var drafts = _webPublicationRows
                .Where(row => !row.Publication.IsExisting)
                .ToList();
            _webPublicationSnapshot = useElevation
                ? await _webPublicationCoordinator.DiscoverAsync()
                : await _webPublicationCoordinator.DiscoverWithCurrentPermissionsAsync();
            foreach (var row in _webPublicationRows)
            {
                row.PropertyChanged -= WebPublicationRow_PropertyChanged;
            }
            _webPublicationRows.Clear();
            foreach (var publication in _webPublicationSnapshot.Publications.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase))
            {
                AddWebPublicationRow(new WebPublicationRow(publication, FindInstalledPlatform(publication)));
            }

            foreach (var draft in drafts.Where(draft => !_webPublicationRows.Any(row =>
                         string.Equals(row.Name, draft.Name, StringComparison.OrdinalIgnoreCase))))
            {
                AddWebPublicationRow(draft);
            }

            _webPublicationsLoaded = true;
            _webPublicationsRequireElevation = false;
            _webPublicationsView?.Refresh();
            UpdateWebPublicationPlanStatus();
            var warnings = _webPublicationSnapshot.Warnings.Count;
            _viewModel.SetStatus($"IIS прочитан: публикаций 1С — {_webPublicationRows.Count}, пулов — {_webPublicationSnapshot.ApplicationPools.Count}, предупреждений — {warnings}.");
        }
        catch (OperationCanceledException)
        {
            _viewModel.SetStatus("Чтение IIS отменено пользователем.");
        }
        catch (Exception exception)
        {
            if (!useElevation && !ProcessElevationService.IsElevated() && exception is InvalidOperationException)
            {
                _webPublicationsRequireElevation = true;
                _viewModel.SetStatus("Для чтения конфигурации локального IIS требуются права администратора.");
            }
            else
            {
                MessageBox.Show(this, exception.Message, "Веб-публикации IIS", MessageBoxButton.OK, MessageBoxImage.Warning);
                _viewModel.SetStatus("Не удалось прочитать публикации IIS.");
            }
        }
        finally
        {
            WebPublishingTab.IsEnabled = true;
            _webPublicationsLoading = false;
            UpdateWebPublishingUacBanner();
            UpdateWebPublicationToolbarStatus();
        }
    }

    private void AddWebPublicationRow(WebPublicationRow row)
    {
        row.PropertyChanged += WebPublicationRow_PropertyChanged;
        _webPublicationRows.Add(row);
    }

    private bool FilterWebPublication(object item) =>
        item is WebPublicationRow row && MatchesSearch(
            WebPublicationsSearchTextBox?.Text,
            row.Name,
            row.Platform,
            row.ApplicationPoolDisplay,
            row.Directory,
            row.HealthCheckUrl,
            row.Status);

    private void WebPublicationsSearchTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _webPublicationsView?.Refresh();
        UpdateWebPublicationToolbarStatus();
    }

    private void SelectAllWebPublicationsButton_Click(object sender, RoutedEventArgs e)
    {
        WebPublicationsGrid.SelectAll();
        foreach (var row in _webPublicationsView?.Cast<WebPublicationRow>() ?? [])
        {
            row.IsSelected = true;
        }

        UpdateWebPublicationPlanStatus();
    }

    private void ClearWebPublicationsSelectionButton_Click(object sender, RoutedEventArgs e)
    {
        WebPublicationsGrid.UnselectAll();
        foreach (var row in _webPublicationRows)
        {
            row.IsSelected = false;
        }

        UpdateWebPublicationPlanStatus();
    }

    private void UpdateWebPublicationToolbarStatus()
    {
        if (WebPublicationsCountTextBlock is null)
        {
            return;
        }

        var shown = _webPublicationsView?.Cast<object>().Count() ?? 0;
        var selected = _webPublicationRows.Count(row => row.IsSelected);
        WebPublicationsCountTextBlock.Text = $"Показано: {shown} · Выбрано: {selected}";
    }

    private void UpdateWebPublishingUacBanner()
    {
        if (WebPublishingUacBanner is null)
        {
            return;
        }

        WebPublishingUacBanner.Visibility =
            _webPublicationsRequireElevation && !ProcessElevationService.IsElevated()
                ? Visibility.Visible
                : Visibility.Collapsed;
    }

    private void WebPublicationRow_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!_syncingWebPublicationSelection &&
            e.PropertyName is (nameof(WebPublicationRow.IsSelected) or nameof(WebPublicationRow.TargetPlatform) or nameof(WebPublicationRow.Publication)))
        {
            UpdateWebPublicationPlanStatus();
        }
    }

    private void WebPublicationsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        _syncingWebPublicationSelection = true;
        try
        {
            foreach (var row in e.RemovedItems.OfType<WebPublicationRow>())
            {
                row.IsSelected = false;
            }

            foreach (var row in e.AddedItems.OfType<WebPublicationRow>())
            {
                row.IsSelected = true;
            }
        }
        finally
        {
            _syncingWebPublicationSelection = false;
        }

        UpdateWebPublicationPlanStatus();
    }

    private void UpdateWebPublicationPlanStatus()
    {
        if (WebPublicationSummaryTextBlock is null)
        {
            return;
        }

        var selected = _webPublicationRows.Where(row => row.IsSelected).ToList();
        var plan = BuildWebPublicationPlan(selected);
        foreach (var row in _webPublicationRows)
        {
            if (!row.IsSelected)
            {
                row.Status = row.DefaultStatus;
                continue;
            }

            var item = plan.Items.FirstOrDefault(candidate => ReferenceEquals(candidate.Publication, row.Publication));
            var firstItemError = item?.Issues.FirstOrDefault(issue =>
                issue.Severity == WebPublicationIssueSeverity.Error)?.Message;
            if (!string.IsNullOrWhiteSpace(firstItemError))
            {
                row.Status = $"Заблокирована · {firstItemError}";
            }
            else if (item?.Issues.Any(issue => issue.Severity == WebPublicationIssueSeverity.Warning) == true)
            {
                row.Status = "Выбрана · есть предупреждения";
            }
            else if (!row.Publication.IsExisting)
            {
                row.Status = "Черновик · готов к созданию";
            }
            else if (item?.Issues.Any(issue => issue.Code == "AlreadyTargetVersion") == true)
            {
                row.Status = "Выбрана · повторная публикация";
            }
            else
            {
                row.Status = "Выбрана · готова к обновлению";
            }
        }

        var errors = plan.GlobalIssues.Count(issue => issue.Severity == WebPublicationIssueSeverity.Error) +
                     plan.Items.Sum(item => item.Issues.Count(issue => issue.Severity == WebPublicationIssueSeverity.Error));
        var firstError = plan.GlobalIssues
            .Concat(plan.Items.SelectMany(item => item.Issues))
            .FirstOrDefault(issue => issue.Severity == WebPublicationIssueSeverity.Error)?.Message;
        WebPublicationSummaryTextBlock.Text =
            $"Выбрано: {selected.Count} · создать: {selected.Count(row => !row.Publication.IsExisting)} · " +
            $"переопубликовать: {selected.Count(row => row.Publication.IsExisting)} · ошибок проверки: {errors}" +
            (string.IsNullOrWhiteSpace(firstError) ? string.Empty : $" · {firstError}") +
            ". Ctrl и Shift расширяют выбор.";
        UpdateWebPublicationToolbarStatus();
    }

    private void NewWebPublicationButton_Click(object sender, RoutedEventArgs e)
    {
        if (_webPublicationSnapshot is null)
        {
            MessageBox.Show(this, "Сначала обновите данные из IIS.", "Новая веб-публикация", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (_webPlatformInstallations.Count == 0)
        {
            MessageBox.Show(this, "На компьютере не найдена платформа 1С с webinst.exe.", "Новая веб-публикация", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var sources = GetActiveUserWebPublicationSources();
        if (sources.Count == 0)
        {
            MessageBox.Show(
                this,
                "В списке баз текущего пользователя Windows нет серверных или файловых баз.",
                "Новая веб-публикация",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }
        var dialog = new NewWebPublicationWindow(
            sources,
            _webPublicationSnapshot.Sites,
            _webPublicationSnapshot.ApplicationPools,
            _webPlatformInstallations)
        {
            Owner = this
        };
        if (dialog.ShowDialog() != true || dialog.Publication is null)
        {
            return;
        }

        if (_webPublicationRows.Any(row => string.Equals(row.Name, dialog.Publication.Name, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "Публикация с таким именем уже есть в списке.", "Новая веб-публикация", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var row = new WebPublicationRow(dialog.Publication, dialog.TargetPlatform) { IsSelected = true };
        AddWebPublicationRow(row);
        UpdateWebPublicationPlanStatus();
        WebPublicationsGrid.ScrollIntoView(row);
    }

    private List<WebPublicationSourceItem> GetActiveUserWebPublicationSources()
    {
        var activeProfilePath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var activeProfile = _viewModel.UserProfiles.FirstOrDefault(profile =>
            string.Equals(profile.ProfilePath, activeProfilePath, StringComparison.OrdinalIgnoreCase));
        var activeSections = activeProfile is not null && File.Exists(activeProfile.IbasesPath)
            ? _parserService.ParseAllSections(activeProfile.IbasesPath)
            : [];
        return activeSections
            .Where(IsPublishableInfobase)
            .Select(source => new WebPublicationSourceItem(source, $"текущий пользователь {Environment.UserName}"))
            .GroupBy(source => GetWebPublicationSourceKey(source.Section), StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(source => source.Section.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static bool IsPublishableInfobase(IbaseSection source) =>
        source.ConnectType is IbaseConnectType.Server or IbaseConnectType.File;

    private static string GetWebPublicationSourceKey(IbaseSection source) => source.ConnectType switch
    {
        IbaseConnectType.Server => $"server|{source.Server.Trim()}|{source.Ref.Trim()}",
        IbaseConnectType.File => $"file|{source.ConnectValue.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)}",
        _ => $"other|{source.Name}|{source.ConnectValue}"
    };

    private OneCPlatformInstallation? FindInstalledPlatform(IisWebPublication publication) =>
        _webPlatformInstallations.FirstOrDefault(platform =>
            platform.Architecture == publication.CurrentArchitecture &&
            string.Equals(platform.Version, publication.CurrentPlatformVersion, StringComparison.OrdinalIgnoreCase)) ??
        _webPlatformInstallations.FirstOrDefault(platform => platform.Architecture == publication.CurrentArchitecture);

    private WebPublicationPlan BuildWebPublicationPlan(IReadOnlyList<WebPublicationRow> rows)
    {
        var globalIssues = new List<WebPublicationIssue>();
        if (rows.Count == 0)
        {
            globalIssues.Add(new WebPublicationIssue(WebPublicationIssueSeverity.Error, "NoPublications", "Не выбраны публикации для операции."));
        }

        var items = new List<WebPublicationPlanItem>();
        foreach (var row in rows)
        {
            var single = _webPublicationPlanService.Build(
                [row.Publication],
                _webPublicationSnapshot?.ApplicationPools ?? [],
                row.TargetPlatform,
                _webPublicationSnapshot?.Sites);
            items.AddRange(single.Items);
            globalIssues.AddRange(single.GlobalIssues.Where(issue => issue.Code != "NoPublications"));
        }

        return new WebPublicationPlan(null, items, globalIssues);
    }

    private void EditWebPublicationButton_Click(object sender, RoutedEventArgs e)
    {
        var rows = GetSelectedWebPublicationRows();
        if (rows.Count == 0)
        {
            MessageBox.Show(this, "Выберите публикацию для редактирования.", "Веб-публикации IIS", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (_webPublicationSnapshot is null)
        {
            return;
        }

        if (rows.Count > 1)
        {
            EditWebPublicationsInBulk(rows);
            return;
        }

        var row = rows[0];
        var sources = GetActiveUserWebPublicationSources().ToList();
        EnsureCurrentConnectionSource(sources, row.Publication);
        var dialog = new NewWebPublicationWindow(
            sources,
            _webPublicationSnapshot.Sites,
            _webPublicationSnapshot.ApplicationPools,
            _webPlatformInstallations,
            row.Publication,
            row.TargetPlatform)
        {
            Owner = this
        };
        if (dialog.ShowDialog() != true || dialog.Publication is null || dialog.TargetPlatform is null)
        {
            return;
        }

        row.Publication = dialog.Publication;
        row.TargetPlatform = dialog.TargetPlatform;
        row.Status = row.Publication.IsExisting ? "Изменена · ожидает применения" : "Черновик · изменён";
        UpdateWebPublicationPlanStatus();
    }

    private void EditWebPublicationsInBulk(IReadOnlyList<WebPublicationRow> rows)
    {
        if (_webPublicationSnapshot is null)
        {
            return;
        }

        var dialog = new BulkEditWebPublicationsWindow(
            rows.Count,
            _webPlatformInstallations,
            _webPublicationSnapshot.ApplicationPools)
        {
            Owner = this
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        foreach (var row in rows)
        {
            if (dialog.TargetPlatform is not null)
            {
                row.TargetPlatform = dialog.TargetPlatform;
            }

            if (dialog.ApplicationPool is not null)
            {
                row.Publication = row.Publication with { ApplicationPool = dialog.ApplicationPool.Name };
            }

            row.Status = row.Publication.IsExisting
                ? "Изменена массово · ожидает применения"
                : "Черновик · изменён массово";
        }

        UpdateWebPublicationPlanStatus();
    }

    private async void DeleteWebPublicationButton_Click(object sender, RoutedEventArgs e)
    {
        var rows = GetSelectedWebPublicationRows();
        if (rows.Count == 0)
        {
            MessageBox.Show(this, "Отметьте публикации для удаления.", "Веб-публикации IIS", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var drafts = rows.Where(row => !row.Publication.IsExisting).ToList();
        var existing = rows.Where(row => row.Publication.IsExisting).ToList();
        if (existing.Count > 0)
        {
            var preview = new DeleteWebPublicationsPreviewWindow(existing, drafts.Count) { Owner = this };
            if (preview.ShowDialog() != true)
            {
                UpdateWebPublicationPlanStatus();
                return;
            }

            var request = new WebPublicationExecutionRequest(
                1,
                existing.Select(row => new WebPublicationOperation(
                    WebPublicationOperationKind.Delete,
                    null,
                    row.Publication)).ToList(),
                AppPaths.WebPublicationBackupRoot,
                false);
            var result = await ExecuteWebPublicationRequestAsync(existing, request, "Удаление публикаций из IIS...");
            foreach (var row in existing.Where(row => result?.Items.Any(item =>
                         item.OperationKind == WebPublicationOperationKind.Delete && item.Success &&
                         string.Equals(item.Name, row.Name, StringComparison.OrdinalIgnoreCase)) == true).ToList())
            {
                row.PropertyChanged -= WebPublicationRow_PropertyChanged;
                _webPublicationRows.Remove(row);
            }
        }

        foreach (var draft in drafts)
        {
            draft.PropertyChanged -= WebPublicationRow_PropertyChanged;
            _webPublicationRows.Remove(draft);
        }

        UpdateWebPublicationPlanStatus();
        if (drafts.Count > 0)
        {
            _viewModel.SetStatus($"Удалено черновиков: {drafts.Count}.");
        }
    }

    private List<WebPublicationRow> GetSelectedWebPublicationRows()
    {
        return _webPublicationRows.Where(row => row.IsSelected).ToList();
    }

    private static void EnsureCurrentConnectionSource(
        List<WebPublicationSourceItem> sources,
        IisWebPublication publication)
    {
        if (sources.Any(source => WebPublicationSecurity.RefersToSameInfobase(
                BuildSourceConnection(source.Section),
                publication.ConnectionString)))
        {
            return;
        }

        var synthetic = CreateSourceFromPublication(publication);
        if (synthetic is not null)
        {
            sources.Add(new WebPublicationSourceItem(synthetic, "текущая публикация IIS"));
        }
    }

    private static IbaseSection? CreateSourceFromPublication(IisWebPublication publication)
    {
        var values = publication.ConnectionString.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .Where(parts => parts.Length == 2)
            .ToDictionary(parts => parts[0].Trim(), parts => parts[1].Trim().Trim('"'), StringComparer.OrdinalIgnoreCase);
        if (values.TryGetValue("Srvr", out var server) && values.TryGetValue("Ref", out var reference))
        {
            return new IbaseSection { Name = publication.Name, ConnectType = IbaseConnectType.Server, Server = server, Ref = reference };
        }

        return values.TryGetValue("File", out var file)
            ? new IbaseSection { Name = publication.Name, ConnectType = IbaseConnectType.File, ConnectValue = file }
            : null;
    }

    private static string BuildSourceConnection(IbaseSection source) => source.ConnectType == IbaseConnectType.Server
        ? $"Srvr={source.Server};Ref={source.Ref};"
        : $"File={source.ConnectValue};";

    private async void PreviewWebPublicationsButton_Click(object sender, RoutedEventArgs e)
    {
        var selectedRows = _webPublicationRows.Where(row => row.IsSelected).ToList();
        var plan = BuildWebPublicationPlan(selectedRows);
        var preview = new WebPublicationPreviewWindow(plan, selectedRows) { Owner = this };
        if (preview.ShowDialog() != true || !plan.CanApply)
        {
            return;
        }

        var request = new WebPublicationExecutionRequest(
            1,
            selectedRows.Select(row => new WebPublicationOperation(
                WebPublicationOperationKind.Publish,
                row.TargetPlatform!,
                row.Publication)).ToList(),
            AppPaths.WebPublicationBackupRoot,
            RecycleWebPoolsCheckBox.IsChecked == true);
        await ExecuteWebPublicationRequestAsync(selectedRows, request, "Создание резервной копии и запуск webinst.exe...");
    }

    private async Task<WebPublicationExecutionResult?> ExecuteWebPublicationRequestAsync(
        IReadOnlyList<WebPublicationRow> selectedRows,
        WebPublicationExecutionRequest request,
        string progressText)
    {
        try
        {
            IsEnabled = false;
            WebPublishingBusyOverlay.Visibility = Visibility.Visible;
            WebPublishingBusyTextBlock.Text = progressText;
            _viewModel.SetStatus("Выполняется публикация через IIS...");
            var result = await _webPublicationCoordinator.ExecuteAsync(request);
            ApplyWebPublicationExecutionStatuses(selectedRows, result);
            var report = BuildWebPublicationResultReport(result);
            new TextReportWindow("Результат веб-публикации", report) { Owner = this }.ShowDialog();
            _viewModel.SetStatus(result.Success
                ? $"Веб-публикации успешно обработаны: {result.Items.Count}."
                : result.Items.Any(item => item.PublicationApplied)
                    ? "Публикация выполнена, но проверка результата не пройдена; откройте отчёт."
                    : "Веб-публикация не выполнена; откройте отчёт и резервную копию.");
            if (result.Items.Any(item => item.PublicationApplied))
            {
                _webPublicationsLoaded = false;
            }
            return result;
        }
        catch (OperationCanceledException)
        {
            _viewModel.SetStatus("Публикация отменена пользователем.");
            return null;
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, exception.Message, "Веб-публикации IIS", MessageBoxButton.OK, MessageBoxImage.Error);
            _viewModel.SetStatus("Веб-публикация не выполнена.");
            return null;
        }
        finally
        {
            WebPublishingBusyOverlay.Visibility = Visibility.Collapsed;
            IsEnabled = true;
        }
    }

    private static void ApplyWebPublicationExecutionStatuses(
        IReadOnlyList<WebPublicationRow> selectedRows,
        WebPublicationExecutionResult executionResult)
    {
        foreach (var row in selectedRows)
        {
            var item = executionResult.Items.FirstOrDefault(result =>
                string.Equals(result.Name, row.Name, StringComparison.OrdinalIgnoreCase));
            if (item is null)
            {
                row.Status = "Не запускалась · пакет остановлен ранее";
                continue;
            }

            if (item.OperationKind == WebPublicationOperationKind.Publish && item.PublicationApplied)
            {
                var targetPlatform = row.TargetPlatform;
                row.Publication = row.Publication with
                {
                    IisApplication = string.IsNullOrWhiteSpace(row.Publication.IisApplication)
                        ? $"{row.Publication.SiteName}/{row.Publication.Name}"
                        : row.Publication.IisApplication,
                    DescriptorPath = string.IsNullOrWhiteSpace(row.Publication.DescriptorPath)
                        ? Path.Combine(row.Publication.Directory, "default.vrd")
                        : row.Publication.DescriptorPath,
                    CurrentPlatformVersion = targetPlatform?.Version ?? row.Publication.CurrentPlatformVersion,
                    CurrentArchitecture = targetPlatform?.Architecture ?? row.Publication.CurrentArchitecture,
                    WsIsapiPath = targetPlatform is null
                        ? row.Publication.WsIsapiPath
                        : Path.Combine(Path.GetDirectoryName(targetPlatform.WebinstPath) ?? string.Empty, "wsisapi.dll"),
                    IsExisting = true
                };
                row.AcceptAppliedState();
            }

            row.IsSelected = false;
            row.Status = item.OperationKind == WebPublicationOperationKind.Delete && item.Success
                ? "Удалена из IIS"
                : item.Success
                ? "Опубликована · проверка пройдена"
                : item.PublicationApplied && item.HttpStatusCode is not null
                    ? $"Опубликована · HTTP {item.HttpStatusCode}, требуется проверка"
                    : item.PublicationApplied
                        ? "Опубликована · проверка результата не пройдена"
                        : "Не опубликована · ошибка выполнения";
        }
    }

    private static string BuildWebPublicationResultReport(WebPublicationExecutionResult result)
    {
        var report = new StringBuilder();
        var appliedWithErrors = result.Items.Any(item => item.PublicationApplied && !item.Success);
        var containsDeletion = result.Items.Any(item => item.OperationKind == WebPublicationOperationKind.Delete);
        report.AppendLine(result.Success
            ? containsDeletion ? "Удаление завершено успешно." : "Операция завершена успешно."
            : appliedWithErrors
                ? "Публикация выполнена, но проверка результата выявила ошибку."
                : "Публикация не выполнена.");
        report.AppendLine($"Резервная копия: {result.BackupDirectory}");
        report.AppendLine($"Резервная копия IIS: {result.IisBackupName}");
        if (!string.IsNullOrWhiteSpace(result.FatalError))
        {
            report.AppendLine($"Пакет остановлен: {result.FatalError}");
        }

        report.AppendLine();
        foreach (var item in result.Items)
        {
            var outcome = item.OperationKind == WebPublicationOperationKind.Delete && item.Success
                ? "удалено"
                : item.Success
                ? "успешно"
                : item.PublicationApplied ? "опубликовано, требуется проверка" : "не опубликовано";
            report.AppendLine($"{item.Name}: {outcome} — {item.Message}");
            if (item.HttpStatusCode is not null)
            {
                report.AppendLine($"  HTTP: {item.HttpStatusCode}");
            }
            foreach (var missing in item.MissingDescriptorParts)
            {
                report.AppendLine($"  Исчезло из default.vrd: {missing}");
            }
        }

        return report.ToString();
    }

}

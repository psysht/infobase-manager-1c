using System.Collections.ObjectModel;
using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Wpf.Infrastructure;

namespace InfobaseManager1C.Wpf.Models;

public sealed class OperationPreviewDetails : ObservableObject
{
    private string _title = string.Empty;
    private string _summary = string.Empty;
    private bool _allowSelection;
    private bool _showCreateMissingFiles;
    private bool _createMissingFiles;
    private bool _isResultMode;
    private string _missingFilesHint = string.Empty;
    private bool _showSyncOptions;
    private bool _showBackupOption;
    private bool _createBackup = true;
    private bool _syncUpdateName;
    private bool _updateExistingOnly;
    public string ReadSummary { get; init; } = string.Empty;
    public bool HasInaccessibleProfiles { get; init; }

    public bool UpdateExistingOnly
    {
        get => _updateExistingOnly;
        set => SetProperty(ref _updateExistingOnly, value);
    }
    private bool _syncUpdateConnection = true;
    private bool _syncUpdateAdditionalLines;

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    public string Summary
    {
        get => _summary;
        set => SetProperty(ref _summary, value);
    }

    public ObservableCollection<PreviewDiffRow> Rows { get; init; } = new();

    public InfobaseOperationKind PresetKind { get; init; }

    public bool AllowSelection
    {
        get => _allowSelection;
        set => SetProperty(ref _allowSelection, value);
    }

    public bool ShowCreateMissingFiles
    {
        get => _showCreateMissingFiles;
        set => SetProperty(ref _showCreateMissingFiles, value);
    }

    public string MissingFilesHint
    {
        get => _missingFilesHint;
        set => SetProperty(ref _missingFilesHint, value);
    }

    public bool CreateMissingFiles
    {
        get => _createMissingFiles;
        set => SetProperty(ref _createMissingFiles, value);
    }

    public bool IsResultMode
    {
        get => _isResultMode;
        set => SetProperty(ref _isResultMode, value);
    }

    public bool ShowSyncOptions
    {
        get => _showSyncOptions;
        set => SetProperty(ref _showSyncOptions, value);
    }

    public bool ShowBackupOption
    {
        get => _showBackupOption;
        set => SetProperty(ref _showBackupOption, value);
    }

    public bool CreateBackup
    {
        get => _createBackup;
        set => SetProperty(ref _createBackup, value);
    }

    public bool SyncUpdateName
    {
        get => _syncUpdateName;
        set => SetProperty(ref _syncUpdateName, value);
    }

    public bool SyncUpdateConnection
    {
        get => _syncUpdateConnection;
        set => SetProperty(ref _syncUpdateConnection, value);
    }

    public bool SyncUpdateAdditionalLines
    {
        get => _syncUpdateAdditionalLines;
        set => SetProperty(ref _syncUpdateAdditionalLines, value);
    }
}

using System.Collections.ObjectModel;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.ViewModels;

public sealed partial class MainWindowViewModel
{
    public ObservableCollection<IbaseSection> ServerBases { get; }
    public ObservableCollection<IbaseSection> AddableBases { get; }
    public ObservableCollection<IbaseSection> TemplateSections { get; }
    public ObservableCollection<WindowsProfileItem> UserProfiles { get; }
    public ObservableCollection<IbaseSection> UserProfileSections { get; }

    public string SourcePath
    {
        get => _sourcePath;
        private set => SetProperty(ref _sourcePath, value);
    }

    public string TargetRef
    {
        get => _targetRef;
        set => SetProperty(ref _targetRef, value);
    }

    public string NewServer
    {
        get => _newServer;
        set => SetProperty(ref _newServer, value);
    }

    public bool ApplyServerToAllProfiles
    {
        get => _applyServerToAllProfiles;
        set => SetProperty(ref _applyServerToAllProfiles, value);
    }

    public bool AddBasesToAllProfiles
    {
        get => _addBasesToAllProfiles;
        set => SetProperty(ref _addBasesToAllProfiles, value);
    }

    public bool SyncUpdateName
    {
        get => _syncUpdateName;
        set => SetProperty(ref _syncUpdateName, value);
    }

    public bool SyncUpdateRef
    {
        get => _syncUpdateRef;
        set => SetProperty(ref _syncUpdateRef, value);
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

    public WindowsProfileItem? SelectedUserProfile
    {
        get => _selectedUserProfile;
        set
        {
            if (SetProperty(ref _selectedUserProfile, value))
            {
                RaisePropertyChanged(nameof(SelectedUserProfileFileStatus));
                RaisePropertyChanged(nameof(SelectedUserProfilePath));
                LoadSelectedUserProfileSections();
            }
        }
    }

    public string SelectedUserProfileFileStatus => SelectedUserProfile?.FileStatusLabel ?? "Пользователь не выбран";
    public string SelectedUserProfilePath => SelectedUserProfile?.IbasesPath ?? string.Empty;

    public string TemplateName
    {
        get => _templateName;
        set
        {
            if (SetProperty(ref _templateName, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public IbaseConnectType TemplateConnectType
    {
        get => _templateConnectType;
        set
        {
            if (SetProperty(ref _templateConnectType, value))
            {
                RaisePropertyChanged(nameof(IsTemplateServerSelected));
                RaisePropertyChanged(nameof(IsTemplateFileSelected));
                RaisePropertyChanged(nameof(IsTemplateWebSelected));
                RaisePropertyChanged(nameof(IsTemplateOtherSelected));
                RaisePropertyChanged(nameof(TemplateTypeHint));
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplateServer
    {
        get => _templateServer;
        set
        {
            if (SetProperty(ref _templateServer, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplateRef
    {
        get => _templateRef;
        set
        {
            if (SetProperty(ref _templateRef, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplateFilePath
    {
        get => _templateFilePath;
        set
        {
            if (SetProperty(ref _templateFilePath, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplateWebUrl
    {
        get => _templateWebUrl;
        set
        {
            if (SetProperty(ref _templateWebUrl, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplateAdditionalBody
    {
        get => _templateAdditionalBody;
        set
        {
            if (SetProperty(ref _templateAdditionalBody, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplateRawBody
    {
        get => _templateRawBody;
        set
        {
            if (SetProperty(ref _templateRawBody, value))
            {
                RefreshTemplatePreview();
            }
        }
    }

    public string TemplatePreviewBody
    {
        get => _templatePreviewBody;
        private set => SetProperty(ref _templatePreviewBody, value);
    }

    public bool IsTemplateServerSelected => TemplateConnectType == IbaseConnectType.Server;
    public bool IsTemplateFileSelected => TemplateConnectType == IbaseConnectType.File;
    public bool IsTemplateWebSelected => TemplateConnectType == IbaseConnectType.Web;
    public bool IsTemplateOtherSelected => TemplateConnectType == IbaseConnectType.Other;
    public bool HasTemplateSelection => _selectedTemplateSection is not null;

    public string TemplateTypeHint => TemplateConnectType switch
    {
        IbaseConnectType.Server => "Заполните кластер серверов и имя информационной базы. Остальные строки, например ID или Version, можно оставить в дополнительных строках.",
        IbaseConnectType.File => "Укажите каталог информационной базы. Путь можно ввести вручную, вставить или выбрать кнопкой справа.",
        IbaseConnectType.Web => "Укажите адрес информационной базы на web-сервере. Остальные параметры можно добавить ниже.",
        _ => "Для нестандартной записи можно редактировать тело блока целиком."
    };

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }
}

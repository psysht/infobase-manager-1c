using InfobaseManager1C.Wpf.Infrastructure;
using InfobaseManager1C.Wpf.Services;

namespace InfobaseManager1C.Wpf.Models;

public sealed class UserProfileSectionEditorModel : ObservableObject
{
    private readonly IbasesParserService _parserService;
    private string _name = string.Empty;
    private IbaseConnectType _connectType = IbaseConnectType.Server;
    private string _server = string.Empty;
    private string _reference = string.Empty;
    private string _filePath = string.Empty;
    private string _webUrl = string.Empty;
    private string _additionalBody = string.Empty;
    private string _rawBody = string.Empty;
    private string _previewBody = string.Empty;

    public UserProfileSectionEditorModel(IbasesParserService parserService, IbaseSection? source = null)
    {
        _parserService = parserService;

        if (source is not null)
        {
            _name = source.Name;
            _connectType = source.ConnectType;
            _server = source.Server;
            _reference = source.Ref;
            _filePath = source.ConnectType == IbaseConnectType.File ? source.ConnectValue : string.Empty;
            _webUrl = source.ConnectType == IbaseConnectType.Web ? source.ConnectValue : string.Empty;
            _additionalBody = _parserService.ExtractAdditionalBody(source.Body);
            _rawBody = source.Body;
        }

        RefreshPreview();
    }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
            {
                RefreshPreview();
            }
        }
    }

    public IbaseConnectType ConnectType
    {
        get => _connectType;
        set
        {
            if (SetProperty(ref _connectType, value))
            {
                RaisePropertyChanged(nameof(IsServerSelected));
                RaisePropertyChanged(nameof(IsFileSelected));
                RaisePropertyChanged(nameof(IsWebSelected));
                RaisePropertyChanged(nameof(IsOtherSelected));
                RaisePropertyChanged(nameof(TypeHint));
                RefreshPreview();
            }
        }
    }

    public string Server
    {
        get => _server;
        set
        {
            if (SetProperty(ref _server, value))
            {
                RefreshPreview();
            }
        }
    }

    public string Reference
    {
        get => _reference;
        set
        {
            if (SetProperty(ref _reference, value))
            {
                RefreshPreview();
            }
        }
    }

    public string FilePath
    {
        get => _filePath;
        set
        {
            if (SetProperty(ref _filePath, value))
            {
                RefreshPreview();
            }
        }
    }

    public string WebUrl
    {
        get => _webUrl;
        set
        {
            if (SetProperty(ref _webUrl, value))
            {
                RefreshPreview();
            }
        }
    }

    public string AdditionalBody
    {
        get => _additionalBody;
        set
        {
            if (SetProperty(ref _additionalBody, value))
            {
                RefreshPreview();
            }
        }
    }

    public string RawBody
    {
        get => _rawBody;
        set
        {
            if (SetProperty(ref _rawBody, value))
            {
                RefreshPreview();
            }
        }
    }

    public string PreviewBody
    {
        get => _previewBody;
        private set => SetProperty(ref _previewBody, value);
    }

    public bool IsServerSelected => ConnectType == IbaseConnectType.Server;
    public bool IsFileSelected => ConnectType == IbaseConnectType.File;
    public bool IsWebSelected => ConnectType == IbaseConnectType.Web;
    public bool IsOtherSelected => ConnectType == IbaseConnectType.Other;

    public string TypeHint => ConnectType switch
    {
        IbaseConnectType.Server => "Укажите сервер и Ref. Дополнительные строки можно оставить ниже.",
        IbaseConnectType.File => "Укажите путь к каталогу файловой базы. Его можно ввести вручную или выбрать кнопкой.",
        IbaseConnectType.Web => "Укажите URL web-базы. Дополнительные строки можно оставить ниже.",
        _ => "Для нестандартной записи можно редактировать тело блока целиком."
    };

    public IbaseSection BuildSection()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            throw new InvalidOperationException("Введите имя базы.");
        }

        var body = _parserService.BuildBody(
            ConnectType,
            Server,
            Reference,
            FilePath,
            WebUrl,
            AdditionalBody,
            RawBody);

        return _parserService.CreateSection(Name.Trim(), body);
    }

    private void RefreshPreview()
    {
        PreviewBody = _parserService.BuildBodyPreview(
            ConnectType,
            Server,
            Reference,
            FilePath,
            WebUrl,
            AdditionalBody,
            RawBody);
    }
}

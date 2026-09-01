using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using InfobaseManager1C.Core.WebPublishing;
using InfobaseManager1C.Wpf.Models;
using MediaBrushes = System.Windows.Media.Brushes;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class NewWebPublicationWindow : Window
{
    private readonly IReadOnlyList<IisApplicationPoolInfo> _pools;
    private readonly IisWebPublication? _originalPublication;

    public NewWebPublicationWindow(
        IReadOnlyList<WebPublicationSourceItem> sources,
        IReadOnlyList<IisSiteInfo> sites,
        IReadOnlyList<IisApplicationPoolInfo> pools,
        IReadOnlyList<OneCPlatformInstallation> platforms,
        IisWebPublication? publication = null,
        OneCPlatformInstallation? targetPlatform = null)
    {
        _pools = pools;
        _originalPublication = publication;
        InitializeComponent();
        NameTextBox.IsReadOnly = true;
        UrlTextBox.IsReadOnly = publication is null || !publication.IsExisting;
        SourceComboBox.ItemsSource = sources
            .Where(source => source.Section.ConnectType is IbaseConnectType.Server or IbaseConnectType.File)
            .ToList();
        SiteComboBox.ItemsSource = publication is null
            ? sites.Where(site => string.Equals(site.Name, "Default Web Site", StringComparison.OrdinalIgnoreCase)).ToList()
            : sites.ToList();
        PlatformComboBox.ItemsSource = platforms;
        PlatformComboBox.SelectedItem = targetPlatform ?? FindCurrentPlatform(platforms, publication);
        SiteComboBox.SelectedItem = sites.FirstOrDefault(site => string.Equals(
            site.Name,
            publication?.SiteName ?? "Default Web Site",
            StringComparison.OrdinalIgnoreCase));
        SourceComboBox.SelectedItem = FindSource(sources, publication?.ConnectionString);
        if (publication is null && SourceComboBox.SelectedItem is null && SourceComboBox.Items.Count > 0)
        {
            SourceComboBox.SelectedIndex = 0;
        }
        RefreshPools(publication?.ApplicationPool);

        if (publication is not null)
        {
            Title = publication.IsExisting ? "Редактирование веб-публикации 1С" : "Редактирование черновика публикации";
            DialogTitleTextBlock.Text = publication.IsExisting ? "Параметры существующей публикации" : "Параметры черновика";
            SaveButton.Content = "Сохранить";
            NameTextBox.Text = publication.Name;
            NameTextBox.IsReadOnly = publication.IsExisting;
            DirectoryTextBox.Text = publication.Directory;
            UrlTextBox.Text = publication.HealthCheckUrl;
        }
    }

    public IisWebPublication? Publication { get; private set; }
    public OneCPlatformInstallation? TargetPlatform { get; private set; }

    private void PlatformComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        RefreshPools((PoolComboBox.SelectedItem as IisApplicationPoolInfo)?.Name ?? _originalPublication?.ApplicationPool);
        PoolComboBox_SelectionChanged(sender, e);
    }

    private void PoolComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (PoolCompatibilityTextBlock is null)
        {
            return;
        }

        if (PoolComboBox.SelectedItem is not IisApplicationPoolInfo pool)
        {
            PoolCompatibilityTextBlock.Text = "Выберите пул IIS.";
            PoolCompatibilityTextBlock.Foreground = MediaBrushes.DarkOrange;
            return;
        }

        if (PlatformComboBox.SelectedItem is not OneCPlatformInstallation targetPlatform)
        {
            PoolCompatibilityTextBlock.Text = "Выберите целевую платформу 1С.";
            PoolCompatibilityTextBlock.Foreground = MediaBrushes.DarkOrange;
            return;
        }

        if (pool.Architecture != targetPlatform.Architecture)
        {
            PoolCompatibilityTextBlock.Text =
                $"Несовместимо: пул {ArchitectureLabel(pool.Architecture)}, платформа {ArchitectureLabel(targetPlatform.Architecture)}.";
            PoolCompatibilityTextBlock.Foreground = MediaBrushes.Firebrick;
            return;
        }

        if (!string.Equals(pool.State, "Started", StringComparison.OrdinalIgnoreCase))
        {
            PoolCompatibilityTextBlock.Text = "Пул совместим по разрядности, но не запущен.";
            PoolCompatibilityTextBlock.Foreground = MediaBrushes.DarkOrange;
            return;
        }

        PoolCompatibilityTextBlock.Text = "Пул совместим с выбранной платформой.";
        PoolCompatibilityTextBlock.Foreground = MediaBrushes.ForestGreen;
    }

    private void SourceComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (SourceComboBox.SelectedItem is not WebPublicationSourceItem sourceItem)
        {
            return;
        }

        var source = sourceItem.Section;
        if (_originalPublication?.IsExisting != true)
        {
            NameTextBox.Text = BuildPublicationName(GetPublicationSourceName(source));
            UpdateDerivedFields();
        }
    }

    private void NameTextBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) =>
        UpdateDerivedFields();

    private void AddButton_Click(object sender, RoutedEventArgs e)
    {
        if (SourceComboBox.SelectedItem is not WebPublicationSourceItem sourceItem ||
            SiteComboBox.SelectedItem is not IisSiteInfo site ||
            PoolComboBox.SelectedItem is not IisApplicationPoolInfo pool ||
            PlatformComboBox.SelectedItem is not OneCPlatformInstallation targetPlatform)
        {
            MessageBox.Show(this, "Выберите базу, сайт IIS и совместимый пул приложений.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var source = sourceItem.Section;

        if (pool.Architecture != targetPlatform.Architecture)
        {
            MessageBox.Show(
                this,
                $"Публикация не добавлена. Пул '{pool.Name}' имеет разрядность {ArchitectureLabel(pool.Architecture)}, " +
                $"а выбранная платформа — {ArchitectureLabel(targetPlatform.Architecture)}. Выберите совместимый пул.",
                Title,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            PoolComboBox.Focus();
            return;
        }

        if (!string.Equals(pool.State, "Started", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, $"Публикация не добавлена: пул '{pool.Name}' не запущен.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            PoolComboBox.Focus();
            return;
        }

        var name = NameTextBox.Text.Trim();
        if (!Regex.IsMatch(name, "^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$"))
        {
            MessageBox.Show(this, "Имя должно содержать 1–64 латинских символа, цифры, точку, дефис или подчёркивание.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var connection = source.ConnectType == IbaseConnectType.Server
            ? $"Srvr={source.Server};Ref={source.Ref};"
            : $"File={source.ConnectValue};";
        Publication = new IisWebPublication(
            name,
            _originalPublication?.IisApplication ?? string.Empty,
            site.Name,
            _originalPublication?.ApplicationPath ?? $"/{name}",
            Path.GetFullPath(Environment.ExpandEnvironmentVariables(DirectoryTextBox.Text.Trim())),
            connection,
            _originalPublication?.DescriptorPath ?? string.Empty,
            UrlTextBox.Text.Trim(),
            pool.Name,
            _originalPublication?.CurrentPlatformVersion ?? string.Empty,
            _originalPublication?.CurrentArchitecture ?? targetPlatform.Architecture,
            _originalPublication?.WsIsapiPath ?? string.Empty,
            _originalPublication?.IsExisting ?? false,
            WebPublicationSecurity.ContainsForbiddenSecret(connection));
        TargetPlatform = targetPlatform;
        DialogResult = true;
    }

    private void UpdateDerivedFields()
    {
        if (DirectoryTextBox is null || UrlTextBox is null)
        {
            return;
        }

        if (_originalPublication?.IsExisting == true)
        {
            return;
        }

        var name = NameTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var siteRoot = (SiteComboBox.SelectedItem as IisSiteInfo)?.PhysicalPath;
        DirectoryTextBox.Text = Path.Combine(
            string.IsNullOrWhiteSpace(siteRoot)
                ? Path.Combine(Environment.GetEnvironmentVariable("SystemDrive") ?? "C:\\", "inetpub", "wwwroot")
                : siteRoot,
            name);
        if (_originalPublication is null || !_originalPublication.IsExisting)
        {
            UrlTextBox.Text = $"http://localhost/{name}/";
        }
    }

    private void RefreshPools(string? preferredPoolName)
    {
        var target = PlatformComboBox.SelectedItem as OneCPlatformInstallation;
        var ordered = _pools
            .OrderByDescending(pool => target is not null && pool.Architecture == target.Architecture)
            .ThenByDescending(pool => string.Equals(pool.State, "Started", StringComparison.OrdinalIgnoreCase))
            .ThenBy(pool => pool.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        PoolComboBox.ItemsSource = ordered;
        PoolComboBox.SelectedItem = ordered.FirstOrDefault(pool =>
                                        string.Equals(pool.Name, preferredPoolName, StringComparison.OrdinalIgnoreCase)) ??
                                    ordered.FirstOrDefault(pool => target is not null &&
                                        pool.Architecture == target.Architecture &&
                                        string.Equals(pool.State, "Started", StringComparison.OrdinalIgnoreCase));
    }

    private static OneCPlatformInstallation? FindCurrentPlatform(
        IReadOnlyList<OneCPlatformInstallation> platforms,
        IisWebPublication? publication) =>
        platforms.FirstOrDefault(platform => publication is not null &&
            platform.Architecture == publication.CurrentArchitecture &&
            string.Equals(platform.Version, publication.CurrentPlatformVersion, StringComparison.OrdinalIgnoreCase)) ??
        (platforms.Count > 0 ? platforms[0] : null);

    private static WebPublicationSourceItem? FindSource(
        IReadOnlyList<WebPublicationSourceItem> sources,
        string? connectionString) =>
        sources.FirstOrDefault(source => WebPublicationSecurity.RefersToSameInfobase(
            BuildConnectionString(source.Section),
            connectionString));

    private static string BuildConnectionString(IbaseSection source) => source.ConnectType == IbaseConnectType.Server
        ? $"Srvr={source.Server};Ref={source.Ref};"
        : $"File={source.ConnectValue};";

    private static string GetPublicationSourceName(IbaseSection source)
    {
        if (source.ConnectType == IbaseConnectType.Server && !string.IsNullOrWhiteSpace(source.Ref))
        {
            return source.Ref.Trim();
        }

        if (source.ConnectType == IbaseConnectType.File && !string.IsNullOrWhiteSpace(source.ConnectValue))
        {
            var path = Environment.ExpandEnvironmentVariables(source.ConnectValue.Trim().Trim('"'))
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var directoryName = Path.GetFileName(path);
            if (!string.IsNullOrWhiteSpace(directoryName))
            {
                return directoryName;
            }
        }

        return source.Name;
    }

    private static string BuildPublicationName(string sourceName)
    {
        if (Regex.IsMatch(sourceName, "^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$"))
        {
            return sourceName;
        }

        var transliterated = string.Concat(sourceName.Select(Transliterate));
        var normalized = Regex.Replace(transliterated, "[^A-Za-z0-9._-]+", "-").Trim('-', '.', '_');
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return "publication";
        }

        return normalized[..Math.Min(64, normalized.Length)].TrimEnd('-', '.', '_');
    }

    private static string Transliterate(char value) => char.ToLowerInvariant(value) switch
    {
        'а' => "a",
        'б' => "b",
        'в' => "v",
        'г' => "g",
        'д' => "d",
        'е' => "e",
        'ё' => "e",
        'ж' => "zh",
        'з' => "z",
        'и' => "i",
        'й' => "y",
        'к' => "k",
        'л' => "l",
        'м' => "m",
        'н' => "n",
        'о' => "o",
        'п' => "p",
        'р' => "r",
        'с' => "s",
        'т' => "t",
        'у' => "u",
        'ф' => "f",
        'х' => "h",
        'ц' => "ts",
        'ч' => "ch",
        'ш' => "sh",
        'щ' => "sch",
        'ъ' => "",
        'ы' => "y",
        'ь' => "",
        'э' => "e",
        'ю' => "yu",
        'я' => "ya",
        _ => value.ToString()
    };

    private static string ArchitectureLabel(OneCPlatformArchitecture architecture) =>
        architecture == OneCPlatformArchitecture.X86 ? "x86" : "x64";
}

using System.Windows;
using InfobaseManager1C.Core.WebPublishing;
using MediaBrushes = System.Windows.Media.Brushes;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class BulkEditWebPublicationsWindow : Window
{
    private readonly IReadOnlyList<IisApplicationPoolInfo> _pools;

    public BulkEditWebPublicationsWindow(
        int publicationCount,
        IReadOnlyList<OneCPlatformInstallation> platforms,
        IReadOnlyList<IisApplicationPoolInfo> pools)
    {
        _pools = pools;
        InitializeComponent();
        SelectionSummaryTextBlock.Text =
            $"Выбрано публикаций: {publicationCount}. Отметьте только параметры, которые нужно заменить во всех выбранных строках.";
        PlatformComboBox.ItemsSource = platforms;
        PoolComboBox.ItemsSource = OrderPools(null);
    }

    public OneCPlatformInstallation? TargetPlatform { get; private set; }
    public IisApplicationPoolInfo? ApplicationPool { get; private set; }

    private void BulkFieldCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        if (PlatformComboBox is null || PoolComboBox is null)
        {
            return;
        }

        PlatformComboBox.IsEnabled = ChangePlatformCheckBox.IsChecked == true;
        PoolComboBox.IsEnabled = ChangePoolCheckBox.IsChecked == true;
        UpdateCompatibility();
    }

    private void PlatformComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        var selectedPoolName = (PoolComboBox.SelectedItem as IisApplicationPoolInfo)?.Name;
        PoolComboBox.ItemsSource = OrderPools(PlatformComboBox.SelectedItem as OneCPlatformInstallation);
        PoolComboBox.SelectedItem = _pools.FirstOrDefault(pool =>
            string.Equals(pool.Name, selectedPoolName, StringComparison.OrdinalIgnoreCase));
        UpdateCompatibility();
    }

    private void PoolComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) =>
        UpdateCompatibility();

    private List<IisApplicationPoolInfo> OrderPools(OneCPlatformInstallation? platform) =>
        _pools
            .OrderByDescending(pool => platform is not null && pool.Architecture == platform.Architecture)
            .ThenByDescending(pool => string.Equals(pool.State, "Started", StringComparison.OrdinalIgnoreCase))
            .ThenBy(pool => pool.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    private void UpdateCompatibility()
    {
        if (CompatibilityTextBlock is null)
        {
            return;
        }

        if (ChangePoolCheckBox.IsChecked != true || PoolComboBox.SelectedItem is not IisApplicationPoolInfo pool)
        {
            CompatibilityTextBlock.Text = string.Empty;
            return;
        }

        if (!string.Equals(pool.State, "Started", StringComparison.OrdinalIgnoreCase))
        {
            CompatibilityTextBlock.Text = "Выбранный пул не запущен.";
            CompatibilityTextBlock.Foreground = MediaBrushes.Firebrick;
            return;
        }

        if (ChangePlatformCheckBox.IsChecked == true &&
            PlatformComboBox.SelectedItem is OneCPlatformInstallation platform &&
            pool.Architecture != platform.Architecture)
        {
            CompatibilityTextBlock.Text = "Разрядность выбранного пула не совпадает с выбранной платформой.";
            CompatibilityTextBlock.Foreground = MediaBrushes.Firebrick;
            return;
        }

        CompatibilityTextBlock.Text = "Предварительно совместимо. Каждая строка будет повторно проверена в предпросмотре.";
        CompatibilityTextBlock.Foreground = MediaBrushes.ForestGreen;
    }

    private void ApplyButton_Click(object sender, RoutedEventArgs e)
    {
        var changePlatform = ChangePlatformCheckBox.IsChecked == true;
        var changePool = ChangePoolCheckBox.IsChecked == true;
        if (!changePlatform && !changePool)
        {
            MessageBox.Show(this, "Отметьте хотя бы один параметр для изменения.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (changePlatform && PlatformComboBox.SelectedItem is not OneCPlatformInstallation)
        {
            MessageBox.Show(this, "Выберите платформу.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var selectedPool = PoolComboBox.SelectedItem as IisApplicationPoolInfo;
        if (changePool && selectedPool is null)
        {
            MessageBox.Show(this, "Выберите пул IIS.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        else if (changePool && !string.Equals(selectedPool!.State, "Started", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, $"Пул '{selectedPool.Name}' не запущен.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (changePlatform && changePool &&
            PlatformComboBox.SelectedItem is OneCPlatformInstallation selectedPlatform &&
            selectedPool is not null &&
            selectedPlatform.Architecture != selectedPool.Architecture)
        {
            MessageBox.Show(this, "Разрядность платформы и пула IIS не совпадает.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        TargetPlatform = changePlatform ? PlatformComboBox.SelectedItem as OneCPlatformInstallation : null;
        ApplicationPool = changePool ? PoolComboBox.SelectedItem as IisApplicationPoolInfo : null;
        DialogResult = true;
    }
}

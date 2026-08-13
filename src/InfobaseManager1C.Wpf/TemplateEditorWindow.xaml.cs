using System.Windows;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.ViewModels;
using Forms = System.Windows.Forms;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class TemplateEditorWindow : Window
{
    private readonly MainWindowViewModel _viewModel;

    public TemplateEditorWindow(MainWindowViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        DataContext = _viewModel;
    }

    private void TemplateServerType_Checked(object sender, RoutedEventArgs e)
    {
        _viewModel.TemplateConnectType = IbaseConnectType.Server;
    }

    private void TemplateFileType_Checked(object sender, RoutedEventArgs e)
    {
        _viewModel.TemplateConnectType = IbaseConnectType.File;
    }

    private void TemplateWebType_Checked(object sender, RoutedEventArgs e)
    {
        _viewModel.TemplateConnectType = IbaseConnectType.Web;
    }

    private void TemplateOtherType_Checked(object sender, RoutedEventArgs e)
    {
        _viewModel.TemplateConnectType = IbaseConnectType.Other;
    }

    private void BrowseTemplateFolderButton_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            Description = "Выберите папку файловой базы 1С",
            ShowNewFolderButton = false
        };

        if (!string.IsNullOrWhiteSpace(_viewModel.TemplateFilePath))
        {
            try
            {
                dialog.InitialDirectory = _viewModel.TemplateFilePath;
            }
            catch
            {
            }
        }

        if (dialog.ShowDialog() == Forms.DialogResult.OK)
        {
            _viewModel.TemplateFilePath = dialog.SelectedPath;
            _viewModel.SetStatus("Путь к файловой базе выбран.");
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _viewModel.SaveTemplateSection();
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка сохранения", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}

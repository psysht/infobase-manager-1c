using System.Windows;
using InfobaseManager1C.Wpf.Models;
using Forms = System.Windows.Forms;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class UserProfileSectionEditorWindow : Window
{
    private readonly UserProfileSectionEditorModel _model;

    public IbaseSection? ResultSection { get; private set; }

    public UserProfileSectionEditorWindow(UserProfileSectionEditorModel model)
    {
        _model = model;
        InitializeComponent();
        DataContext = _model;
    }

    private void ServerType_Checked(object sender, RoutedEventArgs e)
    {
        _model.ConnectType = IbaseConnectType.Server;
    }

    private void FileType_Checked(object sender, RoutedEventArgs e)
    {
        _model.ConnectType = IbaseConnectType.File;
    }

    private void WebType_Checked(object sender, RoutedEventArgs e)
    {
        _model.ConnectType = IbaseConnectType.Web;
    }

    private void OtherType_Checked(object sender, RoutedEventArgs e)
    {
        _model.ConnectType = IbaseConnectType.Other;
    }

    private void BrowseFolderButton_Click(object sender, RoutedEventArgs e)
    {
        using var dialog = new Forms.FolderBrowserDialog
        {
            Description = "Выберите папку файловой базы 1С",
            ShowNewFolderButton = false
        };

        if (!string.IsNullOrWhiteSpace(_model.FilePath))
        {
            try
            {
                dialog.InitialDirectory = _model.FilePath;
            }
            catch
            {
            }
        }

        if (dialog.ShowDialog() == Forms.DialogResult.OK)
        {
            _model.FilePath = dialog.SelectedPath;
        }
    }

    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            ResultSection = _model.BuildSection();
            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Сохранение базы пользователя", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}

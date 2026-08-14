using System.Windows;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf;

public partial class MainWindow
{
    private void UpdateAddSelectionSummary()
    {
        if (AddSelectionTextBlock is null || AddGrid is null)
        {
            return;
        }

        var selected = AddGrid.SelectedItems.Cast<IbaseSection>().ToList();
        if (DeleteBasesFromProfilesButton is not null)
        {
            DeleteBasesFromProfilesButton.IsEnabled = selected.Count > 0;
        }

        if (ManualDeleteSourceButton is not null)
        {
            ManualDeleteSourceButton.IsEnabled = selected.Count > 0;
        }

        if (ManualEditSourceButton is not null)
        {
            ManualEditSourceButton.IsEnabled = selected.Count == 1;
        }

        if (ManualDuplicateSourceButton is not null)
        {
            ManualDuplicateSourceButton.IsEnabled = selected.Count == 1;
        }

        var sourceLabel = _addSourceMode switch
        {
            AddSourceMode.ActiveProfile => "баз выбранного профиля Windows",
            AddSourceMode.Manual => "добавленных вручную баз",
            _ => "эталонного списка"
        };

        if (selected.Count == 0)
        {
            AddSelectionTextBlock.Text =
                $"Базы не выбраны. Выделите одну или несколько баз из {sourceLabel}, затем перейдите к выбору пользователей Windows.";
            return;
        }

        var previewNames = string.Join(", ", selected.Take(3).Select(item => item.Name));
        var suffix = selected.Count > 3 ? $" и еще {selected.Count - 3}" : string.Empty;
        AddSelectionTextBlock.Text =
            $"Выбрано баз: {selected.Count}. {previewNames}{suffix}. Следующий шаг — выбрать пользователей Windows и проверить изменения.";
    }

    private void UpdateProfilesSummary()
    {
        if (ProfilesSummaryTextBlock is null || ProfilesGrid is null)
        {
            return;
        }

        var selectedProfiles = ProfilesGrid.SelectedItems.Cast<WindowsProfileItem>().ToList();
        if (selectedProfiles.Count == 0)
        {
            ProfilesSummaryTextBlock.Text =
                "Состояние: профили не выбраны. Действие: выберите один или несколько профилей Windows.";
            return;
        }

        if (selectedProfiles.Count == 1)
        {
            var profile = selectedProfiles[0];
            ProfilesSummaryTextBlock.Text =
                $"Состояние: выбран профиль Windows '{profile.Name}'. Действие: ниже можно просматривать и менять его текущие базы.";
            return;
        }

        var names = string.Join(", ", selectedProfiles.Take(3).Select(item => item.Name));
        var suffix = selectedProfiles.Count > 3 ? $" и еще {selectedProfiles.Count - 3}" : string.Empty;
        ProfilesSummaryTextBlock.Text =
            $"Состояние: выбрано профилей Windows: {selectedProfiles.Count}. Список: {names}{suffix}. Действие: массовые операции применяются к этому набору профилей.";
    }

    private void UpdateUserProfileBasesSummary()
    {
        if (UserProfileBasesSummaryTextBlock is null || UserProfileBasesGrid is null)
        {
            return;
        }

        var hasSelectedFile = _viewModel.SelectedUserProfile?.HasIbasesFile == true;
        if (CreateUserIbasesButton is not null)
        {
            CreateUserIbasesButton.Visibility = _viewModel.SelectedUserProfile is not null && !hasSelectedFile
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        if (OpenUserIbasesButton is not null)
        {
            OpenUserIbasesButton.IsEnabled = hasSelectedFile;
        }

        if (UserBackupsButton is not null)
        {
            UserBackupsButton.IsEnabled = _viewModel.SelectedUserProfile is not null;
        }

        if (NewUserBaseButton is not null)
        {
            NewUserBaseButton.IsEnabled = hasSelectedFile;
        }

        if (AddTemplateToUserButton is not null)
        {
            AddTemplateToUserButton.IsEnabled = hasSelectedFile;
        }

        if (EditUserBaseButton is not null)
        {
            EditUserBaseButton.IsEnabled = hasSelectedFile && UserProfileBasesGrid.SelectedItems.Count == 1;
        }

        if (DeleteUserBaseButton is not null)
        {
            DeleteUserBaseButton.IsEnabled = hasSelectedFile && UserProfileBasesGrid.SelectedItems.Count > 0;
        }

        if (_viewModel.SelectedUserProfile is null)
        {
            UserProfileBasesSummaryTextBlock.Text =
                "Пользователь Windows не выбран. Выберите пользователя в поле сверху.";
            return;
        }

        if (!_viewModel.SelectedUserProfile.HasIbasesFile)
        {
            UserProfileBasesSummaryTextBlock.Text =
                $"У пользователя Windows '{_viewModel.SelectedUserProfile.Name}' нет файла ibases.v8i. Файл можно создать при массовом добавлении баз.";
            return;
        }

        var selected = UserProfileBasesGrid.SelectedItems.Cast<IbaseSection>().ToList();
        if (selected.Count == 0)
        {
            UserProfileBasesSummaryTextBlock.Text =
                $"Пользователь Windows: {_viewModel.SelectedUserProfile.Name}. Выберите базу для редактирования или удаления.";
            return;
        }

        if (selected.Count == 1)
        {
            UserProfileBasesSummaryTextBlock.Text =
                $"Пользователь Windows: {_viewModel.SelectedUserProfile.Name}. Выбрана база: {selected[0].Name}.";
            return;
        }

        var names = string.Join(", ", selected.Take(3).Select(item => item.Name));
        var suffix = selected.Count > 3 ? $" и еще {selected.Count - 3}" : string.Empty;
        UserProfileBasesSummaryTextBlock.Text =
            $"Пользователь Windows: {_viewModel.SelectedUserProfile.Name}. Выбрано баз: {selected.Count}. {names}{suffix}.";
    }

    private void UpdateOperationSummary()
    {
        if (GlobalInfoTextBlock is null || AddGrid is null || ProfilesGrid is null || UserProfileBasesGrid is null)
        {
            return;
        }

        var sourceName = _addSourceMode switch
        {
            AddSourceMode.ActiveProfile => "выбранный профиль Windows",
            AddSourceMode.Manual => "базы, добавленные вручную",
            _ => "эталонный список"
        };

        GlobalInfoTextBlock.Text =
            $"Источник: {sourceName}. Выбрано баз: {AddGrid.SelectedItems.Count}. Профилей Windows выбрано: {ProfilesGrid.SelectedItems.Count}. Баз выбранного профиля отмечено: {UserProfileBasesGrid.SelectedItems.Count}.";
    }

    private void UpdateTemplateActionSummary()
    {
        if (TemplateActionSummaryTextBlock is null || TemplateGrid is null)
        {
            return;
        }

        var selectedItems = TemplateGrid.SelectedItems.Cast<IbaseSection>().ToList();
        if (DeleteTemplateButton is not null)
        {
            DeleteTemplateButton.IsEnabled = selectedItems.Count > 0;
        }

        if (selectedItems.Count == 0)
        {
            TemplateActionSummaryTextBlock.Text =
                "Состояние: запись не выбрана. Действие: выберите запись для редактирования, создания копии или удаления.";
            return;
        }

        if (selectedItems.Count == 1)
        {
            var section = selectedItems[0];
            TemplateActionSummaryTextBlock.Text =
                $"Состояние: выбрана запись '{section.Name}'. Действие: можно редактировать, создать копию или удалить запись.";
            return;
        }

        var previewNames = string.Join(", ", selectedItems.Take(3).Select(item => item.Name));
        var suffix = selectedItems.Count > 3 ? $" и еще {selectedItems.Count - 3}" : string.Empty;
        TemplateActionSummaryTextBlock.Text =
            $"Состояние: выбрано записей: {selectedItems.Count}. Список: {previewNames}{suffix}.";
    }

    private static string BuildTemplateValidationMessage(TemplateValidationResult result)
    {
        var lines = new List<string>
        {
            "Проверка эталонного файла завершена.",
            string.Empty,
            $"Всего записей : {result.TotalSections}",
            $"Ошибок       : {result.ErrorsCount}",
            $"Предупреждений: {result.WarningsCount}"
        };

        if (result.ErrorsCount == 0 && result.WarningsCount == 0)
        {
            lines.Add(string.Empty);
            lines.Add("Проблем не найдено.");
            return string.Join(Environment.NewLine, lines);
        }

        if (result.ErrorsCount > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Ошибки:");
            lines.AddRange(result.Errors.Take(12).Select(item => $"- {item}"));
            if (result.ErrorsCount > 12)
            {
                lines.Add($"- ... и еще {result.ErrorsCount - 12}");
            }
        }

        if (result.WarningsCount > 0)
        {
            lines.Add(string.Empty);
            lines.Add("Предупреждения:");
            lines.AddRange(result.Warnings.Take(12).Select(item => $"- {item}"));
            if (result.WarningsCount > 12)
            {
                lines.Add($"- ... и еще {result.WarningsCount - 12}");
            }
        }

        return string.Join(Environment.NewLine, lines);
    }
}

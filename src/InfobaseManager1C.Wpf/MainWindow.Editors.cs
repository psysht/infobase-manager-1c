using System.Windows;
using InfobaseManager1C.Core.Maintenance;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Models;
using InfobaseManager1C.Wpf.Services;
using MessageBox = System.Windows.MessageBox;

namespace InfobaseManager1C.Wpf;

public partial class MainWindow
{
    private async void OpenUserProfileEditor(IbaseSection? sourceSection)
    {
        try
        {
            var editorModel = new UserProfileSectionEditorModel(_parserService, sourceSection);
            var editor = new UserProfileSectionEditorWindow(editorModel)
            {
                Owner = this
            };

            if (editor.ShowDialog() != true || editor.ResultSection is null)
            {
                return;
            }

            var operationName = sourceSection is null ? "Добавление базы" : "Сохранение изменений";
            var confirmation = new OperationConfirmationWindow(
                operationName,
                sourceSection is null
                    ? $"Добавить базу '{editor.ResultSection.Name}' выбранному пользователю Windows?"
                    : $"Сохранить изменения базы '{editor.ResultSection.Name}'?",
                sourceSection is null ? "Добавить" : "Сохранить")
            {
                Owner = this
            };

            if (confirmation.ShowDialog() != true)
            {
                return;
            }

            var profile = _viewModel.SelectedUserProfile ??
                          throw new InvalidOperationException("Выберите пользователя Windows.");
            var result = await ApplyProfileMutationAsync(new ProfileIbasesMutationRequest(
                profile.ProfilePath,
                ProfileIbasesMutationKind.Upsert,
                [IbaseSectionDomainAdapter.ToCoreSection(editor.ResultSection)],
                sourceSection is null ? null : [IbaseSectionDomainAdapter.ToCoreSection(sourceSection)],
                CreateBackup: confirmation.CreateBackup,
                ExpectedContentHash: _viewModel.SelectedUserProfileContentHash));
            var auditStatus = result.Added > 0
                ? "База добавлена"
                : result.Updated > 0
                    ? "База изменена"
                    : "Без изменений";
            AppendProfileAudit(
                sourceSection is null ? "Добавление базы пользователю" : "Изменение базы пользователя",
                profile.Name,
                [new OperationAuditDetail(
                    profile.Name,
                    editor.ResultSection.Name,
                    sourceSection is null ? "База отсутствует" : FormatSectionForAudit(sourceSection),
                    FormatSectionForAudit(editor.ResultSection),
                    auditStatus)],
                confirmation.CreateBackup);
            var backupPath = result.BackupPath;
            var backupMessage = confirmation.CreateBackup
                ? $"{Environment.NewLine}{Environment.NewLine}Резервная копия:{Environment.NewLine}{backupPath}"
                : $"{Environment.NewLine}{Environment.NewLine}Резервная копия не создавалась.";
            MessageBox.Show(
                $"Запись сохранена.{backupMessage}",
                "Базы пользователя Windows",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Базы пользователя Windows", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenManualSourceEditor(IbaseSection? sourceSection, bool saveAsNew = false)
    {
        try
        {
            var editorModel = new UserProfileSectionEditorModel(_parserService, sourceSection);
            var editor = new UserProfileSectionEditorWindow(editorModel)
            {
                Owner = this
            };

            if (editor.ShowDialog() != true || editor.ResultSection is null)
            {
                return;
            }

            var ignoredSection = saveAsNew ? null : sourceSection;
            if (ContainsManualDuplicate(editor.ResultSection, ignoredSection))
            {
                MessageBox.Show(
                    "Такая база уже добавлена вручную. Для серверных баз сравнение идет по Ref, для файловых по пути, для web-баз по URL.",
                    "Ручной источник",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            if (sourceSection is null || saveAsNew)
            {
                _manualSourceSections.Add(editor.ResultSection);
            }
            else
            {
                var index = _manualSourceSections.IndexOf(sourceSection);
                if (index >= 0)
                {
                    _manualSourceSections[index] = editor.ResultSection;
                }
            }

            SetAddSourceMode(AddSourceMode.Manual);
            AddGrid.SelectedItem = editor.ResultSection;
            AddGrid.ScrollIntoView(editor.ResultSection);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ручной источник", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void DeleteManualSourceSelection()
    {
        try
        {
            if (_addSourceMode != AddSourceMode.Manual)
            {
                return;
            }

            var selected = AddGrid.SelectedItems.Cast<IbaseSection>().ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show(
                    "Выберите хотя бы одну добавленную вручную базу для удаления.",
                    "Ручной источник",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                return;
            }

            var confirm = MessageBox.Show(
                $"Удалить выбранные базы, добавленные вручную?{Environment.NewLine}{Environment.NewLine}Записей: {selected.Count}",
                "Ручной источник",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (confirm != MessageBoxResult.Yes)
            {
                return;
            }

            foreach (var section in selected.ToList())
            {
                _manualSourceSections.Remove(section);
            }

            SetAddSourceMode(AddSourceMode.Manual);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ручной источник", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

}

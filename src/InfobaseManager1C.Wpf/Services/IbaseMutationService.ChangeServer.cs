using System.IO;
using InfobaseManager1C.Core.Security;
using InfobaseManager1C.Wpf.Models;

namespace InfobaseManager1C.Wpf.Services;

public sealed partial class IbaseMutationService
{
    private OperationResult ChangeServerForProfiles(
        string targetRef,
        string newServer,
        IEnumerable<DirectoryInfo> profiles,
        string scopeTitle,
        string logPrefix,
        string appDirectory)
    {
        var checkedCount = 0;
        var changed = 0;
        var alreadyOk = 0;
        var notFound = 0;
        var noFile = 0;
        var errors = 0;

        var changedUsers = new List<string>();
        var alreadyOkUsers = new List<string>();
        var notFoundUsers = new List<string>();
        var noFileUsers = new List<string>();
        var accessDeniedUsers = new List<string>();
        var errorUsers = new List<string>();

        foreach (var profile in profiles)
        {
            checkedCount++;
            var filePath = _profileService.GetIbasesPath(profile);

            try
            {
                if (!File.Exists(filePath))
                {
                    noFile++;
                    noFileUsers.Add(SensitiveDataRedactor.ProfileLabel(profile.Name));
                    continue;
                }

                var text = _parserService.ReadText(filePath, requireUnchangedSinceLastRead: true);
                var mutation = _textMutationService.ChangeServer(text, targetRef, newServer);
                if (mutation.WasFound && !mutation.HasChanges)
                {
                    alreadyOk++;
                    alreadyOkUsers.Add(SensitiveDataRedactor.ProfileLabel(profile.Name));
                    continue;
                }

                if (!mutation.WasFound)
                {
                    notFound++;
                    notFoundUsers.Add(SensitiveDataRedactor.ProfileLabel(profile.Name));
                    continue;
                }

                _parserService.SaveText(mutation.Content, filePath);
                changed++;
                changedUsers.Add(SensitiveDataRedactor.ProfileLabel(profile.Name));
            }
            catch (Exception ex)
            {
                errors++;
                errorUsers.Add($"{SensitiveDataRedactor.ProfileLabel(profile.Name)} - {SensitiveDataRedactor.ErrorMessage(ex.Message, profile.Name, profile.FullName)}");

                if (ex is UnauthorizedAccessException ||
                    ex.Message.Contains("access", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("доступ", StringComparison.OrdinalIgnoreCase))
                {
                    accessDeniedUsers.Add(SensitiveDataRedactor.ProfileLabel(profile.Name));
                }
            }
        }

        var logPath = WriteLog(
            appDirectory,
            logPrefix,
            new[]
            {
                "========== ПАРАМЕТРЫ ЗАПУСКА ==========",
                $"Дата/время          : {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                "Операция            : Смена сервера",
                $"Область применения  : {scopeTitle}",
                "Целевая база (Ref)  : <скрыто>",
                "Новый сервер (Srvr) : <скрыто>",
                string.Empty,
                "========== РЕЗУЛЬТАТ ==========",
                $"Проверено пользователей: {checkedCount}",
                $"Изменено            : {changed}",
                $"Уже корректно       : {alreadyOk}",
                $"База не найдена     : {notFound}",
                $"Нет файла           : {noFile}",
                $"Ошибок              : {errors}",
                string.Empty
            },
            ("===== ИЗМЕНЕНЫ =====", changedUsers),
            ("===== УЖЕ КОРРЕКТНО =====", alreadyOkUsers),
            ("===== БАЗА НЕ НАЙДЕНА =====", notFoundUsers),
            ("===== НЕТ ФАЙЛА =====", noFileUsers),
            ("===== НЕТ ДОСТУПА =====", accessDeniedUsers),
            ("===== ОШИБКИ (КРАТКО) =====", errorUsers));

        return new OperationResult
        {
            Checked = checkedCount,
            Changed = changed,
            AlreadyOk = alreadyOk,
            NotFound = notFound,
            NoFile = noFile,
            Errors = errors,
            LogPath = logPath
        };
    }

    private OperationPreviewResult PreviewChangeServerForProfiles(
        string targetRef,
        string newServer,
        IEnumerable<DirectoryInfo> profiles)
    {
        var checkedCount = 0;
        var willChange = 0;
        var alreadyOk = 0;
        var notFound = 0;
        var noFile = 0;
        var errors = 0;
        var changeTargets = new List<string>();

        foreach (var profile in profiles)
        {
            checkedCount++;
            var filePath = _profileService.GetIbasesPath(profile);

            try
            {
                if (!File.Exists(filePath))
                {
                    noFile++;
                    continue;
                }

                var text = _parserService.ReadText(filePath);
                var mutation = _textMutationService.ChangeServer(text, targetRef, newServer);
                if (mutation.WasFound && !mutation.HasChanges)
                {
                    alreadyOk++;
                }
                else if (mutation.WasFound)
                {
                    willChange++;
                    changeTargets.Add(profile.Name);
                }
                else
                {
                    notFound++;
                }
            }
            catch
            {
                errors++;
            }
        }

        return new OperationPreviewResult
        {
            Checked = checkedCount,
            WillChange = willChange,
            PlannedItemChanges = willChange,
            AlreadyOk = alreadyOk,
            NotFound = notFound,
            NoFile = noFile,
            Errors = errors,
            ChangeTargets = changeTargets
        };
    }

}

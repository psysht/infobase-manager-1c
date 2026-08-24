# InfobaseManager1C: документация разработчика

## Технологии

- C# / .NET 8;
- WPF;
- целевая платформа `net8.0-windows`;
- версия .NET SDK зафиксирована в `global.json`, чтобы локальная и CI-сборки использовали одинаковые анализаторы;
- Solution `InfobaseManager1C.sln`;
- Core-проект `src/InfobaseManager1C.Core`;
- WPF-проект `src/InfobaseManager1C.Wpf`;
- тесты `tests/InfobaseManager1C.Core.Tests`;
- пользовательский EXE `InfobaseManager1C.exe`.

## Структура каталога

- `src/InfobaseManager1C.Wpf` - исходный код приложения;
- `src/InfobaseManager1C.Core` - тестируемые атомарные операции с файлами `ibases.v8i`;
- `tests` - автоматические тесты Core;
- `runtime` - обезличенные файлы, копируемые в сборку;
- `assets` - PNG и ICO приложения;
- `docs` - пользовательская и техническая документация;
- `tools` - локальные вспомогательные команды;
- `ROADMAP.md` - история завершенных этапов и дальнейший план развития;
- `CHANGELOG.md` - история пользовательских изменений;
- `SECURITY.md` - порядок сообщения об уязвимостях.

Рабочие `ibases.v8i`, резервные копии, логи, `bin`, `obj` и `publish` не являются исходным кодом и исключены из Git.

## Сборка

Из корня репозитория:

```powershell
dotnet restore .\InfobaseManager1C.sln
dotnet build .\InfobaseManager1C.sln -c Release --no-restore
dotnet test .\InfobaseManager1C.sln -c Release --no-build
```

Полная локальная проверка сборки, форматирования, тестов и покрытия:

```cmd
tools\Test.cmd
```

Команда формирует HTML-отчет в `TestResults\run-*\coverage-report` и требует не менее 75% покрытия строк Core.

## GitHub Actions

Workflow `.github/workflows/ci.yml` запускается при каждом push в `main`, для pull request и вручную со вкладки `Actions`.
Он работает на чистом Windows runner и выполняет те же основные проверки, что `tools\Test.cmd`:

- Release-сборку без предупреждений;
- проверку форматирования;
- автоматические тесты и минимальное покрытие строк Core 75%;
- публикацию framework-dependent сборки Windows x64;
- проверку дистрибутива на рабочие данные и внутренние адреса.
- smoke-тест запуска и первой отрисовки главного окна.

После успешного запуска GitHub сохраняет на 14 дней два артефакта: ZIP программы и HTML-отчет покрытия.
Workflow не подписывает EXE и не выполняет интерактивную проверку WPF-интерфейса.

Локальный smoke-тест опубликованной сборки:

```powershell
.\tools\SmokeTest.ps1 -Path .\publish\win-x64
```

Сценарий копирует дистрибутив во временный каталог, запускает приложение с внутренним аргументом `--smoke-test`,
ждет подтверждения первой отрисовки главного окна и удаляет временную копию. Рабочий `publish\win-x64` не изменяется.

Мутационное тестирование критичной доменной логики:

```cmd
tools\MutationTest.cmd
```

Отчет Stryker сохраняется в `StrykerOutput`.

Проверка состава публичного дистрибутива:

```powershell
.\tools\Verify-PublicDistribution.ps1 -Path .\publish\win-x64
```

Процедура подписи и безопасный сценарий `tools\Sign-Distribution.ps1` описаны в [CODE_SIGNING.md](CODE_SIGNING.md).

Дополнительная portable-сборка со встроенным .NET создается отдельно:

```powershell
.\tools\Publish.ps1 -Runtime win-x64 -SelfContained
```

Она попадает в `publish\win-x64-self-contained` и не заменяет компактную framework-dependent сборку.
Подготовка тега, контрольной суммы и GitHub Release описана в [RELEASE.md](RELEASE.md).

Результат framework-dependent сборки:

```text
src\InfobaseManager1C.Wpf\bin\Release\net8.0-windows\InfobaseManager1C.exe
```

Публикация Windows x64:

```powershell
.\tools\Publish.ps1 -Configuration Release -Runtime win-x64
```

Для изолированной проверки можно передать `-OutputPath`. Это не затронет рабочий каталог `publish\win-x64`,
в котором сценарий по умолчанию сохраняет существующие `ibases.v8i`, настройки, журналы и резервные копии.

Локальный сценарий запуска:

```cmd
tools\Запустить WPF.cmd
```

## Файлы в каталоге приложения

- `ibases.v8i` - эталонный список;
- `appsettings.json` - локальные настройки интерфейса;
- `HELP.md` - пользовательская справка;
- `LICENSE` - полный текст GPL-3.0;
- `crash.log` и `crash.previous.log` - диагностические журналы;
- `wpf_*.txt` - журналы примененных операций;
- `ibases.v8i.*.bak` - резервные копии.

В репозитории хранится только `runtime/ibases.example.v8i`. Рабочий список не должен попадать в Git или публичный релиз.

## Основные компоненты

- `MainWindow` - главное окно и координация сценариев; обработчики разделены по массовым операциям, профилям, эталону, фильтрам и редакторам;
- `MainWindowViewModel` - состояние списков и операции UI; управление эталоном и списками пользователей выделено в отдельные части partial-класса;
- `IInfobaseValidationRule` - расширение проверки эталона; новое правило реализует интерфейс и передается в `InfobaseValidationService`;
- `IbaseMutationService` - расчёт и применение подтверждаемого предпросмотра массовых операций;
- `IbasesParserService` - разбор и сериализация `ibases.v8i`, использующие Core для чтения и записи;
- `IbasesFileService` (Core) - снимки, контроль конкурентных изменений, сохранение формата и атомарная замена;
- `IbasesTextMutationService` (Core) - протестированная низкоуровневая операция изменения сервера без потери параметров `Connect`;
- `InfobaseIdentityComparer` и `InfobaseCollectionMutationService` (Core) - сопоставление и выбор удаляемых баз;
- `IbasesDocumentService` и `InfobaseMergeService` (Core) - парсер, сериализация, сортировка и выбор обновляемых полей;
- `IbaseSectionDomainAdapter` - единое преобразование между WPF-моделью базы и доменными типами Core;
- `BackupManagerService` - поиск, восстановление и удаление резервных копий;
- `ConfigService` - локальная конфигурация;
- `PreviewWindow` - предпросмотр и результат массовых операций;
- `BackupManagerWindow` - управление резервными копиями.

Новая логика работы с `ibases.v8i` размещается в `InfobaseManager1C.Core`, если она не зависит от WPF, чтобы её можно было проверять автоматическими тестами без запуска интерфейса.

## Сопоставление баз

- серверная база: по `Ref`;
- файловая база: по нормализованному пути;
- web-база: по нормализованному URL;
- имя не используется как идентификатор.

## Кодировки

Исходный код и документация сохраняются в UTF-8. При чтении и записи `ibases.v8i` необходимо сохранять исходную кодировку, BOM, переводы строк и неизвестные параметры, если они поддерживаются текущей логикой.

## Минимальная проверка изменений

1. Выполнить чистую Release-сборку без предупреждений и ошибок.
2. Запустить `InfobaseManager1C.exe` на тестовом `ibases.v8i`.
3. Проверить вкладки `Массовые операции`, `Базы пользователей` и `Эталонный список`.
4. Проверить создание и восстановление резервной копии.
5. Убедиться, что в публичной сборке нет реальных баз, логов и backup-файлов.

Полный production-readiness процесс и этапы развития описаны в `ROADMAP.md`.
Текущий список ворот релиза находится в [PRODUCTION_READINESS.md](PRODUCTION_READINESS.md), а обязательства по форматам —
в [COMPATIBILITY.md](COMPATIBILITY.md). Ручная проверка Windows и DPI описана в [MANUAL_TESTING.md](MANUAL_TESTING.md).

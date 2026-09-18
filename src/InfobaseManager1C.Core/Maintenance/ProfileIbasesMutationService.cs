using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Files;
using InfobaseManager1C.Core.Security;

namespace InfobaseManager1C.Core.Maintenance;

public enum ProfileIbasesMutationKind
{
    CreateEmpty,
    Upsert,
    Merge,
    Delete
}

public sealed record ProfileIbasesMutationRequest(
    string ProfilePath,
    ProfileIbasesMutationKind Kind,
    IReadOnlyList<InfobaseSectionData> Sections,
    IReadOnlyList<InfobaseSectionData>? OriginalSections = null,
    InfobaseUpdateOptions? UpdateOptions = null,
    bool CreateMissingFile = false,
    bool CreateBackup = true,
    string? ExpectedContentHash = null,
    bool UpdateExistingOnly = false);

public sealed record ProfileIbasesMutationResult(
    string FilePath,
    bool Changed,
    int Added,
    int Updated,
    int Removed,
    int Unchanged,
    string BackupPath,
    string ContentHash,
    IReadOnlyList<InfobaseSectionData> Sections);

public sealed class ProfileIbasesMutationService
{
    private static readonly InfobaseCollectionMutationService CollectionMutations = new();
    private static readonly InfobaseMergeService MergeService = new();
    private readonly ProfilePathGuard _pathGuard = new();
    private readonly IbasesFileService _fileService = new();
    private readonly IbasesDocumentService _documentService = new();
    private readonly string _usersRoot;

    public ProfileIbasesMutationService(string usersRoot)
    {
        _usersRoot = Path.GetFullPath(usersRoot);
    }

    public ProfileIbasesMutationResult Apply(ProfileIbasesMutationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);
        var filePath = _pathGuard.GetIbasesPath(_usersRoot, request.ProfilePath);
        var snapshot = _fileService.Read(filePath, allowMissing: true);
        VerifyExpectedSnapshot(snapshot, request.ExpectedContentHash);

        if (request.Kind == ProfileIbasesMutationKind.CreateEmpty)
        {
            if (snapshot.Exists)
            {
                throw new InvalidOperationException("У пользователя уже есть файл ibases.v8i.");
            }

            var backupPath = Write(filePath, [], snapshot, createBackup: false);
            return BuildResult(filePath, true, 0, 0, 0, 0, backupPath);
        }

        if (!snapshot.Exists && request.Kind == ProfileIbasesMutationKind.Merge && request.UpdateExistingOnly)
        {
            return new ProfileIbasesMutationResult(filePath, false, 0, 0, 0,
                request.Sections.Count, string.Empty, snapshot.ContentHash, []);
        }

        if (!snapshot.Exists && !request.CreateMissingFile)
        {
            throw new FileNotFoundException("У пользователя не найден файл ibases.v8i.", filePath);
        }

        var current = snapshot.Exists
            ? _documentService.Parse(snapshot.Content).ToList()
            : new List<InfobaseSectionData>();
        var counters = request.Kind switch
        {
            ProfileIbasesMutationKind.Upsert => ApplyUpsert(current, request),
            ProfileIbasesMutationKind.Merge => ApplyMerge(current, request),
            ProfileIbasesMutationKind.Delete => ApplyDelete(current, request.Sections),
            _ => throw new InvalidOperationException("Неизвестный вид изменения ibases.v8i.")
        };

        if (!counters.Changed)
        {
            return new ProfileIbasesMutationResult(
                filePath,
                false,
                counters.Added,
                counters.Updated,
                counters.Removed,
                counters.Unchanged,
                string.Empty,
                snapshot.ContentHash,
                current);
        }

        var savedBackup = Write(filePath, current, snapshot, request.CreateBackup);
        return BuildResult(
            filePath,
            true,
            counters.Added,
            counters.Updated,
            counters.Removed,
            counters.Unchanged,
            savedBackup);
    }

    private ProfileIbasesMutationResult BuildResult(
        string filePath,
        bool changed,
        int added,
        int updated,
        int removed,
        int unchanged,
        string backupPath)
    {
        var finalSnapshot = _fileService.Read(filePath);
        return new ProfileIbasesMutationResult(
            filePath,
            changed,
            added,
            updated,
            removed,
            unchanged,
            backupPath,
            finalSnapshot.ContentHash,
            _documentService.Parse(finalSnapshot.Content));
    }

    private string Write(
        string filePath,
        IReadOnlyList<InfobaseSectionData> sections,
        IbasesFileSnapshot snapshot,
        bool createBackup)
    {
        var content = _documentService.Serialize(sections, snapshot.Format.NewLine);
        return _fileService.WriteAtomic(filePath, content, snapshot, createBackup);
    }

    private static MutationCounters ApplyUpsert(
        List<InfobaseSectionData> current,
        ProfileIbasesMutationRequest request)
    {
        var updatedSection = request.Sections.Single();
        var originalSection = request.OriginalSections?.SingleOrDefault();
        var replacementIndex = originalSection is null
            ? -1
            : current.FindIndex(section => AreExactlySame(section, originalSection));
        if (originalSection is not null && replacementIndex < 0)
        {
            throw new InvalidOperationException("Исходная запись изменилась или была удалена. Повторите операцию.");
        }

        var conflictIndex = current.FindIndex((section, index) =>
            index != replacementIndex && IsSameLogicalBase(section, updatedSection));
        if (conflictIndex >= 0)
        {
            throw new InvalidOperationException("У пользователя уже есть база с таким же идентификатором.");
        }

        if (replacementIndex < 0)
        {
            current.Add(updatedSection);
            return new MutationCounters(Added: 1);
        }

        if (AreExactlySame(current[replacementIndex], updatedSection))
        {
            return new MutationCounters(Unchanged: 1);
        }

        current[replacementIndex] = updatedSection;
        return new MutationCounters(Updated: 1);
    }

    private static MutationCounters ApplyMerge(
        List<InfobaseSectionData> current,
        ProfileIbasesMutationRequest request)
    {
        var options = request.UpdateOptions ??
                      throw new InvalidOperationException("Не указаны параметры объединения записей.");
        var added = 0;
        var updated = 0;
        var unchanged = 0;
        foreach (var section in request.Sections)
        {
            var matchIndex = current.FindIndex(item => IsSameLogicalBase(item, section));
            if (matchIndex < 0)
            {
                if (request.UpdateExistingOnly)
                {
                    unchanged++;
                    continue;
                }

                current.Add(section);
                added++;
                continue;
            }

            var merged = MergeService.Merge(current[matchIndex], section, options);
            if (AreExactlySame(current[matchIndex], merged))
            {
                unchanged++;
                continue;
            }

            current[matchIndex] = merged;
            updated++;
        }

        return new MutationCounters(added, updated, Unchanged: unchanged);
    }

    private static MutationCounters ApplyDelete(
        List<InfobaseSectionData> current,
        IReadOnlyList<InfobaseSectionData> selected)
    {
        var indexes = CollectionMutations.FindRemovalIndexes(
            current.Select(ToIdentity).ToList(),
            selected.Select(ToIdentity).ToList());
        for (var index = indexes.Count - 1; index >= 0; index--)
        {
            current.RemoveAt(indexes[index]);
        }

        return indexes.Count == 0
            ? new MutationCounters(Unchanged: selected.Count)
            : new MutationCounters(Removed: indexes.Count);
    }

    private static void ValidateRequest(ProfileIbasesMutationRequest request)
    {
        if (request.Kind is not ProfileIbasesMutationKind.CreateEmpty && request.Sections.Count == 0)
        {
            throw new ArgumentException("Не указаны записи для изменения.", nameof(request));
        }

        if (request.Sections.Count > 100_000 || request.OriginalSections?.Count > 100_000)
        {
            throw new ArgumentException("Запрос содержит слишком много записей.", nameof(request));
        }

        if (request.Kind == ProfileIbasesMutationKind.Upsert &&
            (request.Sections.Count != 1 || request.OriginalSections?.Count > 1))
        {
            throw new ArgumentException("Операция добавления или замены должна содержать одну запись.", nameof(request));
        }
    }

    private static void VerifyExpectedSnapshot(IbasesFileSnapshot actual, string? expectedHash)
    {
        if (expectedHash is null)
        {
            return;
        }

        var expectedExists = expectedHash.Length > 0;
        if (actual.Exists != expectedExists ||
            actual.Exists && !string.Equals(actual.ContentHash, expectedHash, StringComparison.Ordinal))
        {
            throw new IbasesFileChangedException(actual.Path);
        }
    }

    private static bool AreExactlySame(InfobaseSectionData left, InfobaseSectionData right) =>
        string.Equals(left.Name.Trim(), right.Name.Trim(), StringComparison.CurrentCultureIgnoreCase) &&
        string.Equals(left.Body.Trim(), right.Body.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool IsSameLogicalBase(InfobaseSectionData left, InfobaseSectionData right) =>
        InfobaseIdentityComparer.IsSameLogicalBase(ToIdentity(left), ToIdentity(right));

    private static InfobaseIdentity ToIdentity(InfobaseSectionData section) => new(
        section.Kind,
        section.ConnectionValue,
        section.Server,
        section.Reference,
        section.Body);

    private sealed record MutationCounters(
        int Added = 0,
        int Updated = 0,
        int Removed = 0,
        int Unchanged = 0)
    {
        public bool Changed => Added > 0 || Updated > 0 || Removed > 0;
    }
}

internal static class ListFindIndexExtensions
{
    public static int FindIndex<T>(this List<T> items, Func<T, int, bool> predicate)
    {
        for (var index = 0; index < items.Count; index++)
        {
            if (predicate(items[index], index))
            {
                return index;
            }
        }

        return -1;
    }
}

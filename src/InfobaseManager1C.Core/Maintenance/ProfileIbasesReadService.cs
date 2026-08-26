using InfobaseManager1C.Core.Domain;
using InfobaseManager1C.Core.Files;
using InfobaseManager1C.Core.Security;

namespace InfobaseManager1C.Core.Maintenance;

public sealed record ProfileIbasesReadResult(
    string ProfilePath,
    string FilePath,
    bool Exists,
    string ContentHash,
    IReadOnlyList<InfobaseSectionData> Sections);

public sealed class ProfileIbasesReadService
{
    private readonly ProfilePathGuard _pathGuard = new();
    private readonly IbasesFileService _fileService = new();
    private readonly IbasesDocumentService _documentService = new();
    private readonly string _usersRoot;

    public ProfileIbasesReadService(string usersRoot)
    {
        _usersRoot = Path.GetFullPath(usersRoot);
    }

    public ProfileIbasesReadResult Read(string profilePath)
    {
        var validatedProfile = _pathGuard.ValidateProfile(_usersRoot, profilePath);
        var filePath = _pathGuard.GetIbasesPath(_usersRoot, validatedProfile);
        var exists = ProbeFile(filePath);
        if (!exists)
        {
            return new ProfileIbasesReadResult(
                validatedProfile,
                filePath,
                false,
                string.Empty,
                []);
        }

        var snapshot = _fileService.Read(filePath, allowMissing: true);
        var sections = _documentService.Parse(snapshot.Content);
        return new ProfileIbasesReadResult(
            validatedProfile,
            filePath,
            snapshot.Exists,
            snapshot.ContentHash,
            sections);
    }

    private static bool ProbeFile(string filePath)
    {
        try
        {
            var attributes = File.GetAttributes(filePath);
            if ((attributes & FileAttributes.Directory) != 0)
            {
                throw new InvalidOperationException("Вместо ibases.v8i найден каталог.");
            }
            return true;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }
}

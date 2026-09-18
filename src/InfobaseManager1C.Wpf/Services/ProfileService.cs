using System.IO;
using InfobaseManager1C.Core.Security;

namespace InfobaseManager1C.Wpf.Services;

public sealed class ProfileService
{
    public DirectoryInfo GetSessionProfile()
    {
        var sessionId = System.Diagnostics.Process.GetCurrentProcess().SessionId;
        string Query(int field)
        {
            if (!WTSQuerySessionInformation(IntPtr.Zero, sessionId, field, out var buffer, out _))
                throw new InvalidOperationException("Не удалось определить пользователя сеанса Windows.");
            try { return System.Runtime.InteropServices.Marshal.PtrToStringUni(buffer) ?? string.Empty; }
            finally { WTSFreeMemory(buffer); }
        }
        var user = Query(5);
        var domain = Query(7);
        if (string.IsNullOrWhiteSpace(user))
            throw new InvalidOperationException("В текущем сеансе Windows не найден пользователь.");
        var account = string.IsNullOrWhiteSpace(domain)
            ? new System.Security.Principal.NTAccount(user)
            : new System.Security.Principal.NTAccount(domain, user);
        var sid = (System.Security.Principal.SecurityIdentifier)account.Translate(typeof(System.Security.Principal.SecurityIdentifier));
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
            @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + sid.Value);
        var path = key?.GetValue("ProfileImagePath") as string;
        if (string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("Не найден каталог профиля пользователя сеанса Windows.");
        return new DirectoryInfo(_pathGuard.ValidateProfile(GetUsersRootPath(), Environment.ExpandEnvironmentVariables(path)));
    }

    [System.Runtime.InteropServices.DllImport("wtsapi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool WTSQuerySessionInformation(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);

    [System.Runtime.InteropServices.DllImport("wtsapi32.dll")]
    private static extern void WTSFreeMemory(IntPtr buffer);

    private readonly ProfilePathGuard _pathGuard = new();
    private static readonly string[] ExcludedProfiles =
    {
        "Public",
        "Default",
        "Default User",
        "All Users",
        "defaultuser0"
    };

    public DirectoryInfo GetCurrentProfile()
    {
        var currentPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrWhiteSpace(currentPath))
        {
            throw new InvalidOperationException("Не удалось определить профиль текущего пользователя.");
        }

        var usersRoot = Path.GetFullPath(Path.Combine(currentPath, ".."));
        return new DirectoryInfo(_pathGuard.ValidateProfile(usersRoot, currentPath));
    }

    public IReadOnlyList<DirectoryInfo> GetAllProfiles()
    {
        var root = new DirectoryInfo(GetUsersRootPath());

        return root.EnumerateDirectories()
            .Where(directory => !ExcludedProfiles.Contains(directory.Name, StringComparer.OrdinalIgnoreCase))
            .Where(directory => IsSafeProfile(root.FullName, directory.FullName))
            .ToList();
    }

    public string GetIbasesPath(DirectoryInfo profile) =>
        _pathGuard.GetIbasesPath(GetUsersRootPath(), profile.FullName);

    public string GetIbasesPath(string profilePath) =>
        _pathGuard.GetIbasesPath(GetUsersRootPath(), profilePath);

    public string GetUsersRootPath()
    {
        var currentProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.GetFullPath(Path.Combine(currentProfile, ".."));
    }

    private bool IsSafeProfile(string usersRoot, string profilePath)
    {
        try
        {
            _pathGuard.ValidateProfile(usersRoot, profilePath);
            return true;
        }
        catch
        {
            return false;
        }
    }
}

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace InfobaseManager1C.Wpf.Services;

public static class ProcessElevationService
{
    private const int TokenElevationInformationClass = 20;

    public static bool IsElevated()
    {
        using var identity = WindowsIdentity.GetCurrent();
        if (!GetTokenInformation(
                identity.AccessToken.DangerousGetHandle(),
                TokenElevationInformationClass,
                out var elevation,
                Marshal.SizeOf<TokenElevation>(),
                out _))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Не удалось определить режим запуска программы.");
        }

        return elevation.TokenIsElevated != 0;
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetTokenInformation(
        IntPtr tokenHandle,
        int tokenInformationClass,
        out TokenElevation tokenInformation,
        int tokenInformationLength,
        out int returnLength);

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenElevation
    {
        public int TokenIsElevated;
    }
}

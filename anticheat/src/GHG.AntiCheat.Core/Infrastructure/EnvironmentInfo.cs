using System.Security.Principal;

namespace GHG.AntiCheat.Core.Infrastructure;

public static class EnvironmentInfo
{
    public static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static string WindowsVersion => Environment.OSVersion.VersionString;

    public static string Architecture => System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString();

    public static string WindowsUser => Environment.UserName;
}

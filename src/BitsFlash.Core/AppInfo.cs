using System.Reflection;

namespace BitsFlash.Core;

public static class AppInfo
{
    public static string ProductName => "BitsFlash";

    public static string Version =>
        Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.2.0";

    public static string WindowTitle => $"{ProductName} {Version}";
}

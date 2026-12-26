using Microsoft.Win32;

namespace OptimizadorBS.Core;

internal sealed class WindowsRegistry : IRegistry
{
    private static T? With<T>(RegistryHive hive, RegistryView view, string path, Func<RegistryKey, T> read)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var key = root.OpenSubKey(path);
            return key is null ? default : read(key);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return default;
        }
    }

    public string[] SubKeyNames(RegistryHive hive, RegistryView view, string path) =>
        With(hive, view, path, k => k.GetSubKeyNames()) ?? [];

    public object? GetValue(RegistryHive hive, RegistryView view, string path, string name) =>
        With(hive, view, path, k => k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames));

    public void SetValue(RegistryHive hive, RegistryView view, string path, string name, object value, RegistryValueKind kind)
    {
        using var root = RegistryKey.OpenBaseKey(hive, view);
        using var key = root.CreateSubKey(path, writable: true);
        key.SetValue(name, value, kind);
    }

    public void DeleteValue(RegistryHive hive, RegistryView view, string path, string name)
    {
        using var root = RegistryKey.OpenBaseKey(hive, view);
        using var key = root.OpenSubKey(path, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}

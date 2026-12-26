using System.Text;
using System.Text.RegularExpressions;

namespace OptimizadorBS.Core;

/// <summary>
/// bluestacks.conf. Se maneja como Latin-1 (un byte = un carácter) para que todo lo que no se cambia
/// quede idéntico byte a byte.
/// </summary>
internal static partial class BluestacksConf
{
    [GeneratedRegex("""^(?<key>[^=\r\n]+)="(?<value>[^\r\n]*)"(?=\r?$)""", RegexOptions.Multiline)]
    private static partial Regex Line();

    public static string Read(string path) => Encoding.Latin1.GetString(File.ReadAllBytes(path));

    public static Dictionary<string, string> Parse(string text)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        // El BOM, si lo hubiera, no forma parte de la primera clave.
        foreach (Match m in Line().Matches(text))
            values[m.Groups["key"].Value.TrimStart('\u00EF', '\u00BB', '\u00BF')] = m.Groups["value"].Value;
        return values;
    }

    public static string Utf8(string raw) => Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(raw));

    /// <summary>Sustituye el valor de claves que ya existen; nunca añade.</summary>
    public static string Replace(string text, IReadOnlyDictionary<string, string> changes) =>
        Line().Replace(text, m =>
            changes.TryGetValue(m.Groups["key"].Value.TrimStart('\u00EF', '\u00BB', '\u00BF'), out var value)
                ? $"{m.Groups["key"].Value}=\"{value}\""
                : m.Value);

    public static void WriteAtomic(string path, string text) => AtomicFile.Write(path, Encoding.Latin1.GetBytes(text));
}

internal static class AtomicFile
{
    public static void Write(string path, byte[] bytes)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}

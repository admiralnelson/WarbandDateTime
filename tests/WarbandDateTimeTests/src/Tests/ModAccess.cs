using System.Reflection;

namespace WarbandDateTimeTests.Tests;

/// <summary>
/// Reaches WarbandDateTime by reflection, because one phase of the run starts the game without it and this module
/// must still load there. Its seam is the public console command class.
/// </summary>
internal static class ModAccess
{
    public const string AssemblyName = "WarbandDateTime";

    public static Assembly[] Assemblies()
        => AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name == AssemblyName).ToArray();

    public static bool IsLoaded => Assemblies().Length > 0;

    /// <summary>The raw text of warbanddatetime.status, or null when the mod is not loaded.</summary>
    public static string? StatusText() => Call("Status");

    public static string? CheckAgesText() => Call("CheckAges");

    /// <summary>The <c>key=value</c> tokens of warbanddatetime.status; empty when the mod is not loaded.</summary>
    public static Dictionary<string, string> Status()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? text = StatusText();
        if (text == null)
            return map;
        foreach (string token in text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            int eq = token.IndexOf('=');
            if (eq > 0)
                map[token.Substring(0, eq)] = token.Substring(eq + 1);
        }
        return map;
    }

    public static int StatusInt(string key)
        => Status().TryGetValue(key, out string? v) && int.TryParse(v, out int n) ? n : -1;

    private static string? Call(string method)
    {
        Type? type = Assemblies().FirstOrDefault()?.GetType("WarbandDateTime.DateTimeCommands", throwOnError: false);
        MethodInfo? m = type?.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
        return m?.Invoke(null, new object[] { new List<string>() }) as string;
    }
}

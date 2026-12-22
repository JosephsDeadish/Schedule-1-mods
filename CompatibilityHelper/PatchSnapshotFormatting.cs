using System.Reflection;

namespace CompatibilityHelper;

internal static class PatchSnapshotFormatting
{
    public static string Format(string category, string? owner, MethodBase? method, int priority, int index, string[]? before, string[]? after)
    {
        string beforeText = before == null || before.Length == 0 ? "-" : string.Join(", ", before);
        string afterText = after == null || after.Length == 0 ? "-" : string.Join(", ", after);
        string methodText = method == null ? "(unknown)" : $"{method.DeclaringType?.FullName}.{method}";
        string assembly = method?.DeclaringType?.Assembly.GetName().Name ?? "(unknown)";
        return $"    {category} | owner: {owner ?? "(unknown)"} | patch: {methodText} | assembly: {assembly} | priority: {priority} | index: {index} | before: {beforeText} | after: {afterText}";
    }
}

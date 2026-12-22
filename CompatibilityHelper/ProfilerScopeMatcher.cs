namespace CompatibilityHelper;

internal sealed class ProfilerScopeMatcher
{
    private readonly string[] scopes;
    private readonly bool includesAll;

    private ProfilerScopeMatcher(string[] scopes, bool includesAll)
    {
        this.scopes = scopes;
        this.includesAll = includesAll;
    }

    internal static ProfilerScopeMatcher Parse(string? configuredScope)
    {
        string[] scopes = string.IsNullOrWhiteSpace(configuredScope)
            ? Array.Empty<string>()
            : configuredScope.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        return new ProfilerScopeMatcher(scopes, scopes.Contains("*", StringComparer.Ordinal));
    }

    internal bool Includes(
        string? identity1 = null,
        string? identity2 = null,
        string? identity3 = null,
        string? identity4 = null)
        => includesAll
            || IncludesIdentity(identity1)
            || IncludesIdentity(identity2)
            || IncludesIdentity(identity3)
            || IncludesIdentity(identity4);

    private bool IncludesIdentity(string? identity)
    {
        if (string.IsNullOrWhiteSpace(identity))
            return false;
        foreach (string scope in scopes)
        {
            if (string.Equals(scope, identity.Trim(), StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}

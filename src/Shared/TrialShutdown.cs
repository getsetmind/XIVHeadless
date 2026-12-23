namespace XIVHeadless;

internal static class TrialShutdown
{
    internal static bool Matches(string message, string ordinary)
    {
        static string Normalize(string value) => string.Concat(value.Where(c => !char.IsWhiteSpace(c)));
        return !string.IsNullOrWhiteSpace(ordinary) && Normalize(message) == Normalize(ordinary);
    }
}

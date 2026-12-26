using Lumina.Text.ReadOnly;

namespace XIVHeadless;

internal static class DialogText
{
    // The game exposes regular strings as SeStrings and wide strings as strings.
    // Ignore indexes, flags and pointer values even if they implement ToString().
    internal static string? Read(object? value) => value switch
    {
        ReadOnlySeString rich => rich.ExtractText(),
        string plain => plain,
        _ => null
    };
}

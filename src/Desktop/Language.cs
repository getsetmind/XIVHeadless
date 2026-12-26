using System;
using System.Globalization;

internal static class Language
{
    public static readonly string Code = (Environment.GetEnvironmentVariable("XIVHEADLESS_LANGUAGE")
        ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName).ToLowerInvariant().Split('-', '_')[0];

    public static string Text(string ja, string en, string zh)
    {
        switch (Code)
        {
            case "ja": return ja;
            case "zh": return zh;
            default: return en;
        }
    }
}

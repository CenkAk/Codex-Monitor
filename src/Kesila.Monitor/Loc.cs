using System.Globalization;

namespace Kesila.Monitor;

internal static partial class Loc
{
    private static readonly Dictionary<string, string> Turkish = TurkishResources();
    private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo TurkishCulture = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly CultureInfo SystemUiCulture = CultureInfo.CurrentUICulture;

    public static CultureInfo Culture { get; private set; } = Resolve("system");
    public static bool IsTurkish => Culture.TwoLetterISOLanguageName == "tr";

    public static void Select(string? preference) => Culture = Resolve(preference);

    public static string T(string english) =>
        IsTurkish && Turkish.TryGetValue(english, out var translated) ? translated : english;

    public static string Format(string english, params object?[] arguments) =>
        string.Format(Culture, T(english), arguments);

    private static CultureInfo Resolve(string? preference) => preference switch
    {
        "en" => EnglishCulture,
        "tr" => TurkishCulture,
        _ => SystemUiCulture.TwoLetterISOLanguageName switch
        {
            "tr" => SystemUiCulture.IsNeutralCulture ? TurkishCulture : SystemUiCulture,
            "en" => SystemUiCulture.IsNeutralCulture ? EnglishCulture : SystemUiCulture,
            _ => EnglishCulture
        }
    };

    static partial void AddAdditionalTurkish(Dictionary<string, string> translations);
}

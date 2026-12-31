using System.Globalization;
using System.Text.Json;
using System.Windows.Markup;

namespace DeskWidgets.Core;

/// <summary>Presentation-only translations. Stored IDs, commands and user content stay unchanged.</summary>
public static class Localization
{
    private static readonly Lazy<IReadOnlyDictionary<string, string>> English = new(() =>
    {
        using var stream = typeof(Localization).Assembly.GetManifestResourceStream("DeskWidgets.Localization.en.json")
            ?? throw new InvalidOperationException("Missing English UI catalog.");
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    });
    public static string Language { get; private set; } = "tr";
    public static CultureInfo Culture => CultureInfo.GetCultureInfo(Language == "en" ? "en-US" : "tr-TR");
    public static string Normalize(string? language) => language?.Trim().ToLowerInvariant() is "en" or "en-us" or "en-gb" ? "en" : "tr";
    public static void Use(string? language)
    {
        Language = Normalize(language);
        CultureInfo.CurrentUICulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
    }
    public static string T(string source) => Language == "en" && English.Value.TryGetValue(source, out var text) ? text : source;
    public static string T(string source, string context) => Language == "en" && English.Value.TryGetValue(context + "|" + source, out var text) ? text : T(source);
    public static string F(FormattableString source) => string.Format(Culture, T(source.Format), source.GetArguments());
    internal static IReadOnlyDictionary<string, string> Catalog => English.Value;
}

[MarkupExtensionReturnType(typeof(string))]
public sealed class LocExtension(string text) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => Localization.T(text);
}

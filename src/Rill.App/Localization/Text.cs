using System.Globalization;
using System.Resources;
using Avalonia.Markup.Xaml;

namespace Rill.App.Localization;

/// <summary>Looks up the text the user reads. Use it in XAML as {l:Text Key}.</summary>
public sealed class Text(string key) : MarkupExtension
{
    private static readonly ResourceManager Resources = new("Rill.App.Localization.Strings", typeof(Text).Assembly);

    private static readonly CultureInfo SystemCulture = CultureInfo.CurrentUICulture;

    private static CultureInfo _culture = SystemCulture;

    /// <summary>Null follows Windows. Views read their text when they are created.</summary>
    public static void Use(string? language) =>
        _culture = language is null ? SystemCulture : CultureInfo.GetCultureInfo(language);

    public static string Get(string key) => Resources.GetString(key, _culture) ?? key;

    public override object ProvideValue(IServiceProvider serviceProvider) => Get(key);
}

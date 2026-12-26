using System.ComponentModel;

namespace Veylune.Core;

/// <summary>
/// Локализация: ключ — русская строка, английский перевод — в En.cs.
/// Смена языка мгновенная: окно подписано на <see cref="Changed"/> и перестраивает текущую страницу.
/// </summary>
public static class L
{
    public static string Lang { get; private set; } = "ru";
    public static bool IsEnglish => Lang == "en";
    public static event Action? Changed;

    public static void Set(string lang)
    {
        lang = lang == "en" ? "en" : "ru";
        if (lang == Lang) return;
        Lang = lang;
        Changed?.Invoke();
    }

    public static void Init(string lang) => Lang = lang == "en" ? "en" : "ru";

    public static string T(string ru)
    {
        if (!IsEnglish) return ru;
        return En.Map.TryGetValue(ru, out var en) ? en : ru;
    }

    public static string F(string ru, params object?[] args) => string.Format(T(ru), args);

    /// <summary>Числительные: 1 трек, 2 трека, 5 треков / 1 track, 2 tracks.</summary>
    public static string Plural(int n, string one, string few, string many)
    {
        if (IsEnglish)
        {
            var en = T(one);
            return $"{n} {(n == 1 ? en : T(many))}";
        }
        var m10 = n % 10; var m100 = n % 100;
        var w = m10 == 1 && m100 != 11 ? one : m10 is >= 2 and <= 4 && (m100 < 12 || m100 > 14) ? few : many;
        return $"{n} {w}";
    }

    public static string Tracks(int n) => Plural(n, "трек", "трека", "треков");
    public static string Songs(int n) => Plural(n, "песня", "песни", "песен");

    public const string RussianName = "Русский";
}

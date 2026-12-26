using System.Text;

namespace Veylune.Core;

/// <summary>
/// Исправление «кракозябр» в тегах русских песен:
///  1) кириллица в кодировке Windows-1251, прочитанная как Latin-1 («Ïðèâåò» → «Привет»);
///  2) кириллица с отрезанным старшим байтом UTF-16 («=09, GB> 0=35;K» → «най, что ангелы»), так пишут некоторые программы.
/// </summary>
public static class TagText
{
    static TagText()
    {
        try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); } catch { }
    }

    static bool IsCyr(char c) => c is >= 'Ѐ' and <= 'ӿ';

    /// <summary>Похоже на кириллицу с потерянным старшим байтом.</summary>
    public static bool IsTruncatedCyrillic(string s)
    {
        if (string.IsNullOrWhiteSpace(s) || s.Length < 3) return false;
        if (s.Any(c => c > 0x7F || c is >= 'a' and <= 'z')) return false;
        // о, н, л, м, п, р превращаются в > = ; < ? @ — в настоящих названиях они почти не встречаются
        var marks = s.Count(c => c is ';' or '<' or '=' or '>' or '?' or '@' or '[' or ']' or '^' or '_');
        var ctrl = s.Count(c => c is >= '\u0010' and < ' ');
        return marks >= 2 || (marks >= 1 && ctrl >= 1);
    }

    /// <summary>Восстановить кириллицу из обрезанного UTF-16 (строчные буквы восстанавливаются точно).</summary>
    public static string RecoverTruncated(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            if (c is >= '0' and <= 'O') sb.Append((char)(0x0400 + c));       // а..я
            else if (c == 'Q') sb.Append('ё');
            else if (c is >= '\u0010' and <= '\u001F') sb.Append((char)(0x0400 + c)); // А..П
            else if (c == '\u0001') sb.Append('Ё');
            else if (c < ' ') continue;
            else sb.Append(c);
        }
        var r = sb.ToString().Trim();
        return r.Length > 0 ? char.ToUpper(r[0]) + r[1..] : r;
    }

    /// <summary>Похоже на Windows-1251, прочитанную как Latin-1.</summary>
    public static bool IsCp1251AsLatin(string s)
    {
        if (string.IsNullOrEmpty(s) || s.Any(c => c > 0xFF)) return false;
        var hi = s.Count(c => c >= 0xC0);
        var letters = s.Count(char.IsLetter);
        return hi >= 2 && hi * 2 > letters;
    }

    public static string FromCp1251(string s)
    {
        try { return Encoding.GetEncoding(1251).GetString(s.Select(c => (byte)c).ToArray()); }
        catch { return s; }
    }

    /// <summary>Строка из тега испорчена.</summary>
    public static bool IsBroken(string s) => IsTruncatedCyrillic(s) || IsCp1251AsLatin(s) || s.Any(c => c < ' ' && c != '\t');

    /// <summary>Лучшая попытка исправить строку из тега.</summary>
    public static string Fix(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        if (IsCp1251AsLatin(s)) return FromCp1251(s);
        if (IsTruncatedCyrillic(s)) return RecoverTruncated(s);
        return new string(s.Where(c => c >= ' ' || c == '\t').ToArray());
    }

    public static bool HasCyrillic(string s) => s.Any(IsCyr);
}

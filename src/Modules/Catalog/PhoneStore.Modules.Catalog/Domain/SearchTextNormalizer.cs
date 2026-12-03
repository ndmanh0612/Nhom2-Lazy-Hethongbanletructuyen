using System.Globalization;
using System.Text;

namespace PhoneStore.Modules.Catalog.Domain;

/// <summary>
/// Chuẩn hóa chuỗi tìm kiếm: chữ thường, bỏ dấu tiếng Việt (bao gồm đ → d),
/// thu gọn khoảng trắng về một dấu cách.
/// </summary>
public static class SearchTextNormalizer
{
    public static string Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        var decomposed = input
            .Trim()
            .ToLowerInvariant()
            .Replace('đ', 'd')
            .Normalize(NormalizationForm.FormD);

        var sb = new StringBuilder(decomposed.Length);
        var previousWasSpace = false;

        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(ch))
            {
                if (!previousWasSpace && sb.Length > 0)
                {
                    sb.Append(' ');
                    previousWasSpace = true;
                }

                continue;
            }

            sb.Append(ch);
            previousWasSpace = false;
        }

        return sb.ToString().TrimEnd().Normalize(NormalizationForm.FormC);
    }

    public static string Combine(params string?[] parts)
    {
        return Normalize(string.Join(' ', parts.Where(p => !string.IsNullOrWhiteSpace(p))));
    }
}

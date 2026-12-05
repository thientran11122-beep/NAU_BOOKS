using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace NAU_BOOKS.Web.Services;

internal static class VietnameseSearchPattern
{
    private static readonly IReadOnlyDictionary<char, string> CharacterClasses =
        new Dictionary<char, string>
        {
            ['a'] = "aàáạảãâầấậẩẫăằắặẳẵ",
            ['d'] = "dđ",
            ['e'] = "eèéẹẻẽêềếệểễ",
            ['i'] = "iìíịỉĩ",
            ['o'] = "oòóọỏõôồốộổỗơờớợởỡ",
            ['u'] = "uùúụủũưừứựửữ",
            ['y'] = "yỳýỵỷỹ"
        };

    public static string Create(string value)
    {
        var normalized = Regex.Replace(value.Trim(), @"\s+", " ")
            .Normalize(NormalizationForm.FormD);
        var pattern = new StringBuilder(normalized.Length * 2);

        foreach (var character in normalized)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(character);
            if (category is UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.EnclosingMark)
            {
                continue;
            }

            var lowerCharacter = char.ToLowerInvariant(character);
            if (CharacterClasses.TryGetValue(lowerCharacter, out var variants))
                pattern.Append('[').Append(variants).Append(']');
            else
                pattern.Append(Regex.Escape(character.ToString()));
        }

        return pattern.ToString();
    }
}

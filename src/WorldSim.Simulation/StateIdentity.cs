using System.Globalization;
using System.Text;
using WorldSim.Core;

namespace WorldSim.Simulation;

// The normalized comparison key is never used as the displayed name.
public static class StateIdentity
{
    private static readonly string[] Reserved =
    [
        "ADMIN", "MODERATOR", "SPRAVCE", "VYVOJAR", "GEOPOLITICIAN", "GAMEMASTER", "OFFICIALSERVER",
        "SYSTEM", "SUPPORTTEAM", "TECHNICKAPODPORA", "NONE", "UNDEFINED", "UNKNOWN"
    ];

    // Match words, not substrings of innocent names. A joined form also
    // catches inserted separators and the common mixed-script substitutions below.
    private static readonly string[] Blocked =
    [
        "KURVA", "KURVY", "KURVISTAN", "PICA", "PICO", "PICOVINA", "KOKOT", "MRDKA", "HOVNO", "CURAK",
        "ZMRD", "DEBIL", "KRETEN", "PRDEL", "SUKA", "SUKAT", "NAZI", "NAZISTAN", "HITLER", "HEILHITLER",
        "SSREICH", "FUCK", "FUCKER", "FUCKYOU", "MOTHERFUCKER", "SHIT", "BITCH", "CUNT", "BASTARD",
        "NIGGER", "NIGGA", "NEGR", "NEGROSTAN", "FAGGOT", "MERDE", "PUTAIN", "SCHEISSE", "ARSCHLOCH",
        "PUTA", "MIERDA", "PENDEJO", "KURWA", "CHUJ", "ХУЙ", "БЛЯДЬ", "ПИЗДА"
    ];

    public static string Key(string value)
    {
        var key = new StringBuilder(value.Length);
        foreach (var rune in value.Normalize(NormalizationForm.FormKD).ToUpperInvariant().EnumerateRunes())
        {
            if (!Rune.IsLetterOrDigit(rune)) continue;
            key.Append(rune.Value switch
            {
                'Α' or 'А' => "A",
                'Β' or 'В' => "B",
                'С' or 'Ϲ' => "C",
                'Ε' or 'Е' => "E",
                'Η' or 'Н' => "H",
                'Ι' or 'І' or 'Ӏ' => "I",
                'Ј' => "J",
                'Κ' or 'К' => "K",
                'Μ' or 'М' => "M",
                'Ν' => "N",
                'Ο' or 'О' or 'Ø' => "O",
                'Ρ' or 'Р' => "P",
                'Ѕ' => "S",
                'Τ' or 'Т' => "T",
                'Χ' or 'Х' => "X",
                'Υ' or 'У' => "Y",
                'Ł' => "L",
                'Đ' => "D",
                'Æ' => "AE",
                'Œ' => "OE",
                'ß' or 'ẞ' => "SS",
                _ => rune.ToString()
            });
        }
        return key.ToString();
    }

    public static string Name(string input, IEnumerable<string> existing)
    {
        if (input is not { Length: >= 3 and <= 128 } || input.EnumerateRunes().Contains(Rune.ReplacementChar) ||
            input.Normalize(NormalizationForm.FormKC) != input.Normalize())
            throw new InvalidOperationException("V názvu použijte běžná písmena.");
        var name = input.Normalize();
        var count = new StringInfo(name).LengthInTextElements;
        if (count is < 3 or > 32)
            throw new InvalidOperationException("Název musí mít 3 až 32 viditelných znaků.");
        var separator = true;
        var marks = 0;
        foreach (var rune in name.EnumerateRunes())
        {
            if (Rune.IsLetter(rune))
            {
                marks = 0;
                separator = false;
            }
            else if (!separator && rune.Value is ' ' or '-' or '\'' or '’') separator = true;
            else if (separator || Rune.GetUnicodeCategory(rune) is not
                (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark) ||
                rune.Value is 0x034f or (>= 0xfe00 and <= 0xfe0f) or (>= 0xe0100 and <= 0xe01ef) || ++marks > 2)
                throw new InvalidOperationException("Povolena jsou písmena a mezi slovy jedna mezera, apostrof nebo spojovník.");
        }
        var key = Key(name);
        if (separator || new StringInfo(key).LengthInTextElements < 3)
            throw new InvalidOperationException("Název musí obsahovat alespoň tři písmena a končit písmenem.");
        if (Reserved.Any(s => key.StartsWith(s, StringComparison.Ordinal) || Collapse(key).StartsWith(Collapse(s), StringComparison.Ordinal)) || existing.Any(n => Key(n) == key))
            throw new InvalidOperationException("Název se příliš podobá existujícímu nebo vyhrazenému názvu.");
        var words = name.Split(' ', '-', '\'', '’').Select(Key).ToArray();
        for (var start = 0; start < words.Length; start++)
        {
            var word = "";
            for (var end = start; end < words.Length; end++)
            {
                word += words[end];
                if (Forbidden.Contains(Collapse(word)))
                    throw new InvalidOperationException("Zvolte název bez urážlivých výrazů.");
            }
        }
        return name;
    }

    private static string Collapse(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text)
            if (result.Length == 0 || result[^1] != c) result.Append(c);
        return result.ToString();
    }

    private static readonly HashSet<string> Forbidden = Blocked.Select(s => Collapse(Key(s))).ToHashSet(StringComparer.Ordinal);

    public static StateFlag Flag(StateFlag flag)
    {
        if (flag == null || flag.Pattern is not ("bands" or "pales" or "wedge" or "cross" or "diagonal" or "disc"))
            throw new InvalidOperationException("Vyberte některý ze vzorů vlajky.");
        var colors = new[] { flag.First, flag.Second, flag.Third };
        if (colors.Any(c => c is not { Length: 6 } || !c.All(char.IsAsciiHexDigit)))
            throw new InvalidOperationException("Každá barva musí mít šest šestnáctkových číslic.");
        var rgb = colors.Select(c => int.Parse(c, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToArray();
        static int Distance(int a, int b)
        {
            int r = (a >> 16) - (b >> 16), g = (a >> 8 & 255) - (b >> 8 & 255), blue = (a & 255) - (b & 255);
            return r * r + g * g + blue * blue;
        }
        if (Distance(rgb[0], rgb[1]) < 3600 || Distance(rgb[0], rgb[2]) < 3600 || Distance(rgb[1], rgb[2]) < 3600)
            throw new InvalidOperationException("Zvolte tři lépe rozlišitelné barvy.");
        var palette = string.Concat(rgb.Select(ColorGroup));
        if (flag.Pattern switch
        {
            "bands" => palette is "BRY" or "KRY" or "WBR" or "RBW" or "RWB" or "RWG" or "WGR" or "YBR" or "GBW" or "GWR",
            "pales" => palette is "BWR" or "GWR" or "KYR" or "BYR" or "GYR" or "GWO" or "OWG",
            "wedge" => palette is "WRB" or "BWR" or "RGK" or "KWR",
            "cross" => palette is "RWB" or "BWR",
            "disc" => palette is "WRK" or "RWK" or "RKW",
            _ => false
        })
            throw new InvalidOperationException("Tato kombinace připomíná vyhrazený symbol. Změňte vzor nebo barvy.");
        return new(flag.Pattern, flag.First.ToUpperInvariant(), flag.Second.ToUpperInvariant(), flag.Third.ToUpperInvariant());
    }

    private static char ColorGroup(int color)
    {
        int r = color >> 16, g = color >> 8 & 255, b = color & 255;
        if (Math.Min(r, Math.Min(g, b)) > 210) return 'W';
        if (Math.Max(r, Math.Max(g, b)) < 60) return 'K';
        if (r > 170 && g > 155 && b < 100) return 'Y';
        if (r > 190 && g is > 95 and < 156 && b < 95) return 'O';
        if (r > 135 && g < r * .52 && b < r * .55) return 'R';
        if (b > 75 && b > r * 1.65 && b > g * 1.25) return 'B';
        return g > 80 && g > r * 1.4 && g > b * 1.1 ? 'G' : '?';
    }
}

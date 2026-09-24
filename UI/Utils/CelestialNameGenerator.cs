using Godot;

namespace StellarEvolution.UI.Utils;

public static class CelestialNameGenerator
{
    // ------------------------------------------------------------
    // Initial syllables
    // ------------------------------------------------------------


    // Asked LLM to list them since it is their strong suit to find pattern in the English language, they are trained for it
    private static readonly string[] Prefixes =
    {
        // A
        "a", "al", "an", "ar", "as", "at",
        "ab", "ad", "ag", "av",
        "ala", "ale", "ali", "alo",
        "ana", "ane", "ani", "ano",
        "ara", "are", "ari", "aro",

        // B
        "ba", "bal", "ban", "bar",
        "be", "bel", "ben", "ber",
        "bi", "bil", "bin", "bir",
        "bo", "bol", "bon", "bor",
        "bu", "bul", "bun", "bur",

        // C
        "ca", "cal", "can", "car",
        "ce", "cel", "cen", "cer",
        "ci", "cil", "cin", "cir",
        "co", "col", "con", "cor",
        "cu", "cul", "cun", "cur",

        // D
        "da", "dal", "dan", "dar",
        "de", "del", "den", "der",
        "di", "dil", "din", "dir",
        "do", "dol", "don", "dor",
        "du", "dul", "dun", "dur",

        // F
        "fa", "fal", "fan", "far",
        "fe", "fel", "fen", "fer",
        "fi", "fil", "fin", "fir",
        "fo", "fol", "fon", "for",
        "fu", "ful", "fun", "fur",

        // G
        "ga", "gal", "gan", "gar",
        "ge", "gel", "gen", "ger",
        "gi", "gil", "gin", "gir",
        "go", "gol", "gon", "gor",
        "gu", "gul", "gun", "gur",

        // H
        "ha", "hal", "han", "har",
        "he", "hel", "hen", "her",
        "hi", "hil", "hin", "hir",
        "ho", "hol", "hon", "hor",
        "hu", "hul", "hun", "hur",

        // J
        "ja", "jal", "jan", "jar",
        "je", "jel", "jen", "jer",
        "ji", "jil", "jin", "jir",
        "jo", "jol", "jon", "jor",

        // K
        "ka", "kal", "kan", "kar",
        "ke", "kel", "ken", "ker",
        "ki", "kil", "kin", "kir",
        "ko", "kol", "kon", "kor",
        "ku", "kul", "kun", "kur",

        // L
        "la", "lal", "lan", "lar",
        "le", "lel", "len", "ler",
        "li", "lil", "lin", "lir",
        "lo", "lol", "lon", "lor",
        "lu", "lul", "lun", "lur",

        // M
        "ma", "mal", "man", "mar",
        "me", "mel", "men", "mer",
        "mi", "mil", "min", "mir",
        "mo", "mol", "mon", "mor",
        "mu", "mul", "mun", "mur",

        // N
        "na", "nal", "nan", "nar",
        "ne", "nel", "nen", "ner",
        "ni", "nil", "nin", "nir",
        "no", "nol", "non", "nor",
        "nu", "nul", "nun", "nur",

        // P
        "pa", "pal", "pan", "par",
        "pe", "pel", "pen", "per",
        "pi", "pil", "pin", "pir",
        "po", "pol", "pon", "por",
        "pu", "pul", "pun", "pur",

        // R
        "ra", "ral", "ran", "rar",
        "re", "rel", "ren", "rer",
        "ri", "ril", "rin", "rir",
        "ro", "rol", "ron", "ror",
        "ru", "rul", "run", "rur",

        // S
        "sa", "sal", "san", "sar",
        "se", "sel", "sen", "ser",
        "si", "sil", "sin", "sir",
        "so", "sol", "son", "sor",
        "su", "sul", "sun", "sur",

        // T
        "ta", "tal", "tan", "tar",
        "te", "tel", "ten", "ter",
        "ti", "til", "tin", "tir",
        "to", "tol", "ton", "tor",
        "tu", "tul", "tun", "tur",

        // V
        "va", "val", "van", "var",
        "ve", "vel", "ven", "ver",
        "vi", "vil", "vin", "vir",
        "vo", "vol", "von", "vor",
        "vu", "vul", "vun", "vur",

        // Z
        "za", "zal", "zan", "zar",
        "ze", "zel", "zen", "zer",
        "zi", "zil", "zin", "zir",
        "zo", "zol", "zon", "zor",
        "zu", "zul", "zun", "zur",

        // X
        "xa", "xal", "xan", "xar",
        "xe", "xel", "xen", "xer",
        "xi", "xil", "xin", "xir",
        "xo", "xol", "xon", "xor"
    };

    private static readonly string[] Middles =
    {
        // B
        "ba", "be", "bi", "bo", "bu",
        "bal", "bel", "bil", "bol", "bul",
        "ban", "ben", "bin", "bon", "bun",
        "bar", "ber", "bir", "bor", "bur",

        // C
        "ca", "ce", "ci", "co", "cu",
        "cal", "cel", "cil", "col", "cul",
        "can", "cen", "cin", "con", "cun",
        "car", "cer", "cir", "cor", "cur",

        // D
        "da", "de", "di", "do", "du",
        "dal", "del", "dil", "dol", "dul",
        "dan", "den", "din", "don", "dun",
        "dar", "der", "dir", "dor", "dur",

        // F
        "fa", "fe", "fi", "fo", "fu",
        "fal", "fel", "fil", "fol", "ful",
        "fan", "fen", "fin", "fon", "fun",
        "far", "fer", "fir", "for", "fur",

        // G
        "ga", "ge", "gi", "go", "gu",
        "gal", "gel", "gil", "gol", "gul",
        "gan", "gen", "gin", "gon", "gun",
        "gar", "ger", "gir", "gor", "gur",

        // H
        "ha", "he", "hi", "ho", "hu",
        "hal", "hel", "hil", "hol", "hul",
        "han", "hen", "hin", "hon", "hun",
        "har", "her", "hir", "hor", "hur",

        // J
        "ja", "je", "ji", "jo",
        "jal", "jel", "jil", "jol",
        "jan", "jen", "jin", "jon",
        "jar", "jer", "jir", "jor",

        // K
        "ka", "ke", "ki", "ko", "ku",
        "kal", "kel", "kil", "kol", "kul",
        "kan", "ken", "kin", "kon", "kun",
        "kar", "ker", "kir", "kor", "kur",

        // L
        "la", "le", "li", "lo", "lu",
        "lal", "lel", "lil", "lol", "lul",
        "lan", "len", "lin", "lon", "lun",
        "lar", "ler", "lir", "lor", "lur",

        // M
        "ma", "me", "mi", "mo", "mu",
        "mal", "mel", "mil", "mol", "mul",
        "man", "men", "min", "mon", "mun",
        "mar", "mer", "mir", "mor", "mur",

        // N
        "na", "ne", "ni", "no", "nu",
        "nal", "nel", "nil", "nol", "nul",
        "nan", "nen", "nin", "non", "nun",
        "nar", "ner", "nir", "nor", "nur",

        // P
        "pa", "pe", "pi", "po", "pu",
        "pal", "pel", "pil", "pol", "pul",
        "pan", "pen", "pin", "pon", "pun",
        "par", "per", "pir", "por", "pur",

        // R
        "ra", "re", "ri", "ro", "ru",
        "ral", "rel", "ril", "rol", "rul",
        "ran", "ren", "rin", "ron", "run",
        "rar", "rer", "rir", "ror", "rur",

        // S
        "sa", "se", "si", "so", "su",
        "sal", "sel", "sil", "sol", "sul",
        "san", "sen", "sin", "son", "sun",
        "sar", "ser", "sir", "sor", "sur",

        // T
        "ta", "te", "ti", "to", "tu",
        "tal", "tel", "til", "tol", "tul",
        "tan", "ten", "tin", "ton", "tun",
        "tar", "ter", "tir", "tor", "tur",

        // V
        "va", "ve", "vi", "vo", "vu",
        "val", "vel", "vil", "vol", "vul",
        "van", "ven", "vin", "von", "vun",
        "var", "ver", "vir", "vor", "vur",

        // Z
        "za", "ze", "zi", "zo", "zu",
        "zal", "zel", "zil", "zol", "zul",
        "zan", "zen", "zin", "zon", "zun",
        "zar", "zer", "zir", "zor", "zur",

        // X
        "xa", "xe", "xi", "xo",
        "xal", "xel", "xil", "xol",
        "xan", "xen", "xin", "xon",
        "xar", "xer", "xir", "xor",

        // Softer compound-like middles
        "ia", "ie", "io", "ia",
        "ara", "ere", "iri", "oro", "uru",
        "ela", "ele", "eli", "elo",
        "ala", "ale", "ali", "alo",
        "ana", "ane", "ani", "ano",
        "era", "ere", "eri", "ero",
        "ora", "ore", "ori", "oro"
    };

    private static readonly string[] Endings =
    {
        // Simple vowels
        "a", "e", "i", "o", "u",

        // Nasal
        "an", "en", "in", "on", "un",
        "ian", "ien", "ion", "ian",
        "ean", "eon", "aon", "uan",

        // R
        "ar", "er", "ir", "or", "ur",
        "air", "eir", "oir", "aur", "eur",
        "iar", "ier", "ior", "iar",
        "uar", "uer", "uir", "uor",

        // L
        "al", "el", "il", "ol", "ul",
        "ial", "iel", "iol", "ial",
        "ual", "uel", "uil", "uol",

        // S
        "as", "es", "is", "os", "us",
        "ias", "ies", "ios", "ias",
        "aus", "eus", "ius", "ous",

        // M
        "am", "em", "im", "om", "um",
        "iam", "iem", "iom",
        "aum", "eum", "ium", "oum",

        // Open combinations
        "ia", "ie", "ii", "io", "iu",
        "ea", "ee", "ei", "eo", "eu",
        "ai", "ae", "ao", "au",
        "oa", "oe", "oi", "ou",
        "ua", "ue", "ui", "uo",

        // Three-vowel endings
        "aya", "eya", "iya", "oya", "uya",
        "aea", "eia", "eoa", "iaa", "ioa",
        "oia", "oue", "uai", "uei",

        // -ia / -ea families
        "aria", "eria", "iria", "oria", "uria",
        "alia", "elia", "ilia", "olia", "ulia",
        "anea", "enea", "inea", "onea", "unea",

        // Classical / astronomical-feeling
        "aris", "eris", "iris", "oris", "uris",
        "arus", "erus", "irus", "orus", "urus",
        "ian", "ien", "ion", "eon", "aon",
        "ius", "eus", "aus", "ois", "uis",

        // Longer endings
        "aria", "eria", "oria", "uria",
        "aria", "elia", "elia", "ilia",
        "alia", "olia", "ulia",

        // More alien but still pronounceable
        "ael", "aer", "aen",
        "eal", "ear", "ean",
        "ial", "iar", "ian",
        "oal", "oar", "oan",
        "ual", "uar", "uan",

        "ael", "aer", "aion",
        "eia", "eon", "eor",
        "iax", "iex", "iox",
        "oia", "oer", "oan",
        "uor", "uen", "uis"
    };
    public static string Generate(ulong seed)
    {
        ulong state = seed;

        int form = (int)(Next(ref state) % 20);

        string name = form switch
        {
            < 2 => GenerateTwoSyllables(ref state),
            < 18 => GenerateThreeSyllables(ref state),
            _ => GenerateFourSyllables(ref state)
        };

        return name.Capitalize();
    }

    private static string GenerateTwoSyllables(ref ulong state)
    {
        for (int attempt = 0; attempt < 16; attempt++)
        {
            string prefix = Pick(Prefixes, ref state);
            string ending = Pick(Endings, ref state);

            string result = prefix + ending;

            if (IsGoodName(result) &&
                CountSyllables(result) == 2)
            {
                return result;
            }
        }

        string fallbackPrefix = Pick(
            [
                "bel", "cal", "cor", "del",
                "gal", "hel", "kel", "lor",
                "mer", "nor", "per", "sel",
                "sol", "tel", "val", "vel",
                "zel", "zen"
            ],
            ref state);

        string fallbackEnding = Pick(
            [
                "a", "an", "ar", "en",
                "er", "ia", "is", "on",
                "or", "us"
            ],
            ref state);

        return fallbackPrefix + fallbackEnding;
    }

    private static string GenerateThreeSyllables(ref ulong state)
    {
        for (int attempt = 0; attempt < 16; attempt++)
        {
            string prefix = Pick(Prefixes, ref state);
            string middle = Pick(Middles, ref state);
            string ending = Pick(Endings, ref state);

            string result = prefix + middle + ending;

            if (IsGoodName(result) &&
                CountSyllables(result) == 3)
            {
                return result;
            }
        }

        return GenerateTwoSyllables(ref state);
    }

    private static string GenerateFourSyllables(ref ulong state)
    {
        for (int attempt = 0; attempt < 24; attempt++)
        {
            string prefix = Pick(Prefixes, ref state);
            string middle1 = Pick(Middles, ref state);
            string middle2 = Pick(Middles, ref state);
            string ending = Pick(Endings, ref state);

            string result =
                prefix +
                middle1 +
                middle2 +
                ending;

            if (IsGoodName(result) &&
                CountSyllables(result) == 4)
            {
                return result;
            }
        }
        return GenerateThreeSyllables(ref state);
    }

    // Suggested by AI
    private static bool IsGoodName(string name)
    {
        if (name.Length < 4)
            return false;

        // Keep names reasonably short even when they have
        // four syllables.
        if (name.Length > 12)
            return false;

        // Avoid excessive repeated vowels.
        if (ContainsTriple(name, 'a') ||
            ContainsTriple(name, 'e') ||
            ContainsTriple(name, 'i') ||
            ContainsTriple(name, 'o') ||
            ContainsTriple(name, 'u'))
        {
            return false;
        }

        // Avoid awkward repeated vowels.
        if (name.Contains("aa") ||
            name.Contains("ee") ||
            name.Contains("ii") ||
            name.Contains("oo") ||
            name.Contains("uu"))
        {
            return false;
        }

        // Avoid repeated consonants that tend to look artificial.
        if (name.Contains("bb") ||
            name.Contains("cc") ||
            name.Contains("dd") ||
            name.Contains("ff") ||
            name.Contains("gg") ||
            name.Contains("hh") ||
            name.Contains("kk") ||
            name.Contains("ll") ||
            name.Contains("mm") ||
            name.Contains("nn") ||
            name.Contains("pp") ||
            name.Contains("rr") ||
            name.Contains("ss") ||
            name.Contains("tt") ||
            name.Contains("vv") ||
            name.Contains("zz"))
        {
            return false;
        }

        // Avoid particularly ugly vowel sequences.
        if (name.Contains("aeae") ||
            name.Contains("iaia") ||
            name.Contains("ioio") ||
            name.Contains("oaoa"))
        {
            return false;
        }

        return true;
    }

    private static bool ContainsTriple(string value, char c)
    {
        return value.Contains(new string(c, 3));
    }

    // Suggested by AI
    // ------------------------------------------------------------
    // Syllable counting (Vowel Runs)
    // ------------------------------------------------------------
    private static int CountSyllables(string name)
    {
        int count = 0;
        bool wasVowel = false;

        foreach (char c in name)
        {
            bool isVowel =
                c is 'a' or 'e' or 'i' or 'o' or 'u';

            if (isVowel && !wasVowel)
                count++;

            wasVowel = isVowel;
        }

        return count;
    }


    private static string Pick(
        string[] array,
        ref ulong state)
    {
        return array[
            (int)(Next(ref state) % (ulong)array.Length)
        ];
    }

    private static ulong Next(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;

        ulong z = state;

        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;

        return z;
    }
}
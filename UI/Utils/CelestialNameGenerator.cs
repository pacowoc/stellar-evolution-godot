using System;

namespace StellarEvolution.UI.Utils;

/// <summary>
/// Generates deterministic, natural-sounding celestial names blending Greco-Latin
/// astronomical nomenclature with classical Arabic star-name cadence.
/// </summary>
public static class CelestialNameGenerator
{
	private readonly record struct WeightedText(string Text, int CumulativeWeight);

	private readonly record struct WeightedOnset(
		string Text,
		int CumulativeWeight,
		bool IsCluster,
		bool IsAccent);

	private readonly record struct WeightedBridge(
		string Text,
		int CumulativeWeight,
		bool IsAccent);

	private readonly record struct WeightedEnding(
		string Text,
		int CumulativeWeight,
		bool IsTwoSyllable,
		bool NeedsSmoothPrev);

	private readonly struct WeightedTable<T>(T[] entries, int totalWeight)
	{
		public readonly T[] Entries = entries;
		public readonly int TotalWeight = totalWeight;
	}

	// ------------------------------------------------------------
	// A. Greco-Latin Astronomical Track
	// ------------------------------------------------------------

	private static readonly WeightedTable<WeightedOnset> GlOnsets = BuildOnsets(
	[
		("", 18, false, false),
		// Smooth singles
		("c", 14, false, false), ("v", 14, false, false), ("l", 13, false, false),
		("s", 13, false, false), ("m", 12, false, false), ("n", 11, false, false),
		("t", 11, false, false), ("r", 11, false, false), ("d", 10, false, false),
		("h", 7, false, false),
		// Accent singles
		("p", 6, false, true), ("b", 3, false, true), ("f", 3, false, true),
		("g", 2, false, true), ("z", 2, false, true),
		("th", 6, false, true), ("ph", 4, false, true), ("ch", 3, false, true),
		// Noble initial clusters
		("cr", 4, true, false), ("tr", 4, true, false), ("dr", 4, true, false),
		("pr", 3, true, true), ("cl", 3, true, false), ("st", 4, true, false),
		("sp", 2, true, true), ("str", 2, true, false),
	]);

	private static readonly WeightedTable<WeightedText> GlInitVowelsOpen = BuildTexts(
	[
		("a", 30), ("e", 22), ("o", 22), ("i", 10), ("u", 4),
		("au", 8), ("ae", 6), ("eu", 4),
	]);

	private static readonly WeightedTable<WeightedText> GlInitVowelsCons = BuildTexts(
	[
		("a", 31), ("e", 25), ("i", 20), ("o", 20), ("u", 4),
		("ae", 3), ("au", 2),
	]);

	private static readonly WeightedTable<WeightedText> GlMedVowels = BuildTexts(
	[
		("a", 29), ("e", 26), ("i", 24), ("o", 18), ("u", 3),
	]);

	private static readonly WeightedTable<WeightedBridge> GlSmoothBridges = BuildBridges(
	[
		("l", 22, false), ("r", 22, false), ("n", 20, false), ("s", 16, false),
		("t", 14, false), ("m", 14, false), ("v", 14, false), ("d", 12, false),
		("c", 10, false),
	]);

	private static readonly WeightedTable<WeightedBridge> GlAllSingleBridges = BuildBridges(
	[
		("l", 22, false), ("r", 22, false), ("n", 20, false), ("s", 16, false),
		("t", 14, false), ("m", 14, false), ("v", 14, false), ("d", 12, false),
		("c", 10, false),
		("p", 5, true), ("b", 3, true), ("f", 3, true), ("g", 2, true),
		("z", 2, true), ("th", 6, true), ("ph", 4, true), ("ch", 3, true),
	]);

	private static readonly WeightedTable<WeightedBridge> GlClusterBridges = BuildBridges(
	[
		// Liquid + C
		("ld", 8, false), ("lt", 8, false), ("lm", 6, false), ("lv", 8, false),
		("ls", 6, false), ("lc", 5, false),
		("rd", 8, false), ("rt", 8, false), ("rm", 7, false), ("rn", 7, false),
		("rv", 8, false), ("rs", 7, false), ("rc", 6, false),
		// Nasal + C
		("nd", 11, false), ("nt", 10, false), ("nc", 7, false), ("ns", 7, false),
		("mp", 2, true), ("mb", 2, true),
		// Sibilant + stop
		("st", 9, false), ("sp", 3, true),
		// Stop + liquid
		("tr", 8, false), ("dr", 8, false), ("cr", 5, false), ("pr", 4, true),
		("cl", 4, false), ("thr", 3, true),
		// Classical geminates
		("ll", 11, false), ("rr", 8, false), ("ss", 8, false), ("nn", 6, false),
	]);

	private static readonly WeightedTable<WeightedEnding> GlNomEndings = BuildEndings(
	[
		// 1-syllable
		("a", 22, false, false), ("is", 18, false, false), ("us", 18, false, false),
		("on", 16, false, false), ("or", 14, false, false), ("as", 12, false, false),
		("es", 11, false, false), ("os", 12, false, false), ("en", 12, false, false),
		("an", 12, false, false), ("ar", 11, false, false), ("er", 9, false, false),
		("al", 10, false, false), ("el", 10, false, false), ("um", 9, false, false),
		("in", 7, false, false), ("ir", 6, false, false), ("il", 6, false, false),
		("ol", 6, false, false), ("o", 7, false, false), ("ax", 4, false, false),
		("ix", 5, false, false), ("ens", 5, false, false), ("ans", 4, false, false),
		("ath", 4, false, false), ("eth", 4, false, false),
		// 2-syllable
		("ia", 18, true, false), ("ea", 11, true, false), ("io", 6, true, false),
		("ion", 14, true, false), ("ian", 10, true, false), ("ius", 12, true, false),
		("eus", 10, true, false), ("aus", 5, true, false), ("ium", 8, true, false),
		("ior", 8, true, false), ("ial", 6, true, false), ("iel", 5, true, false),
		("ias", 6, true, false), ("eia", 5, true, false), ("eis", 5, true, false),
	]);

	private static readonly WeightedTable<WeightedEnding> GlGenEndings = BuildEndings(
	[
		// 1-syllable
		("is", 20, false, false), ("ae", 20, false, false),
		("i", 16, false, false), ("ei", 10, false, false),
		// 2-syllable
		("orum", 16, true, false), ("arum", 12, true, false), ("onis", 14, true, false),
		("aris", 15, true, false), ("eris", 12, true, false), ("oris", 13, true, false),
		("uris", 8, true, false), ("ani", 10, true, false), ("eni", 10, true, false),
		("ini", 8, true, false), ("oni", 9, true, false), ("ari", 10, true, false),
		("eri", 9, true, false), ("ori", 9, true, false), ("ali", 8, true, false),
		("eli", 8, true, false), ("iae", 12, true, false), ("ium", 8, true, false),
		("entis", 6, true, false), ("antis", 5, true, false),
		("idis", 7, true, false), ("adis", 5, true, false),
	]);

	// ------------------------------------------------------------
	// B. Classical Arabic IAU Star-Name Track
	// ------------------------------------------------------------

	private static readonly WeightedTable<WeightedOnset> ArOnsets = BuildOnsets(
	[
		// Smooth
		("", 16, false, false), ("m", 16, false, false), ("s", 16, false, false),
		("r", 14, false, false), ("n", 14, false, false), ("h", 12, false, false),
		("d", 11, false, false), ("t", 10, false, false), ("l", 9, false, false),
		("c", 5, false, false),
		// Accent
		("b", 6, false, true), ("k", 6, false, true), ("z", 7, false, true),
		("f", 5, false, true), ("sh", 7, false, true), ("th", 3, false, true),
	]);

	private static readonly WeightedTable<WeightedOnset> ArArticleOnsets = BuildOnsets(
	[
		// Smooth
		("d", 14, false, false), ("t", 14, false, false), ("n", 14, false, false),
		("r", 12, false, false), ("s", 12, false, false), ("m", 12, false, false),
		("h", 10, false, false), ("c", 7, false, false),
		// Accent
		("k", 7, false, true), ("f", 7, false, true), ("b", 6, false, true),
		("g", 4, false, true), ("z", 6, false, true), ("sh", 6, false, true),
		("ph", 4, false, true), ("th", 4, false, true),
	]);

	private static readonly WeightedTable<WeightedText> ArVowels = BuildTexts(
	[
		("a", 44), ("i", 24), ("e", 18), ("u", 8), ("o", 6),
	]);

	private static readonly WeightedTable<WeightedBridge> ArSmoothBridges = BuildBridges(
	[
		("r", 21, false), ("n", 20, false), ("l", 19, false), ("m", 17, false),
		("d", 14, false), ("s", 14, false), ("t", 12, false), ("h", 9, false),
	]);

	private static readonly WeightedTable<WeightedBridge> ArAllSingleBridges = BuildBridges(
	[
		("r", 21, false), ("n", 20, false), ("l", 19, false), ("m", 17, false),
		("d", 14, false), ("s", 14, false), ("t", 12, false), ("h", 9, false),
		("b", 6, true), ("k", 5, true), ("z", 7, true), ("f", 5, true),
		("sh", 6, true), ("dh", 4, true), ("th", 4, true), ("ph", 3, true),
	]);

	private static readonly WeightedTable<WeightedBridge> ArClusterBridges = BuildBridges(
	[
		("dr", 8, false), ("tr", 6, false), ("br", 5, true), ("fr", 4, true),
		("nd", 8, false), ("nt", 7, false), ("nk", 5, true), ("ns", 6, false),
		("rd", 8, false), ("rt", 7, false), ("rk", 5, true), ("rm", 7, false),
		("rn", 7, false), ("rs", 6, false), ("rf", 4, true), ("rb", 4, true),
		("ld", 7, false), ("lt", 6, false), ("lm", 6, false), ("ln", 5, false),
		("lk", 4, true), ("ls", 5, false), ("st", 7, false), ("sr", 5, false),
		("sn", 4, false), ("ss", 6, false), ("rr", 6, false), ("ll", 6, false),
		("nn", 5, false),
	]);

	private static readonly WeightedTable<WeightedEnding> ArEndings = BuildEndings(
	[
		// 1-syllable smooth-compatible
		("ar", 18, false, false), ("ir", 15, false, false), ("er", 10, false, false),
		("or", 7, false, false), ("an", 18, false, false), ("in", 14, false, false),
		("en", 10, false, false), ("al", 15, false, false), ("il", 12, false, false),
		("el", 10, false, false), ("ah", 11, false, false), ("ath", 9, false, false),
		("as", 10, false, false), ("is", 10, false, false), ("am", 10, false, false),
		("im", 8, false, false), ("a", 15, false, false), ("air", 11, false, false),
		("ail", 9, false, false), ("aid", 7, false, false),
		// 1-syllable requiring smooth preceding bridge
		("ach", 8, false, true), ("ad", 9, false, true), ("id", 8, false, true),
		("ab", 8, false, true), ("eb", 7, false, true), ("ak", 8, false, true),
		("ik", 6, false, true), ("at", 7, false, true), ("az", 6, false, true),
		// 2-syllable
		("ara", 10, true, false), ("ira", 10, true, false), ("ena", 8, true, false),
		("ana", 8, true, false), ("ola", 7, true, false), ("arin", 6, true, false),
		("iran", 6, true, false), ("amir", 5, true, false),
	]);

	// ------------------------------------------------------------
	// C. Astronomical Designations & Qualifiers
	// ------------------------------------------------------------

	private static readonly string[] GreekLetters =
	[
		"Alpha", "Beta", "Gamma", "Delta", "Epsilon", "Zeta",
		"Eta", "Theta", "Iota", "Kappa", "Lambda", "Mu",
		"Nu", "Xi", "Omicron", "Pi", "Rho", "Sigma",
		"Tau", "Upsilon", "Phi", "Chi", "Psi", "Omega",
	];

	private static readonly string[] BayerQualifiers =
	[
		"Major", "Minor", "Borealis", "Australis", "Centralis",
		"Superior", "Inferior", "Oriens", "Occidens", "Polaris",
		"Anterior", "Posterior", "Ulterior", "Primaris",
		"Prima", "Secunda", "Media", "Ultima",
	];

	private static readonly string[] QualifiersUniversal =
	[
		"Major", "Minor", "Borealis", "Australis", "Centralis",
		"Superior", "Inferior", "Oriens", "Occidens", "Polaris",
		"Anterior", "Posterior", "Ulterior", "Primaris",
	];

	private static readonly string[] QualifiersFeminine =
	[
		"Prima", "Secunda", "Tertia", "Ultima", "Magna",
		"Media", "Nova", "Profunda", "Alta", "Vera",
	];

	private static readonly string[] QualifiersMasculine =
	[
		"Primus", "Secundus", "Tertius", "Ultimus", "Magnus",
		"Medius", "Novus", "Profundus", "Altus", "Verus",
	];

	private static readonly string[] QualifiersNeuter =
	[
		"Primum", "Secundum", "Ultimum", "Magnum", "Medium",
		"Novum", "Profundum", "Australe", "Boreale",
	];

	// ------------------------------------------------------------
	// Phonotactic filter tables
	// ------------------------------------------------------------

	private static readonly string[] ForbiddenSubstrings =
	[
		"fuc", "fuk", "shit", "cock", "dick", "cunt", "piss", "slut", "whor",
		"porn", "rape", "nazi", "anal", "anus", "penis", "panis", "vulv", "clit",
		"tits", "boob", "arse", "bitch", "bastard", "jizz", "twat", "kike", "nigg",
		"sex", "suck", "poop", "crap", "fart", "turd", "tion", "fec",
	];

	private static readonly string[] AwkwardSequences =
	[
		"yi", "iy", "hh", "vv", "zz", "kk", "cc", "gg", "bb", "dd", "ff", "mm",
		"pp", "tt", "thh", "phh", "shh", "chh", "dhh", "xx", "cx", "zx", "sx",
		"bx", "fx", "gx", "gu", "bu", "fu", "pu", "ku", "zu", "vu", "wu", "yu",
	];

	private static readonly string[] FallbackOnsets =
	[
		"ca", "va", "la", "sa", "ma", "na", "ta", "ra", "da", "ve", "se", "le",
		"me", "ne", "te", "re", "co", "lo", "so", "mo", "no", "to", "ro", "vo",
	];

	private static readonly string[] FallbackBridges =
	[
		"l", "r", "n", "m", "s", "t", "v", "d", "c",
	];

	private static readonly string[] FallbackVowels = ["a", "e", "i", "o"];

	private static readonly string[] FallbackNomEndings =
	[
		"a", "is", "us", "on", "or", "as", "es", "os", "en", "an", "ar", "er", "al", "el", "ia", "ea", "ion",
	];

	private static readonly string[] FallbackGenEndings =
	[
		"is", "ae", "i", "ei", "orum", "arum", "onis", "aris", "eris", "oris", "ani", "eni", "ari", "eri", "ori",
	];

	// ------------------------------------------------------------
	// Public API
	// ------------------------------------------------------------

	public static string Generate(ulong seed)
	{
		ulong state = seed;
		int roll = (int)(Next(ref state) % 100UL);

		Span<char> output = stackalloc char[64];
		Span<char> word1 = stackalloc char[24];
		Span<char> word2 = stackalloc char[24];
		int outLen = 0;

		if (roll < 46)
		{
			// 46% — Classical Binomial: <Proper> <Genitive>
			int b1 = Next(ref state) % 100UL < 42UL ? 1 : 2;
			int len1 = WriteProperWord(word1, ref state, b1, maxLen: 10, keepFullDepth: false);

			int b2 = Next(ref state) % 100UL < 38UL ? 1 : 2;
			int len2 = WriteGlWord(word2, ref state, b2, genitive: true, maxLen: 10, keepFullDepth: false);

			if (StartsWithSamePrefix(word1[..len1], word2[..len2], 3))
			{
				len2 = WriteGlWord(word2, ref state, 2, genitive: true, maxLen: 10, keepFullDepth: false);
			}

			TryAppend(output, ref outLen, word1[..len1]);
			TryAppend(output, ref outLen, ' ');
			TryAppend(output, ref outLen, word2[..len2]);
		}
		else if (roll < 66)
		{
			// 20% — Paired Supercluster: <Proper>-<Proper>
			int b1 = Next(ref state) % 100UL < 50UL ? 1 : 2;
			int len1 = WriteProperWord(word1, ref state, b1, maxLen: 9, keepFullDepth: false);

			int b2 = Next(ref state) % 100UL < 50UL ? 1 : 2;
			int len2 = WriteProperWord(word2, ref state, b2, maxLen: 9, keepFullDepth: false);

			if (StartsWithSamePrefix(word1[..len1], word2[..len2], 3))
			{
				len2 = WriteProperWord(word2, ref state, 2, maxLen: 9, keepFullDepth: false);
			}

			TryAppend(output, ref outLen, word1[..len1]);
			TryAppend(output, ref outLen, '-');
			TryAppend(output, ref outLen, word2[..len2]);
		}
		else if (roll < 80)
		{
			// 14% — Bayer Designation: <Greek> <Genitive> [Qualifier]
			string greek = GreekLetters[(int)(Next(ref state) % (ulong)GreekLetters.Length)];

			int b = Next(ref state) % 100UL < 35UL ? 2 : 3;
			int len = WriteGlWord(word1, ref state, b, genitive: true, maxLen: 11, keepFullDepth: b == 3);

			if (StartsWithSamePrefix(greek.AsSpan(), word1[..len], 2))
			{
				len = WriteGlWord(word1, ref state, b, genitive: true, maxLen: 11, keepFullDepth: b == 3);
			}

			TryAppend(output, ref outLen, greek.AsSpan());
			TryAppend(output, ref outLen, ' ');
			TryAppend(output, ref outLen, word1[..len]);

			if (Next(ref state) % 100UL < 38UL)
			{
				string qualifier = BayerQualifiers[(int)(Next(ref state) % (ulong)BayerQualifiers.Length)];
				TryAppend(output, ref outLen, ' ');
				TryAppend(output, ref outLen, qualifier.AsSpan());
			}
		}
		else if (roll < 91)
		{
			// 11% — Qualified Proper Name: <Proper> <MatchedQualifier>
			int b = Next(ref state) % 100UL < 40UL ? 2 : 3;
			int len = WriteProperWord(word1, ref state, b, maxLen: 11, keepFullDepth: b == 3);
			string qualifier = PickQualifier(word1[..len], ref state);

			TryAppend(output, ref outLen, word1[..len]);
			TryAppend(output, ref outLen, ' ');
			TryAppend(output, ref outLen, qualifier.AsSpan());
		}
		else
		{
			// 9% — Standalone Proper Name
			outLen = WriteProperWord(output, ref state, numBridges: 3, maxLen: 12, keepFullDepth: true);
		}

		return new string(output[..outLen]);
	}

	// ------------------------------------------------------------
	// Word Builders
	// ------------------------------------------------------------

	private static int WriteProperWord(
		Span<char> dest,
		ref ulong state,
		int numBridges,
		int maxLen,
		bool keepFullDepth)
	{
		return Next(ref state) % 100UL < 67UL
			? WriteGlWord(dest, ref state, numBridges, genitive: false, maxLen, keepFullDepth)
			: WriteArWord(dest, ref state, numBridges, maxLen, keepFullDepth);
	}

	private static int WriteGlWord(
		Span<char> dest,
		ref ulong state,
		int numBridges,
		bool genitive,
		int maxLen,
		bool keepFullDepth)
	{
		WeightedTable<WeightedEnding> endings = genitive ? GlGenEndings : GlNomEndings;
		int minLen = numBridges >= 2 ? 6 : 5;
		Span<char> candidate = stackalloc char[32];

		for (int attempt = 0; attempt < 32; attempt++)
		{
			int pos = 0;

			WeightedOnset onset = Pick(GlOnsets, ref state);
			if (!TryAppend(candidate, ref pos, onset.Text.AsSpan()))
				continue;

			int accentCount = onset.IsAccent ? 1 : 0;
			int maxAccents = numBridges <= 2 ? 1 : 2;
			ReadOnlySpan<char> prevCons = onset.Text.AsSpan();
			bool prevWasAccent = onset.IsAccent;
			bool usedDiphthong = false;

			if (onset.Text.Length == 0)
			{
				string vowel = Pick(GlInitVowelsOpen, ref state).Text;
				usedDiphthong = vowel.Length >= 2;
				if (!TryAppend(candidate, ref pos, vowel.AsSpan()))
					continue;
			}
			else if (onset.Text.Length == 1 && IsGlYCapable(onset.Text[0]) && Next(ref state) % 100UL < 9UL)
			{
				if (!TryAppend(candidate, ref pos, 'y'))
					continue;
			}
			else
			{
				string vowel = Pick(GlInitVowelsCons, ref state).Text;
				usedDiphthong = vowel.Length >= 2;
				if (!TryAppend(candidate, ref pos, vowel.AsSpan()))
					continue;
			}

			WeightedEnding ending = Pick(endings, ref state);
			int effBridges = numBridges;
			int effMaxLen = maxLen;
			if (numBridges >= 3 && ending.IsTwoSyllable)
			{
				if (keepFullDepth)
					effMaxLen = maxLen + 1;
				else
					effBridges = numBridges - 1;
			}

			int clusterSlot = -1;
			if (!onset.IsCluster && !usedDiphthong && effBridges > 0 && Next(ref state) % 100UL < 38UL)
			{
				clusterSlot = (int)(Next(ref state) % (ulong)effBridges);
			}

			bool ok = true;
			for (int bIdx = 0; bIdx < effBridges; bIdx++)
			{
				WeightedBridge bridge;
				if (bIdx == clusterSlot)
				{
					bridge = Pick(GlClusterBridges, ref state);
					if (bridge.IsAccent && (prevWasAccent || accentCount >= maxAccents))
						bridge = Pick(GlSmoothBridges, ref state);
				}
				else
				{
					bridge = (prevWasAccent || accentCount >= maxAccents)
						? Pick(GlSmoothBridges, ref state)
						: Pick(GlAllSingleBridges, ref state);
				}

				if (SharesConsonant(prevCons, bridge.Text.AsSpan()))
				{
					ok = false;
					break;
				}

				prevCons = bridge.Text.AsSpan();
				prevWasAccent = bridge.IsAccent;
				if (bridge.IsAccent)
					accentCount++;

				if (!TryAppend(candidate, ref pos, bridge.Text.AsSpan()))
				{
					ok = false;
					break;
				}

				if (bIdx < effBridges - 1)
				{
					string medVowel = Pick(GlMedVowels, ref state).Text;
					if (!TryAppend(candidate, ref pos, medVowel.AsSpan()))
					{
						ok = false;
						break;
					}
				}
			}

			if (!ok)
				continue;

			string endText = ending.Text;
			if (endText.Length >= 2 && !IsVowel(endText[^1]) && prevCons.IndexOf(endText[^1]) >= 0)
				continue;

			if (!TryAppend(candidate, ref pos, endText.AsSpan()))
				continue;

			if (IsEuphonious(candidate[..pos], minLen, effMaxLen))
			{
				return CopyCapitalized(candidate[..pos], dest);
			}
		}

		return WriteFallbackWord(dest, ref state, genitive);
	}

	private static int WriteArWord(
		Span<char> dest,
		ref ulong state,
		int numBridges,
		int maxLen,
		bool keepFullDepth)
	{
		int minLen = numBridges >= 2 ? 6 : 5;
		Span<char> candidate = stackalloc char[32];
		ulong articleChance = keepFullDepth ? 22UL : 32UL;

		for (int attempt = 0; attempt < 32; attempt++)
		{
			int pos = 0;
			bool useArticle = numBridges >= 2 && Next(ref state) % 100UL < articleChance;
			bool usedCluster = false;
			int accentCount = 0;
			int maxAccents = numBridges <= 2 ? 1 : 2;
			bool prevWasAccent = false;
			string prevCons;
			bool prevIncludesL = false;
			int effBridges;

			if (useArticle)
			{
				string article = Next(ref state) % 100UL < 82UL ? "al" : "el";
				WeightedOnset onset = Pick(ArArticleOnsets, ref state);
				if (!TryAppend(candidate, ref pos, article.AsSpan()) ||
					!TryAppend(candidate, ref pos, onset.Text.AsSpan()))
					continue;

				usedCluster = true;
				prevCons = onset.Text;
				prevIncludesL = true;
				prevWasAccent = onset.IsAccent;
				if (onset.IsAccent)
					accentCount++;

				string vowel = Pick(ArVowels, ref state).Text;
				if (!TryAppend(candidate, ref pos, vowel.AsSpan()))
					continue;

				effBridges = (keepFullDepth || numBridges >= 3) ? 2 : 1;
			}
			else
			{
				WeightedOnset onset = Pick(ArOnsets, ref state);
				if (!TryAppend(candidate, ref pos, onset.Text.AsSpan()))
					continue;

				prevCons = onset.Text;
				prevWasAccent = onset.IsAccent;
				if (onset.IsAccent)
					accentCount++;

				string vowel = Pick(ArVowels, ref state).Text;
				if (!TryAppend(candidate, ref pos, vowel.AsSpan()))
					continue;

				effBridges = numBridges;
			}

			WeightedEnding ending = Pick(ArEndings, ref state);
			if (!keepFullDepth && effBridges >= 2 && ending.IsTwoSyllable && !useArticle)
				effBridges--;

			int clusterSlot = -1;
			if (!usedCluster && effBridges >= 1 && Next(ref state) % 100UL < 34UL)
			{
				clusterSlot = (int)(Next(ref state) % (ulong)effBridges);
			}

			bool ok = true;
			for (int bIdx = 0; bIdx < effBridges; bIdx++)
			{
				bool isLast = bIdx == effBridges - 1;
				WeightedBridge bridge;

				if (bIdx == clusterSlot && !(isLast && ending.NeedsSmoothPrev))
				{
					bridge = Pick(ArClusterBridges, ref state);
					if (bridge.IsAccent && (prevWasAccent || accentCount >= maxAccents))
						bridge = Pick(ArSmoothBridges, ref state);
				}
				else
				{
					bridge = ((isLast && ending.NeedsSmoothPrev) || prevWasAccent || accentCount >= maxAccents)
						? Pick(ArSmoothBridges, ref state)
						: Pick(ArAllSingleBridges, ref state);
				}

				if ((prevIncludesL && bridge.Text.Contains('l')) ||
					SharesConsonant(prevCons.AsSpan(), bridge.Text.AsSpan()))
				{
					ok = false;
					break;
				}

				prevCons = bridge.Text;
				prevIncludesL = false;
				prevWasAccent = bridge.IsAccent;
				if (bridge.IsAccent)
					accentCount++;

				if (!TryAppend(candidate, ref pos, bridge.Text.AsSpan()))
				{
					ok = false;
					break;
				}

				if (bIdx < effBridges - 1)
				{
					string medVowel = Pick(ArVowels, ref state).Text;
					if (!TryAppend(candidate, ref pos, medVowel.AsSpan()))
					{
						ok = false;
						break;
					}
				}
			}

			if (!ok)
				continue;

			string endText = ending.Text;
			if (endText.Length >= 2 && !IsVowel(endText[^1]) &&
				(prevCons.IndexOf(endText[^1]) >= 0 || (prevIncludesL && endText[^1] == 'l')))
				continue;

			if (!TryAppend(candidate, ref pos, endText.AsSpan()))
				continue;

			if (IsEuphonious(candidate[..pos], minLen, maxLen))
			{
				return CopyCapitalized(candidate[..pos], dest);
			}
		}

		return WriteFallbackWord(dest, ref state, genitive: false);
	}

	private static int WriteFallbackWord(Span<char> dest, ref ulong state, bool genitive)
	{
		Span<char> buf = stackalloc char[24];
		int pos = 0;

		string onset = FallbackOnsets[(int)(Next(ref state) % (ulong)FallbackOnsets.Length)];
		TryAppend(buf, ref pos, onset.AsSpan());

		char prevCons = onset[0];
		char prevVowel = onset[1];

		for (int i = 0; i < 2; i++)
		{
			string br;
			do
			{
				br = FallbackBridges[(int)(Next(ref state) % (ulong)FallbackBridges.Length)];
			} while (br[0] == prevCons);

			string v;
			do
			{
				v = FallbackVowels[(int)(Next(ref state) % (ulong)FallbackVowels.Length)];
			} while (v[0] == prevVowel);

			prevCons = br[0];
			prevVowel = v[0];
			TryAppend(buf, ref pos, br.AsSpan());
			if (i == 0)
				TryAppend(buf, ref pos, v.AsSpan());
		}

		string[] endings = genitive ? FallbackGenEndings : FallbackNomEndings;
		string ending = endings[(int)(Next(ref state) % (ulong)endings.Length)];
		TryAppend(buf, ref pos, ending.AsSpan());

		return CopyCapitalized(buf[..pos], dest);
	}

	// ------------------------------------------------------------
	// Qualifiers
	// ------------------------------------------------------------

	private static string PickQualifier(ReadOnlySpan<char> word, ref ulong state)
	{
		if (Next(ref state) % 100UL < 55UL)
			return QualifiersUniversal[(int)(Next(ref state) % (ulong)QualifiersUniversal.Length)];

		string[] pool;
		if (EndsWithOrdinalIgnoreCase(word, "a".AsSpan()) || EndsWithOrdinalIgnoreCase(word, "ae".AsSpan()))
			pool = QualifiersFeminine;
		else if (EndsWithOrdinalIgnoreCase(word, "um".AsSpan()) || EndsWithOrdinalIgnoreCase(word, "on".AsSpan()))
			pool = QualifiersNeuter;
		else
			pool = QualifiersMasculine;

		return pool[(int)(Next(ref state) % (ulong)pool.Length)];
	}

	// ------------------------------------------------------------
	// Phonotactic Validation
	// ------------------------------------------------------------

	private static bool IsEuphonious(ReadOnlySpan<char> word, int minLen, int maxLen)
	{
		int n = word.Length;
		if (n < minLen || n > maxLen)
			return false;

		foreach (string bad in ForbiddenSubstrings)
		{
			if (word.Contains(bad.AsSpan(), StringComparison.Ordinal))
				return false;
		}

		// No triple identical letters
		for (int i = 0; i < n - 2; i++)
		{
			if (word[i] == word[i + 1] && word[i + 1] == word[i + 2])
				return false;
		}

		// No doubled vowels (including yy)
		for (int i = 0; i < n - 1; i++)
		{
			if (word[i] == word[i + 1] && IsVowelOrY(word[i]))
				return false;
		}

		// No 3+ consecutive vowels except curated classical sequences
		int vowelRun = 0;
		for (int i = 0; i < n; i++)
		{
			if (IsVowel(word[i]))
			{
				vowelRun++;
				if (vowelRun >= 3)
				{
					ReadOnlySpan<char> tri = word.Slice(i - 2, 3);
					if (!tri.Equals("eia".AsSpan(), StringComparison.Ordinal) &&
						!tri.Equals("aea".AsSpan(), StringComparison.Ordinal) &&
						!tri.Equals("iae".AsSpan(), StringComparison.Ordinal))
					{
						return false;
					}
				}
			}
			else
			{
				vowelRun = 0;
			}
		}

		// No 4+ consecutive consonants (non-aeiouy)
		int consRun = 0;
		for (int i = 0; i < n; i++)
		{
			if (!IsVowelOrY(word[i]))
			{
				consRun++;
				if (consRun >= 4)
					return false;
			}
			else
			{
				consRun = 0;
			}
		}

		// No immediate 2-char or 3-char syllable echoes
		for (int k = 2; k <= 3; k++)
		{
			for (int i = 0; i <= n - 2 * k; i++)
			{
				if (word.Slice(i, k).SequenceEqual(word.Slice(i + k, k)))
					return false;
			}
		}

		// No 3-char near-echo separated by 1 char (e.g. vit-o-vit)
		for (int i = 0; i <= n - 7; i++)
		{
			if (word.Slice(i, 3).SequenceEqual(word.Slice(i + 4, 3)))
				return false;
		}

		// No 3 identical vowel letters in a row across syllables + consonant count limits
		char prevV1 = '\0';
		char prevV2 = '\0';
		Span<byte> counts = stackalloc byte[26];

		for (int i = 0; i < n; i++)
		{
			char c = word[i];
			if (c is < 'a' or > 'z')
				return false;

			if (IsVowel(c))
			{
				if (c == prevV1 && c == prevV2)
					return false;
				prevV2 = prevV1;
				prevV1 = c;
			}
			else if (c != 'y')
			{
				int idx = c - 'a';
				byte cnt = (byte)(counts[idx] + 1);
				counts[idx] = cnt;
				if (cnt > 2 || (c == 'h' && cnt > 1))
					return false;
			}
		}

		// Avoid awkward letter sequences
		foreach (string bad in AwkwardSequences)
		{
			if (word.Contains(bad.AsSpan(), StringComparison.Ordinal))
				return false;
		}

		// Avoid soft c + another c in the same word (e.g. "Cicancus")
		if (counts['c' - 'a'] >= 2 &&
			(word.Contains("ci".AsSpan(), StringComparison.Ordinal) || word.Contains("ce".AsSpan(), StringComparison.Ordinal)))
		{
			return false;
		}

		return true;
	}

	// ------------------------------------------------------------
	// Span / Char Helpers
	// ------------------------------------------------------------

	private static bool IsVowel(char c) =>
		c is 'a' or 'e' or 'i' or 'o' or 'u';

	private static bool IsVowelOrY(char c) =>
		c is 'a' or 'e' or 'i' or 'o' or 'u' or 'y';

	private static bool IsGlYCapable(char c) =>
		c is 'l' or 'c' or 's' or 'h' or 'm' or 'n';

	private static bool SharesConsonant(ReadOnlySpan<char> a, ReadOnlySpan<char> b)
	{
		for (int i = 0; i < a.Length; i++)
		{
			if (b.IndexOf(a[i]) >= 0)
				return true;
		}
		return false;
	}

	private static bool StartsWithSamePrefix(ReadOnlySpan<char> a, ReadOnlySpan<char> b, int length)
	{
		if (a.Length < length || b.Length < length)
			return false;
		return a[..length].Equals(b[..length], StringComparison.OrdinalIgnoreCase);
	}

	private static bool EndsWithOrdinalIgnoreCase(ReadOnlySpan<char> word, ReadOnlySpan<char> suffix) =>
		word.Length >= suffix.Length &&
		word[^suffix.Length..].Equals(suffix, StringComparison.OrdinalIgnoreCase);

	private static bool TryAppend(Span<char> dest, ref int pos, char c)
	{
		if (pos >= dest.Length)
			return false;
		dest[pos++] = c;
		return true;
	}

	private static bool TryAppend(Span<char> dest, ref int pos, ReadOnlySpan<char> src)
	{
		if (pos + src.Length > dest.Length)
			return false;
		src.CopyTo(dest[pos..]);
		pos += src.Length;
		return true;
	}

	private static int CopyCapitalized(ReadOnlySpan<char> src, Span<char> dest)
	{
		int len = Math.Min(src.Length, dest.Length);
		src[..len].CopyTo(dest);
		if (len > 0 && dest[0] is >= 'a' and <= 'z')
			dest[0] = (char)(dest[0] - 32);
		return len;
	}

	// ------------------------------------------------------------
	// Weighted Selection & Table Builders
	// ------------------------------------------------------------

	private static WeightedTable<WeightedText> BuildTexts((string Text, int Weight)[] raw)
	{
		var entries = new WeightedText[raw.Length];
		int total = 0;
		for (int i = 0; i < raw.Length; i++)
		{
			total += raw[i].Weight;
			entries[i] = new WeightedText(raw[i].Text, total);
		}
		return new WeightedTable<WeightedText>(entries, total);
	}

	private static WeightedTable<WeightedOnset> BuildOnsets(
		(string Text, int Weight, bool IsCluster, bool IsAccent)[] raw)
	{
		var entries = new WeightedOnset[raw.Length];
		int total = 0;
		for (int i = 0; i < raw.Length; i++)
		{
			total += raw[i].Weight;
			entries[i] = new WeightedOnset(raw[i].Text, total, raw[i].IsCluster, raw[i].IsAccent);
		}
		return new WeightedTable<WeightedOnset>(entries, total);
	}

	private static WeightedTable<WeightedBridge> BuildBridges(
		(string Text, int Weight, bool IsAccent)[] raw)
	{
		var entries = new WeightedBridge[raw.Length];
		int total = 0;
		for (int i = 0; i < raw.Length; i++)
		{
			total += raw[i].Weight;
			entries[i] = new WeightedBridge(raw[i].Text, total, raw[i].IsAccent);
		}
		return new WeightedTable<WeightedBridge>(entries, total);
	}

	private static WeightedTable<WeightedEnding> BuildEndings(
		(string Text, int Weight, bool IsTwoSyllable, bool NeedsSmoothPrev)[] raw)
	{
		var entries = new WeightedEnding[raw.Length];
		int total = 0;
		for (int i = 0; i < raw.Length; i++)
		{
			total += raw[i].Weight;
			entries[i] = new WeightedEnding(raw[i].Text, total, raw[i].IsTwoSyllable, raw[i].NeedsSmoothPrev);
		}
		return new WeightedTable<WeightedEnding>(entries, total);
	}

	private static WeightedText Pick(WeightedTable<WeightedText> table, ref ulong state)
	{
		int target = (int)(Next(ref state) % (ulong)table.TotalWeight);
		WeightedText[] entries = table.Entries;
		for (int i = 0; i < entries.Length; i++)
		{
			if (target < entries[i].CumulativeWeight)
				return entries[i];
		}
		return entries[^1];
	}

	private static WeightedOnset Pick(WeightedTable<WeightedOnset> table, ref ulong state)
	{
		int target = (int)(Next(ref state) % (ulong)table.TotalWeight);
		WeightedOnset[] entries = table.Entries;
		for (int i = 0; i < entries.Length; i++)
		{
			if (target < entries[i].CumulativeWeight)
				return entries[i];
		}
		return entries[^1];
	}

	private static WeightedBridge Pick(WeightedTable<WeightedBridge> table, ref ulong state)
	{
		int target = (int)(Next(ref state) % (ulong)table.TotalWeight);
		WeightedBridge[] entries = table.Entries;
		for (int i = 0; i < entries.Length; i++)
		{
			if (target < entries[i].CumulativeWeight)
				return entries[i];
		}
		return entries[^1];
	}

	private static WeightedEnding Pick(WeightedTable<WeightedEnding> table, ref ulong state)
	{
		int target = (int)(Next(ref state) % (ulong)table.TotalWeight);
		WeightedEnding[] entries = table.Entries;
		for (int i = 0; i < entries.Length; i++)
		{
			if (target < entries[i].CumulativeWeight)
				return entries[i];
		}
		return entries[^1];
	}

	// ------------------------------------------------------------
	// SplitMix64 PRNG
	// ------------------------------------------------------------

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

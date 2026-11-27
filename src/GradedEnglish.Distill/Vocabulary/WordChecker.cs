using System.Text.RegularExpressions;

namespace GradedEnglish.Distill.Vocabulary;

/// <summary>A word outside the range, and where it starts in the text.</summary>
public sealed record OutOfRangeWord(string Word, int Index);

/// <summary>
/// Finds the words in an English text that are outside the range: NGSL, the CEFR-J words up to B1, and nouns.
/// </summary>
/// <remarks>
/// Proper nouns, interjections (oh, wow), and nouns are allowed even outside NGSL, except the nouns in the excluded list.
/// Words in the allowed list are allowed whatever their part of speech. Inflected forms of CEFR-J words are matched by their lemma.
/// Adjectives of countries and regions are allowed as written (starting with a capital).
/// </remarks>
public sealed partial class WordChecker(
    NgslWordList ngsl, CefrjWordList learnerWords, WordSet excludedNouns, WordSet allowedWords, WordSet countryAdjectives,
    IPartOfSpeechTagger tagger)
{
    // Abbreviations (e.g., i.e.) and words joined by an apostrophe or hyphen (don't, well-known) count as one word
    [GeneratedRegex(@"[A-Za-z](?:\.[A-Za-z])+\.?|[A-Za-z]+(?:['’\-][A-Za-z]+)*")]
    private static partial Regex WordPattern();

    // NGSL lists contractions split at the apostrophe (don't → don + t, I'm → i + m)
    private static readonly char[] PartSeparators = ['\'', '’', '-'];

    public static WordChecker Load(string dataDirectory, IPartOfSpeechTagger tagger) => new(
        NgslWordList.Load(dataDirectory), CefrjWordList.Load(dataDirectory),
        WordSet.LoadExcludedNouns(dataDirectory), WordSet.LoadAllowedWords(dataDirectory), WordSet.LoadCountryAdjectives(dataDirectory), tagger);

    /// <summary>Splits a text into words the same way the check does.</summary>
    public static IEnumerable<string> Words(string text) => WordPattern().Matches(text).Select(m => m.Value);

    /// <param name="text">The text to check.</param>
    /// <param name="extraWords">
    /// Words allowed only in this text: the words the learner has said. Making the teacher reword the learner's own words
    /// makes the conversation odd.
    /// </param>
    public IReadOnlyList<OutOfRangeWord> Check(string text, IReadOnlySet<string>? extraWords = null)
    {
        var found = new List<OutOfRangeWord>();
        IReadOnlyList<TaggedToken>? tokens = null;
        foreach (Match match in WordPattern().Matches(text))
        {
            if (IsAllowed(match.Value, extraWords))
            {
                continue;
            }

            // Tagging is slow, so it runs only once a word outside the lists turns up. Bold marks (**) become spaces first:
            // on a word (**Kinkaku-ji**) they make the tagger read a proper noun as a symbol. The length stays the same, so positions do not move
            tokens ??= tagger.Tag(text.Replace("**", "  "));
            if (IsLearnerWordForm(tokens, match) || IsAllowedByPartOfSpeech(text, tokens, match))
            {
                continue;
            }

            found.Add(new OutOfRangeWord(match.Value, match.Index));
        }

        return found;
    }

    // Extra words also count for the parts of a word (the possessive Neha's)
    private bool IsAllowed(string word, IReadOnlySet<string>? extra) =>
        extra?.Contains(word) == true || allowedWords.Contains(word) || ngsl.Contains(word) || learnerWords.Contains(word)
        || countryAdjectives.Contains(word)
        || word.Split(PartSeparators, StringSplitOptions.RemoveEmptyEntries)
            .All(part => extra?.Contains(part) == true || ngsl.Contains(part) || learnerWords.Contains(part) || countryAdjectives.Contains(part));

    // Whether the lemmas of the tokens over the word (scary for scarier) are all CEFR-J or NGSL words, with at least one CEFR-J word
    private bool IsLearnerWordForm(IReadOnlyList<TaggedToken> tokens, Match match)
    {
        var overlapping = Overlapping(tokens, match).ToList();
        return overlapping.Count > 0
            && overlapping.Any(t => learnerWords.Contains(t.Lemma))
            && overlapping.All(t => learnerWords.Contains(t.Lemma) || ngsl.Contains(t.Lemma));
    }

    // Whether the tokens over the word (cafe and 's for cafe's) include a proper noun, interjection, or noun, and all of those are allowed.
    // A noun is allowed when neither its form nor its lemma (algorithm for algorithms) is in the excluded list
    private bool IsAllowedByPartOfSpeech(string text, IReadOnlyList<TaggedToken> tokens, Match match)
    {
        var candidates = Overlapping(tokens, match)
            .Where(t => t.PartOfSpeech is PartOfSpeech.Noun or PartOfSpeech.ProperNoun or PartOfSpeech.Interjection)
            .ToList();
        return candidates.Count > 0 && candidates.All(t =>
            t.PartOfSpeech is PartOfSpeech.ProperNoun or PartOfSpeech.Interjection
            || (!excludedNouns.Contains(text.Substring(t.Start, t.Length)) && !excludedNouns.Contains(t.Lemma)));
    }

    private static IEnumerable<TaggedToken> Overlapping(IReadOnlyList<TaggedToken> tokens, Match match) =>
        tokens.Where(t => t.Start < match.Index + match.Length && match.Index < t.Start + t.Length);
}

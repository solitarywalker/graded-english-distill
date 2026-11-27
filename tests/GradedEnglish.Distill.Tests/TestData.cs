using GradedEnglish.Distill.Vocabulary;

namespace GradedEnglish.Distill.Tests;

/// <summary>The vocabulary data fetched by fetch-vocabulary.sh, and a tagger that returns only the parts of speech a test asks for.</summary>
internal static class TestData
{
    public static readonly string Directory = FindDataDirectory();

    public static readonly NgslWordList Ngsl = NgslWordList.Load(Directory);

    // Tests name the excluded nouns themselves, so they do not depend on the generated list
    public static readonly WordSet ExcludedNouns = WordSet.ParseExcludedNouns(
        ["serialization,serialize", "algorithm,algorithmic", "paradigm,paradigmatic", "vacation,vacate"]);

    public static readonly WordSet AllowedWords = WordSet.ParseAllowedWords(["temple  # read as an adjective"]);

    public static readonly CefrjWordList NoLearnerWords = CefrjWordList.Parse(["headword,pos,CEFR"], CefrjWordList.DefaultLevels);

    public static readonly WordSet CountryAdjectives = WordSet.ParseCountryAdjectives(["## comment", "Polish", "Kenyan"]);

    public static WordChecker Checker(IPartOfSpeechTagger? tagger = null, CefrjWordList? learnerWords = null) =>
        new(Ngsl, learnerWords ?? NoLearnerWords, ExcludedNouns, AllowedWords, CountryAdjectives, tagger ?? new FakeTagger());

    private static string FindDataDirectory()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "vocabulary-files.txt")))
            {
                var data = Path.Combine(directory.FullName, "data");
                return System.IO.Directory.Exists(data) ? data : throw new DirectoryNotFoundException("Run ./fetch-vocabulary.sh first.");
            }
        }

        throw new DirectoryNotFoundException("The repository root was not found.");
    }
}

/// <summary>
/// Returns the given words as nouns, proper nouns, or interjections. Words given in lemmas are nouns with that lemma.
/// </summary>
internal sealed class FakeTagger(
    string[]? nouns = null,
    string[]? properNouns = null,
    Dictionary<string, string>? lemmas = null,
    string[]? interjections = null) : IPartOfSpeechTagger
{
    public string? LastText { get; private set; }

    public IReadOnlyList<TaggedToken> Tag(string text) =>
    [
        .. Record(text),
        .. Find(text, nouns ?? [], PartOfSpeech.Noun, word => word),
        .. Find(text, properNouns ?? [], PartOfSpeech.ProperNoun, word => word),
        .. Find(text, interjections ?? [], PartOfSpeech.Interjection, word => word),
        .. Find(text, [.. (lemmas ?? []).Keys], PartOfSpeech.Noun, word => lemmas![word]),
    ];

    private IEnumerable<TaggedToken> Record(string text)
    {
        LastText = text;
        return [];
    }

    private static IEnumerable<TaggedToken> Find(string text, string[] words, PartOfSpeech partOfSpeech, Func<string, string> lemmaOf)
    {
        foreach (var word in words)
        {
            for (var i = text.IndexOf(word, StringComparison.Ordinal); i >= 0; i = text.IndexOf(word, i + 1, StringComparison.Ordinal))
            {
                yield return new TaggedToken(i, word.Length, partOfSpeech, lemmaOf(word));
            }
        }
    }
}

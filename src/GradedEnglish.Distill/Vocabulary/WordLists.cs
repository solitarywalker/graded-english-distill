namespace GradedEnglish.Distill.Vocabulary;

/// <summary>
/// The NGSL word list: every headword and the inflected forms listed with it (went, children, and so on).
/// </summary>
public sealed class NgslWordList
{
    // The research list has the most forms, but misses some (such as "don", the first part of don't),
    // so the teaching list and the supplementary list (days, months, numbers) are read as well
    public static readonly string[] DefaultFiles =
    [
        "ngsl/NGSL_12_lemmatized_for_research.csv",
        "ngsl/NGSL_12_lemmatized_for_teaching.csv",
        "ngsl/SUP_lemmatized.csv",
    ];

    private readonly HashSet<string> _forms;

    private NgslWordList(HashSet<string> forms)
    {
        _forms = forms;
    }

    public static NgslWordList Load(string dataDirectory) =>
        Parse(DefaultFiles.SelectMany(file => File.ReadLines(Path.Combine(dataDirectory, file))));

    /// <param name="lines">Lines in the NGSL lemmatized format ("headword,form,form,..."). Lines that start with "##" are comments.</param>
    public static NgslWordList Parse(IEnumerable<string> lines)
    {
        var forms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim().TrimStart('﻿');
            if (line.Length == 0 || line.StartsWith("##", StringComparison.Ordinal))
            {
                continue;
            }

            forms.UnionWith(line.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        }

        return new NgslWordList(forms);
    }

    public bool Contains(string word) => _forms.Contains(word);
}

/// <summary>
/// The words of the CEFR-J Wordlist up to a level. They are allowed even when NGSL does not have them.
/// </summary>
/// <remarks>
/// NGSL is chosen by frequency across all kinds of text, so words that are easy for learners but rare overall
/// (delicious, cute, rainy) are missing. CEFR-J ranks words by how easy they are for learners, so its A1 to B1 words are added.
/// It lists only base forms, so inflected forms are matched by the lemma from the part-of-speech tagger (WordChecker).
/// Source: The CEFR-J Wordlist Version 1.5. Compiled by Yukio Tono, Tokyo University of Foreign Studies.
/// </remarks>
public sealed class CefrjWordList
{
    public const string DefaultFile = "cefrj/cefrj-vocabulary-profile-1.5.csv";

    public static readonly string[] DefaultLevels = ["A1", "A2", "B1"];

    private readonly HashSet<string> _words;

    private CefrjWordList(HashSet<string> words)
    {
        _words = words;
    }

    public static CefrjWordList Load(string dataDirectory) =>
        Parse(File.ReadLines(Path.Combine(dataDirectory, DefaultFile)), DefaultLevels);

    /// <param name="lines">CSV lines (headword,pos,level,...). The first line is the header.</param>
    /// <param name="levels">The levels to read.</param>
    /// <remarks>
    /// A headword such as "airplane/aeroplane" adds each spelling. Headwords of several words, such as "all right",
    /// are left out, because the check looks at one word at a time.
    /// </remarks>
    public static CefrjWordList Parse(IEnumerable<string> lines, IReadOnlyCollection<string> levels)
    {
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var fields = line.Split(',');
            if (fields.Length < 3 || !levels.Contains(fields[2]))
            {
                continue;
            }

            foreach (var word in fields[0].Split('/'))
            {
                var trimmed = word.Trim();
                if (trimmed.Length > 0 && !trimmed.Contains(' '))
                {
                    words.Add(trimmed);
                }
            }
        }

        return new CefrjWordList(words);
    }

    public bool Contains(string word) => _words.Contains(word);
}

/// <summary>
/// A set of words read from one of the vocabulary files: the nouns that are not allowed, or the words allowed whatever their part of speech.
/// </summary>
public sealed class WordSet
{
    /// <summary>
    /// Nouns that stay outside the range even though nouns are allowed: nouns related to verbs, adjectives, or adverbs
    /// outside NGSL (serialization from serialize).
    /// </summary>
    public const string ExcludedNounsFile = "generated/excluded_nouns.csv";

    /// <summary>Words allowed whatever their part of speech, to fix wrong guesses by the tagger (temple read as an adjective).</summary>
    public const string AllowedWordsFile = "vocabulary/allowed_words.txt";

    /// <summary>
    /// Adjectives of countries and regions (Chinese, Kenyan, English). Many are in neither NGSL nor CEFR-J, and they are not nouns.
    /// They are matched as written, starting with a capital, so that a different lowercase word (polish) is not allowed.
    /// </summary>
    public const string CountryAdjectivesFile = "generated/country_adjectives.txt";

    private readonly HashSet<string> _words;

    private WordSet(HashSet<string> words)
    {
        _words = words;
    }

    public static WordSet LoadExcludedNouns(string dataDirectory) =>
        ParseExcludedNouns(File.ReadLines(Path.Combine(dataDirectory, ExcludedNounsFile)));

    public static WordSet LoadAllowedWords(string dataDirectory) =>
        ParseAllowedWords(File.ReadLines(Path.Combine(dataDirectory, AllowedWordsFile)));

    public static WordSet LoadCountryAdjectives(string dataDirectory) =>
        ParseCountryAdjectives(File.ReadLines(Path.Combine(dataDirectory, CountryAdjectivesFile)));

    /// <param name="lines">Lines of "noun,related word". Lines that start with "##" are comments.</param>
    public static WordSet ParseExcludedNouns(IEnumerable<string> lines)
    {
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.Length > 0 && !trimmed.StartsWith("##", StringComparison.Ordinal))
            {
                words.Add(trimmed.Split(',')[0].Trim());
            }
        }

        return new WordSet(words);
    }

    /// <param name="lines">One word per line. Anything after "#" is a comment.</param>
    public static WordSet ParseAllowedWords(IEnumerable<string> lines)
    {
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines)
        {
            var word = line.Split('#')[0].Trim();
            if (word.Length > 0)
            {
                words.Add(word);
            }
        }

        return new WordSet(words);
    }

    /// <param name="lines">One word per line, matched as written. Lines that start with "##" are comments.</param>
    public static WordSet ParseCountryAdjectives(IEnumerable<string> lines) => new(
        lines.Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith("##", StringComparison.Ordinal))
            .ToHashSet(StringComparer.Ordinal));

    public bool Contains(string word) => _words.Contains(word);
}

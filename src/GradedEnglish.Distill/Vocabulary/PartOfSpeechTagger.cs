using Catalyst;
using Mosaik.Core;

namespace GradedEnglish.Distill.Vocabulary;

/// <summary>The parts of speech the word check tells apart. Everything else is Other.</summary>
public enum PartOfSpeech
{
    Noun,
    ProperNoun,
    Interjection,
    Other,
}

/// <summary>One token in a text, with its part of speech and lemma (algorithms → algorithm). Start and Length are positions in the text.</summary>
public sealed record TaggedToken(int Start, int Length, PartOfSpeech PartOfSpeech, string Lemma);

/// <summary>Guesses the part of speech of each word in an English text from its context.</summary>
public interface IPartOfSpeechTagger
{
    IReadOnlyList<TaggedToken> Tag(string text);
}

/// <summary>
/// Guesses parts of speech with the English model of Catalyst. The model comes with the package, so it works offline.
/// </summary>
public sealed class CatalystPartOfSpeechTagger : IPartOfSpeechTagger
{
    private readonly Pipeline _pipeline;

    private CatalystPartOfSpeechTagger(Pipeline pipeline)
    {
        _pipeline = pipeline;
    }

    /// <summary>Loads the model. It takes a while, so call it once.</summary>
    public static async Task<CatalystPartOfSpeechTagger> CreateAsync()
    {
        Catalyst.Models.English.Register();
        return new CatalystPartOfSpeechTagger(await Pipeline.ForAsync(Language.English));
    }

    public IReadOnlyList<TaggedToken> Tag(string text)
    {
        var document = new Document(text, Language.English);
        // The pipeline is not thread-safe, and conversations run in parallel
        lock (_pipeline)
        {
            _pipeline.ProcessSingle(document);
        }

        return document.ToTokenList()
            .Select(token => new TaggedToken(token.Begin, token.Length, ToPartOfSpeech(token.POS, token.Value), token.Lemma))
            .ToList();
    }

    // A word tagged "other" (X) that starts with a capital is taken as a proper noun: the tagger reads names at the start of
    // a list item (* Ginkaku-ji: ...) as X
    private static PartOfSpeech ToPartOfSpeech(Catalyst.PartOfSpeech pos, string value) => pos switch
    {
        Catalyst.PartOfSpeech.X when value.Length > 0 && char.IsUpper(value[0]) => PartOfSpeech.ProperNoun,
        Catalyst.PartOfSpeech.NOUN => PartOfSpeech.Noun,
        Catalyst.PartOfSpeech.PROPN => PartOfSpeech.ProperNoun,
        Catalyst.PartOfSpeech.INTJ => PartOfSpeech.Interjection,
        _ => PartOfSpeech.Other,
    };
}

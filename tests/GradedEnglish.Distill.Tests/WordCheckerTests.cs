using GradedEnglish.Distill.Vocabulary;

namespace GradedEnglish.Distill.Tests;

public class WordCheckerTests
{
    private static string[] Words(IReadOnlyList<OutOfRangeWord> found) =>
        [.. found.Select(w => w.Word).Distinct(StringComparer.OrdinalIgnoreCase)];

    [Theory]
    [InlineData("We went to see a movie last weekend, and it was fun.")]
    [InlineData("The children were better than before.")]
    [InlineData("I'm sure you'll like it. Don't worry, it's okay.")]
    [InlineData("It won't take long, so let's have lunch.")]
    [InlineData("I have 3 cats and 12 books.")]
    public void Check_AcceptsSentencesWithinNgsl(string text)
    {
        Assert.Empty(TestData.Checker().Check(text));
    }

    [Fact]
    public void Check_ReportsWordsOutsideNgslWithTheirIndex()
    {
        var found = TestData.Checker().Check("Let's meet at the cafe. My hobby is cooking.");

        Assert.Equal(["cafe", "hobby"], Words(found));
        Assert.Equal(18, found[0].Index);
    }

    [Theory]
    [InlineData("I like Neha’s idea.")]
    [InlineData("I like Neha's idea.")]
    public void Check_AcceptsExtraWordsAndTheirPossessive(string text)
    {
        var checker = TestData.Checker();

        Assert.Empty(checker.Check(text, new HashSet<string>(["neha"], StringComparer.OrdinalIgnoreCase)));
        Assert.NotEmpty(checker.Check(text));
    }

    [Fact]
    public void Check_AcceptsNounsOutsideNgsl()
    {
        var checker = TestData.Checker(new FakeTagger(nouns: ["cafe", "hobby"]));

        Assert.Empty(checker.Check("Let's meet at the cafe. My hobby is cooking."));
    }

    [Fact]
    public void Check_AcceptsProperNounsAndInterjections()
    {
        var checker = TestData.Checker(new FakeTagger(properNouns: ["Kenji"], interjections: ["Wow"]));

        Assert.Empty(checker.Check("Wow, Kenji is my friend."));
    }

    [Fact]
    public void Check_AcceptsNounWithPossessive()
    {
        var checker = TestData.Checker(new FakeTagger(nouns: ["cafe"]));

        Assert.Empty(checker.Check("The cafe's coffee is good."));
    }

    [Fact]
    public void Check_ReportsNonNounsOutsideNgsl()
    {
        var checker = TestData.Checker(new FakeTagger(nouns: ["plan"]));

        Assert.Equal(["postpone", "gorgeous"], Words(checker.Check("We had to postpone the gorgeous plan.")));
    }

    [Fact]
    public void Check_ReportsExcludedNouns()
    {
        var checker = TestData.Checker(new FakeTagger(nouns: ["serialization", "plan"]));

        Assert.Equal(["serialization"], Words(checker.Check("The serialization plan is ready.")));
    }

    [Fact]
    public void Check_ReportsExcludedNounsByLemma()
    {
        var checker = TestData.Checker(new FakeTagger(lemmas: new() { ["algorithms"] = "algorithm" }));

        Assert.Equal(["algorithms"], Words(checker.Check("I like algorithms.")));
    }

    [Fact]
    public void Check_ReportsHyphenatedWordContainingExcludedNoun()
    {
        var checker = TestData.Checker(new FakeTagger(nouns: ["paradigm", "shift"]));

        Assert.Equal(["paradigm-shift"], Words(checker.Check("It was a paradigm-shift.")));
    }

    [Fact]
    public void Check_AcceptsExcludedNounsThatAreLearnerWords()
    {
        var learnerWords = CefrjWordList.Parse(["headword,pos,CEFR", "vacation,noun,A2"], CefrjWordList.DefaultLevels);
        var checker = TestData.Checker(new FakeTagger(nouns: ["vacation"]), learnerWords);

        Assert.Empty(checker.Check("We went on vacation."));
    }

    [Fact]
    public void Check_AcceptsAllowedWordsWhateverTheirPartOfSpeech()
    {
        Assert.Empty(TestData.Checker().Check("We enjoyed the temple visits."));
    }

    [Fact]
    public void Check_ReportsAbbreviationsAsOneWord()
    {
        Assert.Equal(["e.g."], Words(TestData.Checker().Check("We saw many places (e.g., parks).")));
    }

    [Fact]
    public void Check_AcceptsLearnerWordsAndTheirForms()
    {
        var learnerWords = CefrjWordList.Parse(
            ["headword,pos,CEFR", "delicious,adjective,A1", "scary,adjective,B1", "airplane/aeroplane,noun,A1", "hilarious,adjective,B2"],
            CefrjWordList.DefaultLevels);
        // scarier is matched by its lemma, scary
        var checker = TestData.Checker(new FakeTagger(lemmas: new() { ["scarier"] = "scary" }), learnerWords);

        var found = checker.Check("The aeroplane food was delicious, but the movie was scarier and hilarious.");

        Assert.Equal(["hilarious"], Words(found));
    }

    [Fact]
    public void Check_AcceptsCountryAdjectivesOnlyCapitalized()
    {
        var checker = TestData.Checker();

        Assert.Empty(checker.Check("I like Polish and Kenyan food."));
        Assert.Equal(["polish"], Words(checker.Check("Please polish it.")));
    }

    [Fact]
    public void Check_TagsTextWithoutBoldMarks()
    {
        var tagger = new FakeTagger(properNouns: ["Kinkaku-ji"]);

        Assert.Empty(TestData.Checker(tagger).Check("Visit **Kinkaku-ji** today."));
        Assert.DoesNotContain("**", tagger.LastText);
    }

    [Fact]
    public void Load_ReadsCountryAdjectives()
    {
        var countries = WordSet.LoadCountryAdjectives(TestData.Directory);

        Assert.True(countries.Contains("Chinese"));
        Assert.True(countries.Contains("English"));
        Assert.False(countries.Contains("chinese"));
    }

    [Fact]
    public void Load_ReadsCefrjWordsUpToB1()
    {
        var words = CefrjWordList.Load(TestData.Directory);

        Assert.True(words.Contains("delicious"));
        Assert.True(words.Contains("aeroplane"));
        Assert.False(words.Contains("hilarious"));
        Assert.False(words.Contains("all right"));
    }
}

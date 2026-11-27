namespace GradedEnglish.Distill.Tests;

public class RewindingGeneratorTests
{
    private const string Prompt = "<prompt>";

    private static readonly HashSet<string> NoExtraWords = new(StringComparer.OrdinalIgnoreCase);

    [Fact]
    public async Task Generate_KeepsReplyWithinRange()
    {
        var completion = new ScriptedCompletion("I like it. Do you?");

        var reply = await new RewindingGenerator(completion, TestData.Checker()).GenerateAsync(Prompt, NoExtraWords, new Random(1));

        Assert.Equal("I like it. Do you?", reply.Text);
        Assert.Empty(reply.RejectedWords);
        Assert.Empty(reply.RemainingWords);
    }

    [Fact]
    public async Task Generate_GoesBackBeforeTheWordAndWritesOn()
    {
        var completion = new ScriptedCompletion("We had a gorgeous day.", " nice day.");

        var reply = await new RewindingGenerator(completion, TestData.Checker()).GenerateAsync(Prompt, NoExtraWords, new Random(1));

        Assert.Equal("We had a nice day.", reply.Text);
        Assert.Equal(["gorgeous"], reply.RejectedWords);
        Assert.Equal(Prompt + "We had a", completion.Prompts[1]);
    }

    [Fact]
    public async Task Generate_GoesBackToTheClauseStartTheSecondTime()
    {
        var completion = new ScriptedCompletion("It is fun. We had a gorgeous day.", " gorgeous time.", " We had a good day.");

        var reply = await new RewindingGenerator(completion, TestData.Checker()).GenerateAsync(Prompt, NoExtraWords, new Random(1));

        Assert.Equal("It is fun. We had a good day.", reply.Text);
        Assert.Equal(["gorgeous", "gorgeous"], reply.RejectedWords);
        Assert.Equal(Prompt + "It is fun.", completion.Prompts[2]);
    }

    [Fact]
    public async Task Generate_StartsAgainTheThirdTime()
    {
        var completion = new ScriptedCompletion("We had a gorgeous day.", " gorgeous day.", "We had a gorgeous day.", "It was a nice day.");

        var reply = await new RewindingGenerator(completion, TestData.Checker()).GenerateAsync(Prompt, NoExtraWords, new Random(1));

        Assert.Equal("It was a nice day.", reply.Text);
        Assert.Equal(["gorgeous", "gorgeous", "gorgeous"], reply.RejectedWords);
        Assert.Empty(reply.RemainingWords);
        Assert.Equal(2, reply.Attempts);
        Assert.Equal(Prompt, completion.Prompts[3]);
    }

    [Fact]
    public async Task Generate_KeepsTheWordAfterTheLastStartAndReportsIt()
    {
        string[] failures = ["We had a gorgeous day.", " gorgeous day.", "We had a gorgeous day."];
        var completion = new ScriptedCompletion([.. failures, .. failures, .. failures, " and fun."]);

        var reply = await new RewindingGenerator(completion, TestData.Checker()).GenerateAsync(Prompt, NoExtraWords, new Random(1));

        Assert.Equal("We had a gorgeous and fun.", reply.Text);
        Assert.Equal(9, reply.RejectedWords.Count);
        Assert.Equal(["gorgeous"], reply.RemainingWords);
        Assert.Equal(RewindingGenerator.MaxAttempts, reply.Attempts);
    }

    [Fact]
    public async Task Generate_ChecksTheLastWordWhenTheReplyEnds()
    {
        var completion = new ScriptedCompletion("It is gorgeous", " good");

        var reply = await new RewindingGenerator(completion, TestData.Checker()).GenerateAsync(Prompt, NoExtraWords, new Random(1));

        Assert.Equal("It is good", reply.Text);
        Assert.Equal(["gorgeous"], reply.RejectedWords);
    }

    [Fact]
    public async Task Generate_AllowsTheLearnersWords()
    {
        var completion = new ScriptedCompletion("A gorgeous day.");
        var extra = new HashSet<string>(["Gorgeous"], StringComparer.OrdinalIgnoreCase);

        var reply = await new RewindingGenerator(completion, TestData.Checker()).GenerateAsync(Prompt, extra, new Random(1));

        Assert.Equal("A gorgeous day.", reply.Text);
        Assert.Empty(reply.RejectedWords);
    }

    /// <summary>
    /// Returns the given continuations in turn, one character at a time, and stops where stop asks.
    /// </summary>
    private sealed class ScriptedCompletion(params string[] continuations) : ICompletion
    {
        private int _next;

        public List<string> Prompts { get; } = [];

        public Task<(string Text, bool Completed)> CompleteAsync(
            string prompt, int seed, Func<string, bool> stop, CancellationToken cancellationToken)
        {
            Prompts.Add(prompt);
            var continuation = continuations[_next++];
            for (var length = 1; length <= continuation.Length; length++)
            {
                if (stop(continuation[..length]))
                {
                    return Task.FromResult((continuation[..length], false));
                }
            }

            return Task.FromResult((continuation, true));
        }
    }
}

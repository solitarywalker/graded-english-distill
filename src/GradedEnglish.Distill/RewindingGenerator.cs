using GradedEnglish.Distill.Vocabulary;

namespace GradedEnglish.Distill;

/// <summary>Continues a prompt, streaming (LlamaServer.CompleteAsync).</summary>
public interface ICompletion
{
    Task<(string Text, bool Completed)> CompleteAsync(string prompt, int seed, Func<string, bool> stop, CancellationToken cancellationToken);
}

/// <summary>A reply, the words that made it go back, the words outside the range that are still in it, and how many times it was started.</summary>
public sealed record GeneratedReply(string Text, IReadOnlyList<string> RejectedWords, IReadOnlyList<string> RemainingWords, int Attempts);

/// <summary>
/// Makes a reply while checking each word as it is written. When a word is outside the range, the reply goes back
/// before it and the model writes on from there.
/// </summary>
/// <remarks>
/// Going back works per clause (the text after the last . , ? ! : ;). The first time a clause fails, the reply goes back to just before the word.
/// The second time, it goes back to the start of the clause. The third time, the reply is thrown away and started again with another seed,
/// because a fresh reply often says it another way. After MaxAttempts starts, the third failure keeps the word instead and the rest of the clause
/// is not checked, so that a reply always ends. Those kept words are in RemainingWords, so the conversation can be cut before the reply for training.
/// </remarks>
public sealed class RewindingGenerator(ICompletion completion, WordChecker checker)
{
    private static readonly char[] Breaks = ['.', ',', '?', '!', ':', ';'];

    /// <summary>How many times a reply is started at most.</summary>
    public const int MaxAttempts = 3;

    /// <param name="prompt">The conversation as a prompt, ending where the reply starts.</param>
    /// <param name="extraWords">Words allowed in this reply (the words the learner has said).</param>
    /// <param name="random">Gives the seed of each request.</param>
    public async Task<GeneratedReply> GenerateAsync(
        string prompt, IReadOnlySet<string> extraWords, Random random, CancellationToken cancellationToken = default)
    {
        // The start of the reply that is never taken back (up to a break), the reply checked so far, the words that made it go back,
        // the current clause and how often it failed, and where the unchecked word is
        var committed = "";
        var accepted = "";
        var rejected = new List<string>();
        var segmentStart = -1;
        var segmentRejections = 0;
        int? skippedAt = null;
        var checkedLength = -1;
        var attempts = 1;
        while (true)
        {
            int? rejectedAt = null;
            var (text, completed) = await completion.CompleteAsync(prompt + accepted, random.Next(), generated =>
            {
                var partial = accepted + generated;
                rejectedAt = CheckFrom(partial) is { } from ? Find(partial, from, isFinal: false) : null;
                return rejectedAt is not null;
            }, cancellationToken);

            var reply = accepted + text;
            if (completed)
            {
                rejectedAt = Find(reply, CheckFrom(reply) ?? reply.Length, isFinal: true);
            }

            if (rejectedAt is not { } at)
            {
                var final = reply.Trim();
                return new GeneratedReply(final, rejected, [.. checker.Check(final, extraWords).Select(w => w.Word)], attempts);
            }

            var word = WordAt(reply, at);
            rejected.Add(word);
            var start = Math.Max(Math.Max(committed.Length, ClauseStart(reply, at)), SkippedEnd(reply) ?? 0);
            (segmentStart, segmentRejections) = start == segmentStart ? (start, segmentRejections + 1) : (start, 1);
            if (segmentRejections == 3 && attempts < MaxAttempts)
            {
                (committed, accepted, segmentStart, segmentRejections, skippedAt, checkedLength) = ("", "", -1, 0, null, -1);
                attempts++;
                continue;
            }

            committed = reply[..start].TrimEnd();
            (accepted, skippedAt) = segmentRejections switch
            {
                1 => (reply[..at].TrimEnd(), skippedAt),
                2 => (committed, skippedAt),
                _ => (reply[..(at + word.Length)], at),
            };
        }

        // Where checking starts: after the committed start, or after the next break when a word was left unchecked
        int? CheckFrom(string text) =>
            skippedAt is null ? committed.Length : SkippedEnd(text) is { } end ? Math.Max(committed.Length, end) : null;

        int? SkippedEnd(string text)
        {
            if (skippedAt is not { } skipped)
            {
                return null;
            }

            var found = text.IndexOfAny(Breaks, skipped);
            return found < 0 ? null : found + 1;
        }

        // The first word outside the range at or after start. While the reply is still coming, the last word may be unfinished,
        // so only the words before it are checked, and only once per new word (the check is slow)
        int? Find(string text, int start, bool isFinal)
        {
            var end = isFinal ? text.Length : LastWordEnd(text);
            if (end == checkedLength && !isFinal)
            {
                return null;
            }

            checkedLength = end;
            var found = checker.Check(text[..end], extraWords).FirstOrDefault(w => w.Index >= start);
            if (found is not null)
            {
                // After going back, the text may have the same length but different words, so it is checked again
                checkedLength = -1;
            }

            return found?.Index;
        }
    }

    // The end of the last finished word (when the text ends inside a word, the end of the word before it)
    private static int LastWordEnd(string text)
    {
        var end = text.Length;
        while (end > 0 && IsWordChar(text[end - 1]))
        {
            end--;
        }

        return end;
    }

    // Just after the break before the position. 0 when there is none
    private static int ClauseStart(string text, int index)
    {
        for (var i = index - 1; i >= 0; i--)
        {
            if (Breaks.Contains(text[i]) && i + 1 < text.Length && char.IsWhiteSpace(text[i + 1]))
            {
                var start = i + 1;
                while (start < index && char.IsWhiteSpace(text[start]))
                {
                    start++;
                }

                return start;
            }
        }

        return 0;
    }

    private static string WordAt(string text, int index)
    {
        var end = index;
        while (end < text.Length && IsWordChar(text[end]))
        {
            end++;
        }

        return text[index..end];
    }

    private static bool IsWordChar(char c) => char.IsLetter(c) || c is '\'' or '’' or '-';
}

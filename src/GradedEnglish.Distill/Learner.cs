using System.Text.RegularExpressions;

namespace GradedEnglish.Distill;

/// <summary>
/// Plays the learner: an LLM that reads the teacher's last message and writes a short reply in easy English.
/// </summary>
/// <remarks>
/// The first message brings up the topic of the conversation, because small talk alone seldom needs the harder words.
/// After that, each message replies to the teacher (8 in 10), asks to talk about something else (1 in 10),
/// or starts on something from the learner's own day (1 in 10), chosen by the seed.
/// When replying to a question, the LLM chooses between answering and saying it does not know, from the learner's life
/// in the system prompt and the easy words it may use. Each message is made in a separate, throwaway chat.
/// </remarks>
public sealed partial class Learner(LlamaServer server, string systemPrompt, string topic, Random random)
{
    private static readonly (double Weight, string Kind, string Request)[] Behaviors =
    [
        (0.8, "respond", "Reply to your friend's last message. If your friend asked you something, give your own idea, choice, or feeling if you can. If the question is about something you have never done and cannot imagine, or you cannot say your idea with easy words, say that you do not know instead. You may also say why, or tell about someone you know. If your friend did not ask anything, react to what your friend did or said in your own way. Write two lines. On the first line, write only DONT_KNOW if you said that you do not know, or ANSWER if you did not. On the second line, write your message."),
        (0.1, "change", "Say that you would like to talk about something else."),
        (0.1, "own-topic", "Start talking about something from your own day that is different from what your friend said."),
    ];

    // The tag on the first line of a reply. DONT_KNOW sometimes loses its start and comes out as ONT_KNOW
    [GeneratedRegex(@"^\W*(ANSWER|\w*KNOW)\W*$", RegexOptions.IgnoreCase)]
    private static partial Regex Tag();

    /// <summary>The learner's next message, and what it does ("topic", "answer", "dont-know", "change", or "own-topic").</summary>
    /// <param name="teacher">The teacher's last message, or null for the first message.</param>
    public async Task<(string Message, string Kind)> NextAsync(string? teacher, CancellationToken cancellationToken = default)
    {
        var (_, kind, request) = teacher is null ? (1.0, "topic", $"Start talking with your friend about this, in your own words: {topic}") : Pick();
        var prompt = teacher is null ? request : $"Your friend wrote this:\n\"{teacher}\"\n{request}";
        var answer = await server.ChatAsync([new("system", systemPrompt), new("user", prompt)], random.Next(), cancellationToken);
        if (kind == "respond")
        {
            // The tag on the first line tells the kind and is left out of the message. Without a tag, it is an answer
            var lines = answer.Split('\n', 2);
            var tag = Tag().Match(lines[0]);
            kind = tag.Success && tag.Groups[1].Value.EndsWith("KNOW", StringComparison.OrdinalIgnoreCase) ? "dont-know" : "answer";
            answer = tag.Success && lines.Length > 1 ? lines[1] : answer;
        }

        var message = answer.Replace("*", "").Trim().Trim('"', '“', '”', '\'').Trim();
        return (message.Length == 0 ? "I see." : message, kind);
    }

    private (double Weight, string Kind, string Request) Pick()
    {
        var value = random.NextDouble();
        foreach (var behavior in Behaviors)
        {
            if ((value -= behavior.Weight) < 0)
            {
                return behavior;
            }
        }

        return Behaviors[0];
    }
}

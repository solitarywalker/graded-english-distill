namespace GradedEnglish.Distill;

/// <summary>
/// Plays the learner: an LLM that reads the teacher's last message and writes a short reply in easy English.
/// </summary>
/// <remarks>
/// The first message brings up the topic of the conversation, because small talk alone seldom needs the harder words.
/// After that, each message replies to the teacher. The learner's country, life, and relation to the teacher are not set,
/// so that the conversations fit any user. Each message is made in a separate, throwaway chat.
/// </remarks>
public sealed class Learner(LlamaServer server, string systemPrompt, string topic, Random random)
{
    /// <summary>The learner's next message, and what it does ("topic" for the first message, "reply" after that).</summary>
    /// <param name="teacher">The teacher's last message, or null for the first message.</param>
    public async Task<(string Message, string Kind)> NextAsync(string? teacher, CancellationToken cancellationToken = default)
    {
        var (prompt, kind) = teacher is null
            ? ($"Start a chat about this: {topic}", "topic")
            : ($"The other person wrote this:\n\"{teacher}\"\nReply to it.", "reply");
        var answer = await server.ChatAsync([new("system", systemPrompt), new("user", prompt)], random.Next(), cancellationToken);
        var message = answer.Trim().Trim('"', '“', '”', '\'').Trim();
        return (message.Length == 0 ? "I see." : message, kind);
    }
}

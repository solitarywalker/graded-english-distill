using System.Diagnostics;
using System.Text.Json.Serialization;
using GradedEnglish.Distill.Vocabulary;

namespace GradedEnglish.Distill;

/// <summary>One message of a made conversation, with what was recorded while making it.</summary>
/// <param name="Kind">For the learner, what the message does (Learner.NextAsync).</param>
/// <param name="RejectedWords">For the teacher, the words that made the reply go back.</param>
/// <param name="RemainingWords">For the teacher, the words outside the range that are still in the reply.</param>
/// <param name="Seconds">For the teacher, how long the reply took.</param>
/// <param name="Attempts">For the teacher, how many times the reply was started (RewindingGenerator.MaxAttempts).</param>
public sealed record ConversationMessage(
    string Role,
    string Content,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Kind = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? RejectedWords = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? RemainingWords = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Seconds = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Attempts = null);

/// <summary>A made conversation.</summary>
public sealed record Conversation(int Seed, string Topic, string? TeacherPrompt, IReadOnlyList<ConversationMessage> Messages);

/// <summary>
/// Makes one conversation between the learner and the teacher. The learner speaks first, bringing up the topic, and they take turns.
/// </summary>
/// <remarks>
/// The teacher sees its system prompt and the whole conversation so far. Its replies are made by RewindingGenerator,
/// with the words the learner has said allowed, because making the teacher reword the learner's own words makes the conversation odd.
/// The system prompt is used only to make the conversations: training uses the conversation alone.
/// To measure a model, teacherPrompt is null (no system prompt) and measureOnly is set: the reply is made in one go without going back,
/// and its words outside the range are only counted (RemainingWords).
/// </remarks>
public sealed class ConversationMaker(
    LlamaServer teacher, RewindingGenerator generator, LlamaServer learner, string? teacherPrompt, string learnerPrompt, WordChecker? measureOnly = null)
{
    /// <param name="turns">The number of learner messages, each followed by a teacher reply.</param>
    public async Task<Conversation> MakeAsync(int seed, string topic, int turns, Action<int>? onTurn = null, CancellationToken cancellationToken = default)
    {
        var role = new Learner(learner, learnerPrompt, topic, new Random(seed));
        var random = new Random(seed);
        var messages = new List<ConversationMessage>();
        var learnerWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var turn = 1; turn <= turns; turn++)
        {
            var (message, kind) = await role.NextAsync(messages.LastOrDefault()?.Content, cancellationToken);
            messages.Add(new ConversationMessage("user", message, Kind: kind));
            learnerWords.UnionWith(WordChecker.Words(message));

            var watch = Stopwatch.StartNew();
            List<ChatMessage> history = [.. messages.Select(m => new ChatMessage(m.Role, m.Content))];
            if (teacherPrompt is not null)
            {
                history.Insert(0, new("system", teacherPrompt));
            }

            GeneratedReply reply;
            if (measureOnly is not null)
            {
                var text = await teacher.ChatAsync(history, random.Next(), cancellationToken);
                reply = new GeneratedReply(text, [], [.. measureOnly.Check(text, learnerWords).Select(w => w.Word)], 1);
            }
            else
            {
                reply = await generator.GenerateAsync(await teacher.ApplyTemplateAsync(history, cancellationToken), learnerWords, random, cancellationToken);
            }
            messages.Add(new ConversationMessage("assistant", reply.Text,
                RejectedWords: reply.RejectedWords, RemainingWords: reply.RemainingWords, Seconds: watch.Elapsed.TotalSeconds,
                Attempts: reply.Attempts));
            onTurn?.Invoke(turn);
        }

        return new Conversation(seed, topic, teacherPrompt, messages);
    }
}

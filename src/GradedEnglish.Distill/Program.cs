// Makes conversations between a learner and a teacher model, keeping the teacher's replies within the word range
// (NGSL, CEFR-J A1 to B1, and nouns). Each conversation is written to <output>/<seed>.json.
//
// Usage (from the repository root, after ./fetch-vocabulary.sh and with llama-server running):
//   dotnet run --project src/GradedEnglish.Distill -- --teacher-url http://127.0.0.1:8090/ [--learner-url <url>]
//     [--seed 1] [--count <n>] [--turns 20] [--parallel 3] [--output out]
//     [--teacher-prompt prompts/teacher.txt] [--learner-prompt prompts/learner.txt] [--topics prompts/topics-train.txt] [--data data]
//     [--measure]
// Conversation i (from 0) uses the seed seed + i and topic i (going round the topics). --count defaults to the number of topics.
// --measure is for measuring a model as the teacher: no system prompt, replies made in one go without going back,
// and the words outside the range only counted (remainingWords).
using System.Globalization;
using System.Text.Json;
using GradedEnglish.Distill;
using GradedEnglish.Distill.Vocabulary;

var teacherUrl = Option("--teacher-url") ?? throw new ArgumentException("--teacher-url is required.");
var learnerUrl = Option("--learner-url") ?? teacherUrl;
var firstSeed = IntOption("--seed") ?? 1;
var turns = IntOption("--turns") ?? 20;
var parallel = IntOption("--parallel") ?? 3;
var output = Option("--output") ?? "out";
var measure = args.Contains("--measure");
var teacherPrompt = measure ? null : File.ReadAllText(Option("--teacher-prompt") ?? "prompts/teacher.txt").Trim();
var learnerPrompt = File.ReadAllText(Option("--learner-prompt") ?? "prompts/learner.txt").Trim();
var topics = File.ReadLines(Option("--topics") ?? "prompts/topics-train.txt")
    .Select(line => line.Split('#')[0].Trim()).Where(line => line.Length > 0).ToList();
var count = IntOption("--count") ?? topics.Count;

var checker = WordChecker.Load(Option("--data") ?? "data", await CatalystPartOfSpeechTagger.CreateAsync());
var teacher = new LlamaServer(new Uri(teacherUrl));
var maker = new ConversationMaker(
    teacher, new RewindingGenerator(teacher, checker), new LlamaServer(new Uri(learnerUrl)), teacherPrompt, learnerPrompt, measure ? checker : null);
var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
Directory.CreateDirectory(output);

using var slots = new SemaphoreSlim(parallel);
await Task.WhenAll(Enumerable.Range(0, count).Select(async i =>
{
    var seed = firstSeed + i;
    var path = Path.Combine(output, $"{seed}.json");
    if (File.Exists(path))
    {
        Console.WriteLine($"{seed}: already made");
        return;
    }

    await slots.WaitAsync();
    try
    {
        var conversation = await maker.MakeAsync(seed, topics[i % topics.Count], turns, turn => Console.WriteLine($"{seed}: {turn}/{turns}"));
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(conversation, json));
        Console.WriteLine($"{seed}: done");
    }
    finally
    {
        slots.Release();
    }
}));

string? Option(string name) => args.SkipWhile(a => a != name).Skip(1).FirstOrDefault();

int? IntOption(string name) => Option(name) is { } value ? int.Parse(value, CultureInfo.InvariantCulture) : null;

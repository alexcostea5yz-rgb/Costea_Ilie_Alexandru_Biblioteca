using System.Text.Json;
using Microsoft.Extensions.AI;

namespace Biblioteca.Rag;

public static class ChunkingExperiment
{
    private const int QuestionCount = 30;
    private const int PageTop = 3;
    private const int SearchTop = 5;

    private static readonly (string Name, string Mode)[] Configurations =
    [
        ("C1", "sectiuni"),
        ("C2", "propozitii"),
        ("C3", "document")
    ];

    public static async Task RunAsync(
        IEmbeddingGenerator<string, Embedding<float>> embeddings,
        string model,
        string regulationPath,
        string evaluationPath,
        double pageMinScore,
        CancellationToken ct = default)
    {
        var regulation = await File.ReadAllTextAsync(regulationPath, ct);
        var questions = LoadQuestions(await File.ReadAllTextAsync(evaluationPath, ct), regulation);
        var summaries = new List<string>();

        Console.WriteLine($"Model: {model} | Întrebări: {questions.Length} | Sursă: regulament | Pragul paginii: {pageMinScore:F2}");

        foreach (var (name, mode) in Configurations)
        {
            // Fiecare configurație pornește cu un index gol și același regulament.
            var collection = DocumentIndex.CreateCollection(embeddings);
            await collection.EnsureCollectionExistsAsync(ct);
            var fragments = DocumentIndex.CreateRegulationChunks(regulation, mode);
            await collection.UpsertAsync(fragments, ct);
            var info = DocumentIndex.DescribeRegulation(mode, fragments);

            var ranks = new List<int>();
            var foundAfterThreshold = 0;
            var contextLength = 0;
            for (var i = 0; i < questions.Length; i++)
            {
                var question = questions[i];
                var hits = await DocumentIndex.SearchCollectionAsync(
                    collection, question.Question, SearchTop, question.Source, ct);

                // O potrivire se verifică prin secțiunea acoperită, indiferent de titlul fragmentului.
                var rank = hits.FindIndex(hit => hit.Chunk.Sections.Contains(
                    question.Expected, StringComparer.OrdinalIgnoreCase)) + 1;
                ranks.Add(rank);
                if (rank > 0 && rank <= PageTop && hits[rank - 1].Score >= pageMinScore)
                    foundAfterThreshold++;

                contextLength += hits.Take(PageTop).Sum(hit => hit.Chunk.Text.Length);
                var best = hits.FirstOrDefault();
                Console.WriteLine($"{name} · {i + 1:D2} · loc={rank} · primul scor={best.Score:F3} · {best.Chunk?.Title}");
            }

            string Recall(int k) => Fraction(ranks.Count(rank => rank > 0 && rank <= k), questions.Length);
            summaries.Add($"{name} ({info.Mode}) | fragmente {info.FragmentCount} | lungime medie {info.AverageLength:F1} caractere" +
                $" | Recall@1 {Recall(1)} | Recall@3 {Recall(PageTop)} | Recall@5 {Recall(SearchTop)}" +
                $" | Recall@3 cu prag {Fraction(foundAfterThreshold, questions.Length)}" +
                $" | context mediu top-3 {contextLength / (double)questions.Length:F1} caractere");
        }

        Console.WriteLine();
        foreach (var summary in summaries)
            Console.WriteLine(summary);
    }

    private static EvaluationQuestion[] LoadQuestions(string json, string regulation)
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var items = JsonSerializer.Deserialize<EvaluationQuestion[]>(json, options) ?? [];
        var questions = items.Take(QuestionCount).ToArray();
        var sections = Chunker.Split(regulation, "sectiuni").Select(fragment => fragment.Title)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (questions.Length != QuestionCount || questions.Any(question => question is null ||
            string.IsNullOrWhiteSpace(question.Question) || question.Source != "regulament" ||
            !sections.Contains(question.Expected)))
        {
            throw new InvalidDataException("Primele 30 de întrebări trebuie să aibă câte o secțiune validă din regulament.");
        }

        return questions;
    }

    private static string Fraction(int found, int total) => $"{found / (double)total:F3} ({found}/{total})";

    private sealed record EvaluationQuestion(string Question, string Source, string Expected);
}

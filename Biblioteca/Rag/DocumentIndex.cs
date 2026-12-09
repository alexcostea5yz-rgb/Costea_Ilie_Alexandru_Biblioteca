using Biblioteca.Models;
using CommunityToolkit.VectorData.InMemory;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.VectorData;
using ModelContextProtocol;

namespace Biblioteca.Rag;

public sealed class DocumentIndex
{
    // Misiunea 3: document, sectiuni sau propozitii.
    public const string ChunkMode = "sectiuni";

    private readonly VectorStoreCollection<string, DocumentChunk> _collection;
    private readonly ILogger<DocumentIndex> _log;
    private readonly string _chunkMode;
    private bool _ready;

    public DocumentIndex(
        IEmbeddingGenerator<string, Embedding<float>> embeddings,
        IConfiguration configuration,
        ILogger<DocumentIndex> log)
    {
        _log = log;
        _chunkMode = configuration["Rag:ChunkMode"] ?? ChunkMode;
        var store = new InMemoryVectorStore(new() { EmbeddingGenerator = embeddings });
        _collection = store.GetCollection<string, DocumentChunk>("biblioteca");
    }

    public async Task BuildAsync(BibliotecaContext db, string regulamentPath, CancellationToken ct = default)
    {
        await _collection.EnsureCollectionExistsAsync(ct);

        var parts = Chunker.Split(await File.ReadAllTextAsync(regulamentPath, ct), _chunkMode);
        var chunks = new List<DocumentChunk>();
        for (int i = 0; i < parts.Count; i++)
        {
            chunks.Add(new DocumentChunk
            {
                Id = $"regulament-{i + 1:00}",
                Source = "regulament",
                Title = parts[i].Title,
                Text = parts[i].Text,
                Embedding = parts[i].Text
            });
        }

        // Câte un fragment pentru fiecare carte cu descriere.
        var books = await db.Book.AsNoTracking()
            .Where(b => !string.IsNullOrWhiteSpace(b.Description))
            .Select(b => new
            {
                b.ID, b.Title, b.Description,
                Author = b.Author == null ? "" : b.Author.FirstName + " " + b.Author.LastName,
                Genre = b.Genre == null ? "" : b.Genre.Name
            })
            .ToListAsync(ct);

        foreach (var b in books)
        {
            var text = $"{b.Title}, de {b.Author} ({b.Genre}). {b.Description}";
            chunks.Add(new DocumentChunk
            {
                Id = $"carte-{b.ID}",
                Source = "carte",
                Title = $"{b.Title} (ID {b.ID})",
                BookId = b.ID,
                Text = text,
                Embedding = text
            });
        }

        await _collection.UpsertAsync(chunks, ct);
        _ready = true;
        _log.LogInformation("RAG: {Parts} fragmente din regulament ({Mode}) + {Books} cărți indexate.",
            parts.Count, _chunkMode, books.Count);
    }

    public async Task<List<DocumentHit>> SearchAsync(string query, int top, string? source, CancellationToken ct = default)
    {
        if (!_ready)
            throw new McpException("Indexul de documente nu este disponibil. Verifică Ollama și repornește Biblioteca.");
        if (query.Length == 0)
            return [];

        var options = source is null
            ? null
            : new VectorSearchOptions<DocumentChunk> { Filter = c => c.Source == source };

        var hits = new List<DocumentHit>();
        await foreach (var r in _collection.SearchAsync(query, top, options, ct))
            hits.Add(new DocumentHit(r.Record.Source, r.Record.Title, r.Record.Text,
                                     Math.Round(r.Score ?? 0, 3), r.Record.BookId));
        return hits;
    }
}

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
    private readonly SemaphoreSlim _bookWrites = new(1, 1);
    public RegulationIndexInfo? RegulationInfo { get; private set; }

    public DocumentIndex(
        IEmbeddingGenerator<string, Embedding<float>> embeddings,
        IConfiguration configuration,
        ILogger<DocumentIndex> log)
    {
        _log = log;
        _chunkMode = configuration["Rag:ChunkMode"] ?? ChunkMode;
        _collection = CreateCollection(embeddings);
    }

    public async Task BuildAsync(BibliotecaContext db, string regulamentPath, CancellationToken ct = default)
    {
        await _collection.EnsureCollectionExistsAsync(ct);

        var regulation = CreateRegulationChunks(await File.ReadAllTextAsync(regulamentPath, ct), _chunkMode);

        var books = await BooksWithDetails(db)
            .Where(b => !string.IsNullOrWhiteSpace(b.Description))
            .ToListAsync(ct);
        await _collection.UpsertAsync(regulation.Concat(books.Select(CreateBookChunk)), ct);
        RegulationInfo = DescribeRegulation(_chunkMode, regulation);
        _log.LogInformation("RAG: {Parts} fragmente din regulament ({Mode}) + {Books} cărți indexate.",
            RegulationInfo.FragmentCount, RegulationInfo.Mode, books.Count);
    }

    internal static VectorStoreCollection<string, DocumentChunk> CreateCollection(
        IEmbeddingGenerator<string, Embedding<float>> embeddings)
    {
        var store = new InMemoryVectorStore(new() { EmbeddingGenerator = embeddings });
        return store.GetCollection<string, DocumentChunk>("biblioteca");
    }

    internal static List<DocumentChunk> CreateRegulationChunks(string markdown, string mode)
    {
        return Chunker.Split(markdown, mode).Select((part, i) => new DocumentChunk
        {
            Id = $"regulament-{i + 1:00}",
            Source = "regulament",
            Title = part.Title,
            Sections = part.Sections,
            Text = part.Text,
            Embedding = part.Text
        }).ToList();
    }

    internal static RegulationIndexInfo DescribeRegulation(string mode, List<DocumentChunk> fragments) =>
        new(mode, fragments.Count, fragments.Count == 0 ? 0 : fragments.Average(fragment => fragment.Text.Length));

    public async Task IndexBookAsync(BibliotecaContext db, int bookId, CancellationToken ct = default)
    {
        await _bookWrites.WaitAsync(ct);
        try
        {
            var book = await BooksWithDetails(db).FirstOrDefaultAsync(b => b.ID == bookId, ct);
            if (book is null || string.IsNullOrWhiteSpace(book.Description))
                await _collection.DeleteAsync(BookKey(bookId), ct);
            else
                await _collection.UpsertAsync(CreateBookChunk(book), ct);
        }
        finally
        {
            _bookWrites.Release();
        }
    }

    public async Task RemoveBookAsync(int bookId, CancellationToken ct = default)
    {
        await _bookWrites.WaitAsync(ct);
        try
        {
            await _collection.DeleteAsync(BookKey(bookId), ct);
        }
        finally
        {
            _bookWrites.Release();
        }
    }

    private static IQueryable<Book> BooksWithDetails(BibliotecaContext db) =>
        db.Book.AsNoTracking().Include(b => b.Author).Include(b => b.Genre);

    private static string BookKey(int bookId) => $"carte-{bookId}";

    private static DocumentChunk CreateBookChunk(Book book)
    {
        var text = $"{book.Title}, de {book.Author?.FullName} ({book.Genre?.Name}). {book.Description}";
        return new DocumentChunk
        {
            Id = BookKey(book.ID),
            Source = "carte",
            Title = $"{book.Title} (ID {book.ID})",
            BookId = book.ID,
            Text = text,
            Embedding = text
        };
    }

    public async Task<List<DocumentHit>> SearchAsync(string query, int top, string? source, CancellationToken ct = default)
    {
        if (RegulationInfo is null)
            throw new McpException("Indexul de documente nu este disponibil. Verifică Ollama și repornește Biblioteca.");
        if (query.Length == 0)
            return [];

        var matches = await SearchCollectionAsync(_collection, query, top, source, ct);
        return matches.Select(hit => new DocumentHit(
            hit.Chunk.Source, hit.Chunk.Title, hit.Chunk.Text, hit.Score, hit.Chunk.BookId)).ToList();
    }

    // Aceeași căutare este folosită de aplicație și de experiment.
    internal static async Task<List<(DocumentChunk Chunk, double Score)>> SearchCollectionAsync(
        VectorStoreCollection<string, DocumentChunk> collection,
        string query,
        int top,
        string? source,
        CancellationToken ct)
    {
        var options = source is null
            ? null
            : new VectorSearchOptions<DocumentChunk> { Filter = c => c.Source == source };

        var hits = new List<(DocumentChunk Chunk, double Score)>();
        await foreach (var result in collection.SearchAsync(query, top, options, ct))
            hits.Add((result.Record, Math.Round(result.Score ?? 0, 3)));
        return hits;
    }
}

public record RegulationIndexInfo(string Mode, int FragmentCount, double AverageLength);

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

        var books = await BooksWithDetails(db)
            .Where(b => !string.IsNullOrWhiteSpace(b.Description))
            .ToListAsync(ct);
        chunks.AddRange(books.Select(CreateBookChunk));

        await _collection.UpsertAsync(chunks, ct);
        _ready = true;
        _log.LogInformation("RAG: {Parts} fragmente din regulament ({Mode}) + {Books} cărți indexate.",
            parts.Count, _chunkMode, books.Count);
    }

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

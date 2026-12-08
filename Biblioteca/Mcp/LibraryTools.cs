using System.ComponentModel;
using Biblioteca.Models;
using Biblioteca.Services;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Server;

namespace Biblioteca.Mcp;

public record BookInfo(int Id, string Title, string? Author, string? Genre, int Year, decimal Price);

public record BookDetails(int Id, string Title, string? Author, string? Genre, int Year,
                          decimal Price, string? Description, int Orders);

[McpServerToolType]
public static class LibraryTools
{
    [McpServerTool(Name = "search_books", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Caută cărți în catalogul Bibliotecii după titlu sau numele autorului. " +
                 "Întoarce cel mult 10 cărți, cu ID, titlu, autor, gen, an și preț.")]
    public static async Task<List<BookInfo>> SearchBooks(
        BibliotecaContext db,
        [Description("Titlul sau numele autorului, de exemplu Rebreanu sau Ion.")] string query,
        CancellationToken ct)
    {
        var q = query.Trim();
        if (q.Length == 0)
            return [];

        var matches = db.Book.AsNoTracking()
            .Where(b => b.Title.Contains(q)
                     || (b.Author != null && (b.Author.FirstName + " " + b.Author.LastName).Contains(q)))
            .OrderBy(b => b.Title)
            .ThenBy(b => b.ID)
            .Take(10);

        return await SelectBookInfo(matches).ToListAsync(ct);
    }

    [McpServerTool(Name = "get_book_details", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Întoarce detaliile unei cărți după ID: autor, gen, an, preț, descriere și numărul de comenzi. " +
                 "Dacă nu știi ID-ul, caută întâi cartea cu search_books.")]
    public static async Task<BookDetails?> GetBookDetails(
        BibliotecaContext db,
        [Description("ID-ul cărții din catalog.")] int bookId,
        CancellationToken ct)
    {
        return await db.Book.AsNoTracking()
            .Where(b => b.ID == bookId)
            .Select(b => new BookDetails(b.ID, b.Title,
                b.Author == null ? null : b.Author.FirstName + " " + b.Author.LastName,
                b.Genre == null ? null : b.Genre.Name,
                b.Year, b.Price, b.Description, b.Orders.Count()))
            .FirstOrDefaultAsync(ct);
    }

    [McpServerTool(Name = "recommend_books", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Recomandă cărți unui cititor pe baza evaluărilor lui, folosind modelul ML.NET. " +
                 "Pentru un cititor fără evaluări întoarce recomandări populare, marcate cu Fallback = true.")]
    public static Task<List<RecommendationResult>> RecommendBooks(
        RecommendationService recs,
        [Description("ID-ul cititorului (ReaderId).")] int readerId,
        [Description("Numărul de recomandări, de la 1 la 10. Implicit 5.")] int top = 5,
        CancellationToken ct = default)
    {
        return recs.RecommendAsync(readerId, Math.Clamp(top, 1, 10), ct);
    }

    [McpServerTool(Name = "top_books_by_price", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Întoarce cele mai scumpe sau cele mai ieftine cărți din întregul catalog, ordonate după preț.")]
    public static async Task<List<BookInfo>> TopBooksByPrice(
        BibliotecaContext db,
        [Description("true pentru cele mai scumpe, false pentru cele mai ieftine.")] bool mostExpensive,
        [Description("Numărul de cărți, de la 1 la 10. Implicit 3.")] int top = 3,
        CancellationToken ct = default)
    {
        var books = db.Book.AsNoTracking();
        var ordered = mostExpensive ? books.OrderByDescending(b => b.Price) : books.OrderBy(b => b.Price);
        var matches = ordered.ThenBy(b => b.ID).Take(Math.Clamp(top, 1, 10));

        return await SelectBookInfo(matches).ToListAsync(ct);
    }

    [McpServerTool(Name = "books_by_author", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Listează cărțile din catalog scrise de un autor. Caută numai în numele autorului.")]
    public static async Task<List<BookInfo>> BooksByAuthor(
        BibliotecaContext db,
        [Description("Prenumele, numele de familie sau numele complet al autorului.")] string authorName,
        CancellationToken ct)
    {
        var name = authorName.Trim();
        if (name.Length == 0)
            return [];

        var matches = db.Book.AsNoTracking()
            .Where(b => b.Author != null && (b.Author.FirstName + " " + b.Author.LastName).Contains(name))
            .OrderBy(b => b.Title)
            .ThenBy(b => b.ID);

        return await SelectBookInfo(matches).ToListAsync(ct);
    }

    private static IQueryable<BookInfo> SelectBookInfo(IQueryable<Book> books)
    {
        return books.Select(b => new BookInfo(b.ID, b.Title,
            b.Author == null ? null : b.Author.FirstName + " " + b.Author.LastName,
            b.Genre == null ? null : b.Genre.Name,
            b.Year, b.Price));
    }
}

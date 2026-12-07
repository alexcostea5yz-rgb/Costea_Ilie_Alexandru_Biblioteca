using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.ML;
using Biblioteca.Models;

namespace Biblioteca.Services;

public record RecommendationResult(
    int BookId,
    string Title,
    float Score,
    bool Fallback);

public class RecommendationService(
    BibliotecaContext db,
    PredictionEnginePool<BookRating, BookRatingPrediction> pool)
{
    // Regula R3 - minimum 100 de evaluari
    public const int MinRatings = 100;

    public async Task<List<RecommendationResult>> RecommendAsync(
        int readerId, int top, CancellationToken ct = default)
    {
        var n = Math.Clamp(top <= 0 ? 5 : top, 1, 20);

        var rated = await db.Rating
            .Where(r => r.ReaderId == readerId)
            .Select(r => r.BookID)
            .ToListAsync(ct);

        var candidates = await db.Book.AsNoTracking()
            .Where(b => !rated.Contains(b.ID))
            .Select(b => new { b.ID, b.Title })
            .ToListAsync(ct);

        var recs = new List<RecommendationResult>();

        if (rated.Count > 0)
        {
            recs = candidates
                .Select(b => new RecommendationResult(
                    b.ID,
                    b.Title,
                    pool.Predict("BookRecommender",
                        new BookRating
                        {
                            UserId = readerId,
                            BookId = b.ID
                        }).Score,
                    false))
                .Where(r => !float.IsNaN(r.Score))
                .OrderByDescending(r => r.Score)
                .Take(n)
                .ToList();
        }

        if (recs.Count > 0)
            return recs;

        // Cold Start - regula R3
        var popular = await db.Rating
            .Where(r => !rated.Contains(r.BookID))
            .GroupBy(r => r.BookID)
            .Where(g => g.Count() >= MinRatings)
            .Select(g => new
            {
                BookID = g.Key,
                Avg = g.Average(r => r.Stars)
            })
            .OrderByDescending(x => x.Avg)
            .ThenBy(x => x.BookID)
            .Take(n)
            .ToListAsync(ct);

        var ids = popular
            .Select(p => p.BookID)
            .ToList();

        var titles = await db.Book
            .Where(b => ids.Contains(b.ID))
            .ToDictionaryAsync(b => b.ID, b => b.Title, ct);

        return popular
            .Select(p => new RecommendationResult(
                p.BookID,
                titles[p.BookID],
                (float)p.Avg,
                true))
            .ToList();
    }
}
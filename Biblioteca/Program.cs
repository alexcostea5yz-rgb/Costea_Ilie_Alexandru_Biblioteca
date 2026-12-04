using Microsoft.EntityFrameworkCore;
using Biblioteca.Models;
using Biblioteca.Data;
using Biblioteca.Api;
using Scalar.AspNetCore;
using Microsoft.Extensions.AI;
using OllamaSharp;
using Microsoft.Extensions.ML;
using Biblioteca.Services;

// Laboratorul 1 - Proiectul initial Biblioteca
var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration
    .GetConnectionString("BibliotecaContext")
    ?? throw new InvalidOperationException(
        "Connection string 'BibliotecaContext' not found.");

builder.Services.AddDbContext<BibliotecaContext>(
    options => options.UseSqlServer(connectionString));

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddValidation();
builder.Services.AddOpenApi();

// Laboratorul 3 - Integrarea modelului AI local
IChatClient chat = new OllamaApiClient(
    new Uri("http://localhost:11434"),
    "llama3.2");

builder.Services.AddChatClient(chat);

// Laboratorul 4 - Sistem de recomandari ML.NET
builder.Services
    .AddPredictionEnginePool<BookRating, BookRatingPrediction>()
    .FromFile(
        modelName: "BookRecommender",
        filePath: "MLModels/BookRecommender.zip",
        watchForChanges: true);

// Laboratorul 5 - Serviciul de reantrenare
builder.Services.AddScoped<RecommenderTrainer>();

// Laboratorul 5 - Clasificarea automata a genului
builder.Services
    .AddPredictionEnginePool<BookText, GenrePrediction>()
    .FromFile(
        modelName: "GenreClassifier",
        filePath: "MLModels/GenreClassifier.zip",
        watchForChanges: true);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

// Laboratorul 3 - Minimal API
app.MapLibraryApi();

// Laboratorul 5 - Recomandari API si Cold Start
app.MapGet("/api/v2/readers/{id:int}/recommendations",
    async (int id, int? top, BibliotecaContext db,
        PredictionEnginePool<BookRating, BookRatingPrediction> pool) =>
    {
        var n = Math.Clamp(top ?? 5, 1, 20);

        var rated = await db.Rating
            .Where(r => r.ReaderId == id)
            .Select(r => r.BookID)
            .ToListAsync();

        var candidates = await db.Book.AsNoTracking()
            .Where(b => !rated.Contains(b.ID))
            .Select(b => new { b.ID, b.Title })
            .ToListAsync();

        var recs = new List<RecommendationDto>();

        if (rated.Count > 0)
        {
            recs = candidates
                .Select(b => new RecommendationDto(
                    b.ID,
                    b.Title,
                    pool.Predict("BookRecommender",
                        new BookRating
                        {
                            UserId = id,
                            BookId = b.ID
                        }).Score,
                    false))
                .Where(r => !float.IsNaN(r.Score))
                .OrderByDescending(r => r.Score)
                .Take(n)
                .ToList();
        }

        if (recs.Count == 0)
        {
            // R3 - Media notelor cu minimum 100 de evaluari
            const int minRatings = 100;

            recs = await db.Rating
                .Where(r => !rated.Contains(r.BookID))
                .GroupBy(r => new
                {
                    r.BookID,
                    r.Book.Title
                })
                .Where(g => g.Count() >= minRatings)
                .OrderByDescending(g => g.Average(r => r.Stars))
                .ThenBy(g => g.Key.BookID)
                .Take(n)
                .Select(g => new RecommendationDto(
                    g.Key.BookID,
                    g.Key.Title,
                    (float)g.Average(r => r.Stars),
                    true))
                .ToListAsync();
        }

        return TypedResults.Ok(recs);
    })
.WithTags("Recomandări");

// Laboratorul 3 - Recomandari generate de AI
app.MapPost("/api/v2/books/{id:int}/pitch",
    async (int id, BibliotecaContext db, IChatClient ai) =>
    {
        var b = await db.Book
            .Include(x => x.Author)
            .Include(x => x.Genre)
            .FirstOrDefaultAsync(x => x.ID == id);

        if (b is null)
            return Results.NotFound();

        List<ChatMessage> messages =
        [
            new(ChatRole.System,
                "Ești bibliotecar. Răspunde în română, în cel mult 2 propoziții."),

            new(ChatRole.User,
                $"Recomandă „{b.Title}” de {b.Author?.FullName} " +
                $"({b.Genre?.Name}). Descriere: {b.Description}")
        ];

        ChatResponse r = await ai.GetResponseAsync(messages);

        return Results.Ok(new
        {
            b.Title,
            Pitch = r.Text
        });
    });

// Laboratorul 3 - Intrebari adresate modelului AI
app.MapGet("/api/v2/ask",
    async (string q, IChatClient ai) =>
        (await ai.GetResponseAsync(q)).Text);

// Initializarea bazei de date
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider
        .GetRequiredService<BibliotecaContext>();

    db.Database.Migrate();
    LibrarySeed.Seed(db);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "start",
    pattern: "start",
    defaults: new { controller = "Home", action = "Index" });

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
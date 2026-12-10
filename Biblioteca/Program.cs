using Microsoft.EntityFrameworkCore;
using Biblioteca.Models;
using Biblioteca.Data;
using Biblioteca.Api;
using Biblioteca.Controllers;
using Scalar.AspNetCore;
using Microsoft.Extensions.AI;
using OllamaSharp;
using Microsoft.Extensions.ML;
using Biblioteca.Services;
using Biblioteca.Rag;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using ModelContextProtocol;
using OllamaSharp.Models.Exceptions;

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

// Laboratorul 6 - Inregistrarea serviciilor gRPC
builder.Services.AddGrpc();
builder.Services.AddScoped<RecommendationService>();

// Laboratorul 7 - Instrumentele MCP ale bibliotecii
builder.Services.AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly(serializerOptions: new JsonSerializerOptions(McpJsonUtilities.DefaultOptions)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    });

// Laboratorul 8 - Indexul vectorial al regulamentului și catalogului
var embeddingModel = builder.Configuration["Rag:EmbeddingModel"] ?? "embeddinggemma";
builder.Services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(_ =>
    new OllamaApiClient(new Uri("http://localhost:11434"), embeddingModel));
builder.Services.AddSingleton<DocumentIndex>();

// Laboratorul 9 - Clientul paginii Întreabă regulamentul
builder.Services.AddKeyedSingleton<IChatClient>("ollama", (_, _) =>
    new OllamaApiClient(new Uri("http://localhost:11434"), "llama3.2"));

var app = builder.Build();

var docsPath = Path.Combine(app.Environment.ContentRootPath, "Docs");
var regulationPath = Path.Combine(docsPath, "regulament.md");
if (app.Configuration.GetValue<bool>("Rag:EvaluateChunking"))
{
    Console.OutputEncoding = System.Text.Encoding.UTF8;
    System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
    var embeddings = app.Services.GetRequiredService<IEmbeddingGenerator<string, Embedding<float>>>();
    await ChunkingExperiment.RunAsync(embeddings, embeddingModel, regulationPath,
        Path.Combine(docsPath, "eval_regulament.json"), AskController.MinScore);
    return;
}

app.MapMcp("/mcp");

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

// Laboratorul 6 - Endpoint gRPC
app.MapGrpcService<RecommenderGrpcService>();

// Laboratorul 3 - Minimal API
app.MapLibraryApi();

// Laboratorul 5 si 6 - Recomandari REST si Cold Start
// Logica de recomandare este comuna pentru REST si gRPC
app.MapGet("/api/v2/readers/{id:int}/recommendations",
    async (int id, int? top,
        RecommendationService service,
        CancellationToken ct) =>
    {
        var n = Math.Clamp(top ?? 5, 1, 20);

        var recs = await service.RecommendAsync(
            id, n, ct);

        return TypedResults.Ok(
            recs.Select(r => new RecommendationDto(
                r.BookId,
                r.Title,
                r.Score,
                r.Fallback))
            .ToList());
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

    var index = app.Services.GetRequiredService<DocumentIndex>();
    try
    {
        await index.BuildAsync(db, regulationPath);
    }
    catch (Exception ex) when (ex is HttpRequestException or OllamaException or TaskCanceledException)
    {
        app.Logger.LogWarning(ex, "RAG nu a putut porni. Verifică Ollama și modelul {Model}.", embeddingModel);
    }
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

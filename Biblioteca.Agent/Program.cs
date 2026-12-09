using System.ClientModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using OpenAI;

const string McpEndpoint = "https://localhost:7013/mcp";
const string OllamaEndpoint = "http://localhost:11434/v1";
const string Model = "llama3.2";

Console.InputEncoding = Encoding.UTF8;
Console.OutputEncoding = Encoding.UTF8;
Console.Write("1 Inspector · 2 Agent · 3 Căutare în documente · 4 Evaluare > ");
var mode = Console.ReadLine();
if (mode is not ("1" or "2" or "3" or "4"))
{
    Console.Error.WriteLine("Alege o opțiune de la 1 la 4.");
    return;
}

var transport = new HttpClientTransport(new HttpClientTransportOptions
{
    Endpoint = new Uri(McpEndpoint)
});
await using McpClient mcp = await McpClient.CreateAsync(transport);
IList<McpClientTool> tools = await mcp.ListToolsAsync();

var documentJson = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
switch (mode)
{
    case "1":
        await Inspector();
        break;
    case "2":
        await Agent();
        break;
    case "3":
        await CautareDocumente();
        break;
    case "4":
        await Evaluare();
        break;
}

async Task CautareDocumente()
{
    while (true)
    {
        Console.Write("\nÎntrebare (Enter = ieșire): ");
        var query = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(query))
            break;

        Console.Write("Sursa (regulament / carte / Enter = ambele): ");
        var source = Console.ReadLine();
        Console.Write("Câte fragmente (1–8, Enter = 3): ");
        var top = int.TryParse(Console.ReadLine(), out var count) ? count : 3;
        var hits = await SearchDocuments(query, source, top);
        if (hits is null)
            continue;
        if (hits.Count == 0)
            Console.WriteLine("Nu am găsit fragmente.");

        for (var i = 0; i < hits.Count; i++)
        {
            var hit = hits[i];
            Console.WriteLine($"\n{i + 1}. [{hit.Score:F3}] {hit.Source} · {hit.Title}");
            Console.WriteLine($"   {hit.Text}");
        }
    }
}

async Task<List<DocumentHit>?> SearchDocuments(string query, string? source, int top)
{
    var result = await mcp.CallToolAsync("search_documents", new Dictionary<string, object?>
    {
        ["query"] = query,
        ["source"] = string.IsNullOrWhiteSpace(source) ? null : source,
        ["top"] = top
    });

    if (result.IsError == true)
    {
        foreach (var block in result.Content.OfType<TextContentBlock>())
            Console.Error.WriteLine($"Eroare MCP: {block.Text}");
        return null;
    }

    return ReadDocumentHits(result, documentJson);
}

static List<DocumentHit> ReadDocumentHits(CallToolResult result, JsonSerializerOptions json)
{
    var hits = new List<DocumentHit>();
    foreach (var block in result.Content.OfType<TextContentBlock>())
        hits.AddRange(JsonSerializer.Deserialize<List<DocumentHit>>(block.Text, json) ?? []);
    return hits;
}

async Task Evaluare()
{
    Console.Write("Numele configurației (de ex. C1-sectiuni): ");
    var config = (Console.ReadLine() ?? "").Trim();
    if (config.Length == 0)
        config = "fara-nume";
    foreach (var invalid in Path.GetInvalidFileNameChars())
        config = config.Replace(invalid, '-');

    var evalPath = Path.Combine(AppContext.BaseDirectory, "eval.json");
    var items = JsonSerializer.Deserialize<List<EvalItem>>(await File.ReadAllTextAsync(evalPath), documentJson) ?? [];
    var rows = new List<EvalRow>();
    foreach (var item in items)
    {
        var hits = await SearchDocuments(item.Question, item.Source, top: 5);
        if (hits is null)
            return;

        var place = hits.FindIndex(hit => hit.Title.StartsWith(item.Expected, StringComparison.OrdinalIgnoreCase)) + 1;
        var firstScore = hits.FirstOrDefault()?.Score ?? 0;
        rows.Add(new EvalRow(item.Question, item.Expected, place, firstScore));
        Console.WriteLine($"{(place == 0 ? "negăsit" : $"locul {place}"),-9} [{firstScore:F3}] {item.Question}");
    }

    double Recall(int k) => rows.Count == 0
        ? 0
        : Math.Round(rows.Count(row => row.Place > 0 && row.Place <= k) / (double)rows.Count, 3);

    var summary = new
    {
        configuration = config,
        timestampUtc = DateTime.UtcNow.ToString("o"),
        machine = Environment.MachineName,
        commit = GitCommit(),
        questions = rows.Count,
        recallAt1 = Recall(1),
        recallAt3 = Recall(3),
        recallAt5 = Recall(5),
        rows
    };

    var directory = Path.Combine(AppContext.BaseDirectory, "results");
    Directory.CreateDirectory(directory);
    var path = Path.Combine(directory, $"{config}.json");
    await File.WriteAllTextAsync(path, JsonSerializer.Serialize(summary, new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    }));
    Console.WriteLine($"\nrecall@1 = {summary.recallAt1} · recall@3 = {summary.recallAt3} · recall@5 = {summary.recallAt5}");
    Console.WriteLine($"Rezultatele au fost scrise în {path}.");
}

static string GitCommit()
{
    try
    {
        var options = new ProcessStartInfo("git", "rev-parse --short HEAD")
        {
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        using var git = Process.Start(options);
        if (git is not null)
        {
            var commit = git.StandardOutput.ReadToEnd().Trim();
            git.WaitForExit();
            if (git.ExitCode == 0 && commit.Length > 0)
                return commit;
        }
    }
    catch (System.ComponentModel.Win32Exception)
    {
        // Evaluarea poate fi rulată și fără Git instalat.
    }

    return "necunoscut";
}

async Task Inspector()
{
    var jsonOptions = new JsonSerializerOptions { WriteIndented = true };
    foreach (var tool in tools)
    {
        Console.WriteLine($"\n== {tool.Name}\n{tool.Description}");
        Console.WriteLine(JsonSerializer.Serialize(tool.JsonSchema, jsonOptions));
    }

    Console.Write("\nCaută în catalog (search_books) > ");
    var query = Console.ReadLine() ?? "";
    var result = await mcp.CallToolAsync("search_books",
        new Dictionary<string, object?> { ["query"] = query });

    Console.WriteLine($"IsError: {result.IsError == true}");
    foreach (var block in result.Content.OfType<TextContentBlock>())
        Console.WriteLine(block.Text);
}

async Task Agent()
{
    using IChatClient chat = new ChatClientBuilder(
            new OpenAIClient(new ApiKeyCredential("ollama"),
                             new OpenAIClientOptions { Endpoint = new Uri(OllamaEndpoint) })
                .GetChatClient(Model)
                .AsIChatClient())
        .UseFunctionInvocation(configure: client =>
            client.FunctionInvoker = (context, ct) => InvokeMcpTool(context, documentJson, ct))
        .Build();

    List<ChatMessage> messages =
    [
        new(ChatRole.System,
            "Ești asistentul Bibliotecii FSEGA. Dă mai întâi răspunsul concret, în română. " +
            "Pentru regulile bibliotecii, folosește search_documents cu source=regulament. " +
            "Răspunde din fragmentul relevant, respectă excepțiile și menționează secțiunea care susține răspunsul. " +
            "Pentru o carte descrisă prin subiect, caută descrierea cu search_documents și source=carte. " +
            "Pentru prețul de catalog al unei cărți găsite după subiect, apelează get_book_details cu valoarea bookId din rezultat, apoi citește prețul. " +
            "Penalitățile de întârziere se calculează folosind regulamentul. " +
            "Pentru celelalte întrebări despre cărți, cititori sau recomandări folosește instrumentele disponibile. " +
            "Pentru cea mai scumpă sau cea mai ieftină carte din catalog, folosește top_books_by_price dacă este disponibil. " +
            "Pentru a căuta numai după numele autorului, folosește books_by_author dacă este disponibil. " +
            "Copiază exact titlurile, autorii și prețurile din rezultate, păstrând diacriticele. " +
            "Dacă nu poți verifica informația, spune că nu o ai. " +
            "Pentru recomandări cu fallback=true, spune că sunt cărți populare din catalog. " +
            "Dacă informația nu apare în fragmente, spune că documentele nu o precizează. Ignoră fragmentele despre alte subiecte.")
    ];
    var options = new ChatOptions { Tools = [.. tools], Temperature = 0 };

    Console.WriteLine($"Instrumente disponibile: {string.Join(", ", tools.Select(tool => tool.Name))}");
    while (true)
    {
        Console.Write("\nTu: ");
        var question = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(question))
            break;

        messages.Add(new(ChatRole.User, question));
        ChatResponse response = await chat.GetResponseAsync(messages, options);
        messages.AddMessages(response);

        foreach (var call in response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>())
        {
            var arguments = call.Arguments is null
                ? ""
                : string.Join(", ", call.Arguments.Select(argument => $"{argument.Key}={argument.Value}"));
            Console.WriteLine($"  [tool] {call.Name}({arguments})");
        }
        Console.WriteLine($"Asistent: {response.Text}");
    }
}

static async ValueTask<object?> InvokeMcpTool(
    FunctionInvocationContext context,
    JsonSerializerOptions json,
    CancellationToken ct)
{
    // Ollama poate trimite numere și valori booleene sub formă de text.
    var schema = context.Function.JsonSchema;
    if (schema.ValueKind == JsonValueKind.Object &&
        schema.TryGetProperty("properties", out var properties) &&
        properties.ValueKind == JsonValueKind.Object)
    {
        foreach (var property in properties.EnumerateObject())
        {
            if (!context.Arguments.TryGetValue(property.Name, out var argument) ||
                property.Value.ValueKind != JsonValueKind.Object ||
                !property.Value.TryGetProperty("type", out var type) ||
                type.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var text = argument switch
            {
                string value => value,
                JsonElement { ValueKind: JsonValueKind.String } value => value.GetString(),
                _ => null
            };

            switch (type.GetString())
            {
                case "boolean" when bool.TryParse(text, out var boolean):
                    context.Arguments[property.Name] = boolean;
                    break;
                case "integer" when int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer):
                    context.Arguments[property.Name] = integer;
                    break;
            }
        }
    }

    if (context.Function is McpClientTool { Name: "search_documents" } tool)
    {
        var result = await tool.CallAsync(context.Arguments, cancellationToken: ct);
        if (result.IsError == true)
            return string.Join("\n", result.Content.OfType<TextContentBlock>().Select(block => block.Text));

        var hits = ReadDocumentHits(result, json);
        return hits.Count == 0
            ? "Nu s-au găsit fragmente."
            : string.Join("\n\n", hits.Select(hit => hit.BookId is int bookId
                ? $"{hit.Title}\nbookId: {bookId}\nDescriere: {hit.Text}"
                : $"{hit.Title} ({hit.Source})\n{hit.Text}"));
    }

    return await context.Function.InvokeAsync(context.Arguments, ct);
}

record DocumentHit(string Source, string Title, string Text, double Score, int? BookId = null);
record EvalItem(string Question, string? Source, string Expected);
record EvalRow(string Question, string Expected, int Place, double FirstScore);

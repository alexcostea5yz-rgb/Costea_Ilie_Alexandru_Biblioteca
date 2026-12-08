using System.ClientModel;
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
Console.Write("1 Inspector, 2 Agent > ");
var mode = Console.ReadLine();
if (mode is not ("1" or "2"))
{
    Console.Error.WriteLine("Alege 1 pentru Inspector sau 2 pentru Agent.");
    return;
}

var transport = new HttpClientTransport(new HttpClientTransportOptions
{
    Endpoint = new Uri(McpEndpoint)
});
await using McpClient mcp = await McpClient.CreateAsync(transport);
IList<McpClientTool> tools = await mcp.ListToolsAsync();

if (mode == "1")
    await Inspector();
else
    await Agent();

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
        .UseFunctionInvocation(configure: client => client.FunctionInvoker = InvokeMcpTool)
        .Build();

    List<ChatMessage> messages =
    [
        new(ChatRole.System,
            "Ești asistentul Bibliotecii FSEGA. Răspunzi în limba română. " +
            "Pentru orice informație despre cărți, cititori sau recomandări folosește instrumentele disponibile. " +
            "Pentru cea mai scumpă sau cea mai ieftină carte din catalog, folosește top_books_by_price dacă este disponibil. " +
            "Pentru a căuta numai după numele autorului, folosește books_by_author dacă este disponibil. " +
            "Copiază exact titlurile, autorii și prețurile din rezultate, păstrând diacriticele. " +
            "Dacă nu poți verifica informația, spune că nu o ai. " +
            "Pentru recomandări cu fallback=true, spune că sunt cărți populare din catalog. " +
            "Pentru întrebări generale, răspunde fără a consulta instrumentele catalogului.")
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

static ValueTask<object?> InvokeMcpTool(FunctionInvocationContext context, CancellationToken ct)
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

    return context.Function.InvokeAsync(context.Arguments, ct);
}

using System.ComponentModel;
using Biblioteca.Rag;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Biblioteca.Mcp;

[McpServerToolType]
public static class DocumentTools
{
    [McpServerTool(Name = "search_documents", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Caută după sens în regulamentul Bibliotecii și în descrierile cărților. " +
                 "Folosește-l pentru întrebări despre reguli (împrumut, termene, penalități, program, sala de lectură) " +
                 "și când cititorul descrie subiectul unei cărți, nu titlul ei. " +
                 "Întoarce fragmentele cele mai apropiate de întrebare, cu sursa, titlul și scorul de similaritate.")]
    public static Task<List<DocumentHit>> SearchDocuments(
        DocumentIndex index,
        [Description("Întrebarea sau descrierea, în cuvintele cititorului.")] string query,
        [Description("Unde caută: 'regulament', 'carte' sau gol pentru ambele.")] string? source = null,
        [Description("Câte fragmente (1–8). Implicit 3.")] int top = 3,
        CancellationToken ct = default)
    {
        var src = string.IsNullOrWhiteSpace(source) ? null : source.Trim().ToLowerInvariant();
        if (src is not (null or "regulament" or "carte"))
            throw new McpException("Sursa trebuie să fie regulament, carte sau goală pentru ambele.");

        return index.SearchAsync(query.Trim(), Math.Clamp(top, 1, 8), src, ct);
    }
}

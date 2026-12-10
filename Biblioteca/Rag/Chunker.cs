// Rag/Chunker.cs
// Împarte un document Markdown în fragmente (chunks).
// Trei moduri, pentru Misiunea 3:
//   "document"  = tot documentul este un singur fragment
//   "sectiuni"  = câte un fragment pentru fiecare titlu "## ..." (implicit)
//   "propozitii"= câte un fragment pentru fiecare propoziție, cu titlul secțiunii în față
namespace Biblioteca.Rag;

public static class Chunker
{
    public static List<RegulationFragment> Split(string markdown, string mode)
    {
        var sections = new List<(string Title, string Text)>();
        string? title = null;
        var body = new List<string>();

        foreach (var raw in markdown.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("## "))
            {
                if (title is not null) sections.Add((title, string.Join(" ", body).Trim()));
                title = line[3..].Trim();
                body.Clear();
            }
            else if (title is not null && line.Trim().Length > 0 && !line.StartsWith(">"))
            {
                body.Add(line.Trim());
            }
        }
        if (title is not null) sections.Add((title, string.Join(" ", body).Trim()));

        return mode switch
        {
            // Fragmentul integral acoperă toate secțiunile din care este compus.
            "document" => sections.Count == 0 ? [] : [new(
                "Regulamentul Bibliotecii (tot documentul)",
                string.Join("\n", sections.Select(s => $"{s.Title}. {s.Text}")),
                sections.Select(s => s.Title).ToArray())],

            "propozitii" => sections
                .SelectMany(s => s.Text
                    .Split(". ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select((p, i) => new RegulationFragment(
                        $"{s.Title} ({i + 1})", $"{s.Title}: {p.TrimEnd('.')}.", [s.Title])))
                .ToList(),

            "sectiuni" => sections.Select(s => new RegulationFragment(
                s.Title, $"{s.Title}. {s.Text}", [s.Title])).ToList(),

            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Folosiți sectiuni, propozitii sau document.")
        };
    }
}

public record RegulationFragment(string Title, string Text, string[] Sections);

using System.ComponentModel.DataAnnotations;
using Biblioteca.Rag;

namespace Biblioteca.Models;

public class AskViewModel
{
    [Display(Name = "Întrebarea")]
    [Required(ErrorMessage = "Scrieți o întrebare.")]
    public string Question { get; set; } = "";

    public string? Answer { get; set; }
    public List<DocumentHit> Sources { get; set; } = [];
    public long Milliseconds { get; set; }
}

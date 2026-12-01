
namespace Biblioteca.Models;

public class AuthorDetailsViewModel
{
    public int ID { get; set; }

    public string FullName { get; set; } = "";

    public List<BookListItem> Books { get; set; } = new();

    public int TotalOrders { get; set; }

    public decimal AveragePrice { get; set; }
}

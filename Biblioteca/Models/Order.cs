namespace Biblioteca.Models;

public class Order
{
    public int OrderID { get; set; }
    public int CustomerID { get; set; }
    public int BookID { get; set; }
    public DateTime OrderDate { get; set; }

    public Customer Customer { get; set; } = null!;
    public Book Book { get; set; } = null!;
}
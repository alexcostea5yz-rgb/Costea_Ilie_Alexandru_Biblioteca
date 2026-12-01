using Microsoft.EntityFrameworkCore;

public class BibliotecaContext(DbContextOptions<BibliotecaContext> options) : DbContext(options)
{
    public DbSet<Biblioteca.Models.Book> Book { get; set; } = default!;
}

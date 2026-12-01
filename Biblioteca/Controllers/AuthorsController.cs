
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Biblioteca.Models;

public class AuthorsController : Controller
{
    private readonly BibliotecaContext _context;

    public AuthorsController(BibliotecaContext context)
    {
        _context = context;
    }

    // GET: Authors
    public async Task<IActionResult> Index()
    {
        return View(await _context.Author
            .OrderBy(a => a.LastName)
            .ToListAsync());
    }

    // GET: Authors/Details/5
    public async Task<IActionResult> Details(int? id)
    {
        if (id == null)
            return NotFound();

        var author = await _context.Author
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.ID == id);

        if (author == null)
            return NotFound();

        var query = _context.Book
            .AsNoTracking()
            .Where(b => b.AuthorID == id);

        var books = await query
            .OrderBy(b => b.Title)
            .Select(b => new BookListItem(
                b.ID,
                b.Title,
                b.Author!.FirstName + " " + b.Author.LastName,
                b.Genre != null ? b.Genre.Name : "",
                b.Price,
                b.Orders.Count
            ))
            .ToListAsync();

        var totalOrders = await query
            .SumAsync(b => b.Orders.Count);

        // Varianta B1 - pret mediu calculat in SQL
        var averagePrice = await query
            .AverageAsync(b => (decimal?)b.Price) ?? 0;

        var vm = new AuthorDetailsViewModel
        {
            ID = author.ID,
            FullName = author.FullName,
            Books = books,
            TotalOrders = totalOrders,
            AveragePrice = averagePrice
        };

        return View(vm);
    }

    // GET: Authors/Create
    public IActionResult Create()
    {
        return View();
    }

    // POST: Authors/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        [Bind("FirstName,LastName")] Author author)
    {
        if (ModelState.IsValid)
        {
            _context.Author.Add(author);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

        return View(author);
    }

    // GET: Authors/Edit/5
    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null)
            return NotFound();

        var author = await _context.Author.FindAsync(id);

        if (author == null)
            return NotFound();

        return View(author);
    }

    // POST: Authors/Edit/5
    [HttpPost]
    [ActionName("Edit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditPost(int? id)
    {
        if (id == null)
            return NotFound();

        var author = await _context.Author.FindAsync(id);

        if (author == null)
            return NotFound();

        if (await TryUpdateModelAsync(
            author, "",
            a => a.FirstName,
            a => a.LastName))
        {
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

        return View("Edit", author);
    }

    // GET: Authors/Delete/5
    public async Task<IActionResult> Delete(int? id)
    {
        if (id == null)
            return NotFound();

        var author = await _context.Author
            .FirstOrDefaultAsync(a => a.ID == id);

        if (author == null)
            return NotFound();

        return View(author);
    }

    // POST: Authors/Delete/5
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var author = await _context.Author.FindAsync(id);

        if (author != null)
        {
            _context.Author.Remove(author);
            await _context.SaveChangesAsync();
        }

        return RedirectToAction(nameof(Index));
    }

    private bool AuthorExists(int id)
    {
        return _context.Author.Any(a => a.ID == id);
    }
}


using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Biblioteca.Models;
using System.Diagnostics;

public class BooksController : Controller
{
    private readonly BibliotecaContext _context;
    private readonly ILogger<BooksController> _logger;

    public BooksController(
        BibliotecaContext context,
        ILogger<BooksController> logger)
    {
        _context = context;
        _logger = logger;
    }

    // GET: Books - Sortare si cautare
    public async Task<IActionResult> Index(
        string? sortOrder, string? searchString)
    {
        ViewData["TitleSortParm"] =
            sortOrder == "title" ? "title_desc" : "title";

        ViewData["PriceSortParm"] =
            sortOrder == "price" ? "price_desc" : "price";

        ViewData["CurrentFilter"] = searchString;
        ViewData["CurrentSort"] = sortOrder;

        var books = _context.Book.AsQueryable();

        if (!string.IsNullOrEmpty(searchString))
        {
            books = books.Where(
                b => b.Title.Contains(searchString));
        }

        books = sortOrder switch
        {
            "title" => books.OrderBy(b => b.Title),

            "title_desc" => books.OrderByDescending(b => b.Title),

            "price" => books.OrderBy(b => b.Price),

            "price_desc" => books.OrderByDescending(b => b.Price),

            // Varianta B1
            _ => books.OrderByDescending(b => b.Price)
        };

        var rows = await books
            .Select(b => new BookListItem(
                b.ID,
                b.Title,
                b.Author != null
                    ? b.Author.FirstName + " " + b.Author.LastName
                    : "",
                b.Genre != null ? b.Genre.Name : "",
                b.Price,
                b.Orders.Count
            ))
            .ToListAsync();

        return View(rows);
    }

    // GET: Books/Details/5
    public async Task<IActionResult> Details(int? id)
    {
        if (id == null)
            return NotFound();

        var book = await _context.Book
            .FirstOrDefaultAsync(m => m.ID == id);

        if (book == null)
            return NotFound();

        return View(book);
    }

    private void PopulateLists(
        int? authorID = null,
        int? genreID = null)
    {
        ViewData["AuthorID"] = new SelectList(
            _context.Author.OrderBy(a => a.LastName),
            "ID", "FullName", authorID);

        ViewData["GenreID"] = new SelectList(
            _context.Genre.OrderBy(g => g.Name),
            "ID", "Name", genreID);
    }

    // GET: Books/Create
    public IActionResult Create()
    {
        PopulateLists();
        return View();
    }

    // POST: Books/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        [Bind("ID,Title,Year,Price,Description,AuthorID,GenreID")]
        Book book)
    {
        if (ModelState.IsValid)
        {
            _context.Add(book);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

        PopulateLists(book.AuthorID, book.GenreID);
        return View(book);
    }

    // GET: Books/Edit/5
    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null)
            return NotFound();

        var book = await _context.Book.FindAsync(id);

        if (book == null)
            return NotFound();

        var vm = new BookEditViewModel
        {
            ID = book.ID,
            Title = book.Title,
            Price = book.Price,
            AuthorID = book.AuthorID,
            GenreID = book.GenreID
        };

        PopulateLists(vm.AuthorID, vm.GenreID);

        return View(vm);
    }

    // POST: Books/Edit/5
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        int id, BookEditViewModel vm)
    {
        if (id != vm.ID)
            return NotFound();

        if (!ModelState.IsValid)
        {
            PopulateLists(vm.AuthorID, vm.GenreID);
            return View(vm);
        }

        var book = await _context.Book.FindAsync(id);

        if (book == null)
            return NotFound();

        book.Title = vm.Title;
        book.Price = vm.Price;
        book.AuthorID = vm.AuthorID;
        book.GenreID = vm.GenreID;

        await _context.SaveChangesAsync();

        return RedirectToAction(nameof(Index));
    }

    // GET: Books/Delete/5
    public async Task<IActionResult> Delete(int? id)
    {
        if (id == null)
            return NotFound();

        var book = await _context.Book
            .FirstOrDefaultAsync(m => m.ID == id);

        if (book == null)
            return NotFound();

        return View(book);
    }

    // POST: Books/Delete/5
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int? id)
    {
        var book = await _context.Book.FindAsync(id);

        if (book != null)
        {
            _context.Book.Remove(book);
        }

        await _context.SaveChangesAsync();

        return RedirectToAction(nameof(Index));
    }

    private bool BookExists(int? id)
    {
        return _context.Book.Any(e => e.ID == id);
    }
}

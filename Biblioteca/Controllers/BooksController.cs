using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Biblioteca.Models;
using Biblioteca.Rag;
using System.Diagnostics;
using Microsoft.Extensions.ML;
using OllamaSharp.Models.Exceptions;

public class BooksController : Controller
{
    private readonly BibliotecaContext _context;
    private readonly DocumentIndex _index;
    private readonly ILogger<BooksController> _logger;

    public BooksController(
        BibliotecaContext context,
        DocumentIndex index,
        ILogger<BooksController> logger)
    {
        _context = context;
        _index = index;
        _logger = logger;
    }

    // GET: Books
    public async Task<IActionResult> Index(
        string? sortOrder,
        string? currentFilter,
        string? searchString,
        int? pageNumber,
        int? minYear,
        int? maxYear)
    {
        sortOrder ??= "price_desc";

        ViewData["CurrentSort"] = sortOrder;

        ViewData["TitleSortParm"] =
            sortOrder == "title" ? "title_desc" : "title";

        ViewData["PriceSortParm"] =
            sortOrder == "price" ? "price_desc" : "price";

        ViewData["AuthorSortParm"] =
            sortOrder == "author" ? "author_desc" : "author";

        if (searchString != null)
            pageNumber = 1;
        else
            searchString = currentFilter;

        ViewData["CurrentFilter"] = searchString;
        ViewData["MinYear"] = minYear;
        ViewData["MaxYear"] = maxYear;

        var books = _context.Book
            .AsNoTracking()
            .AsQueryable();

        // Cautare dupa titlu
        if (!string.IsNullOrEmpty(searchString))
        {
            books = books.Where(
                b => b.Title.Contains(searchString));
        }

        // Varianta A2 - filtrare dupa interval de ani
        if (minYear.HasValue)
        {
            books = books.Where(
                b => b.Year >= minYear.Value);
        }

        if (maxYear.HasValue)
        {
            books = books.Where(
                b => b.Year <= maxYear.Value);
        }

        // Sortare
        books = sortOrder switch
        {
            "title" => books.OrderBy(b => b.Title)
                .ThenBy(b => b.ID),

            "title_desc" => books.OrderByDescending(b => b.Title)
                .ThenBy(b => b.ID),

            "price" => books.OrderBy(b => b.Price)
                .ThenBy(b => b.ID),

            "price_desc" => books.OrderByDescending(b => b.Price)
                .ThenBy(b => b.ID),

            "author" => books
                .OrderBy(b => b.Author != null
                    ? b.Author.LastName : "")
                .ThenBy(b => b.Author != null
                    ? b.Author.FirstName : "")
                .ThenBy(b => b.ID),

            "author_desc" => books
                .OrderByDescending(b => b.Author != null
                    ? b.Author.LastName : "")
                .ThenByDescending(b => b.Author != null
                    ? b.Author.FirstName : "")
                .ThenBy(b => b.ID),

            // Varianta B1 - pret descrescator
            _ => books.OrderByDescending(b => b.Price)
                .ThenBy(b => b.ID)
        };

        // Proiectie
        var rows = books.Select(b => new BookListItem(
            b.ID,
            b.Title,
            b.Author != null
                ? b.Author.FirstName + " " + b.Author.LastName
                : "",
            b.Genre != null ? b.Genre.Name : "",
            b.Price,
            b.Orders.Count
        ));

        // Varianta A2 - 7 carti pe pagina
        const int pageSize = 7;

        return View(
            await PaginatedList<BookListItem>.CreateAsync(
                rows, pageNumber ?? 1, pageSize));
    }

    // GET: Books/Details/5
    public async Task<IActionResult> Details(int? id)
    {
        if (id == null)
            return NotFound();

        var book = await _context.Book
            .Include(b => b.Author)
            .Include(b => b.Genre)
            .Include(b => b.Orders)
                .ThenInclude(o => o.Customer)
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.ID == id);

        if (book == null)
            return NotFound();

        return View(book);
    }

    // Dropdown-uri pentru autori si genuri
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
            await RefreshBookIndexAsync(book.ID);

            return RedirectToAction(nameof(Index));
        }

        PopulateLists(book.AuthorID, book.GenreID);
        return View(book);
    }

    // Laboratorul 5 - Sugerarea automata a genului
    public record SuggestGenreRequest(string Description);

    [HttpPost]
    public IActionResult SuggestGenre(
        [FromBody] SuggestGenreRequest req,
        [FromServices]
        PredictionEnginePool<BookText, GenrePrediction> pool)
    {
        if (string.IsNullOrWhiteSpace(req.Description))
            return BadRequest("Descrierea este goală.");

        var p = pool.Predict(
            "GenreClassifier",
            new BookText
            {
                Description = req.Description
            });

        return Json(new
        {
            genre = p.Genre,
            confidence = p.Score.Max()
        });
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
            Description = book.Description,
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
        book.Description = vm.Description;
        book.AuthorID = vm.AuthorID;
        book.GenreID = vm.GenreID;

        await _context.SaveChangesAsync();
        await RefreshBookIndexAsync(book.ID);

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
        if (id.HasValue)
            await _index.RemoveBookAsync(id.Value);

        return RedirectToAction(nameof(Index));
    }

    private async Task RefreshBookIndexAsync(int bookId)
    {
        try
        {
            await _index.IndexBookAsync(_context, bookId);
        }
        catch (Exception ex) when (ex is HttpRequestException or OllamaException or TaskCanceledException)
        {
            _logger.LogWarning(ex, "Cartea {BookId} a fost salvată, dar indexul nu s-a actualizat.", bookId);
            TempData["IndexWarning"] = "Cartea a fost salvată. Căutarea după sens se va actualiza la o salvare reușită sau la repornirea Bibliotecii cu Ollama disponibil.";
        }
    }

    private bool BookExists(int? id)
    {
        return _context.Book.Any(e => e.ID == id);
    }
}

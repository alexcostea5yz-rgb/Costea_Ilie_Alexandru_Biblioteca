
// GET: Books
using Biblioteca.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

public async Task<IActionResult> Index(
    string? sortOrder,
    string? currentFilter,
    string? searchString,
    int? pageNumber)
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

    var books = _context.Book
        .AsNoTracking()
        .AsQueryable();

    if (!string.IsNullOrEmpty(searchString))
    {
        books = books.Where(
            b => b.Title.Contains(searchString));
    }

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

        // Varianta B1
        _ => books.OrderByDescending(b => b.Price)
            .ThenBy(b => b.ID)
    };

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

    // Varianta A2
    const int pageSize = 7;

    return View(
        await PaginatedList<BookListItem>.CreateAsync(
            rows, pageNumber ?? 1, pageSize));
}

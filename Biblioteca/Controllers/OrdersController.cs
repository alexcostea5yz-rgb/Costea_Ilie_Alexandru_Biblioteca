
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Biblioteca.Models;

public class OrdersController : Controller
{
    private readonly BibliotecaContext _context;

    public OrdersController(BibliotecaContext context)
    {
        _context = context;
    }

    // GET: Orders
    public async Task<IActionResult> Index(int? customerID)
    {
        ViewData["CustomerID"] = new SelectList(
            _context.Customer.OrderBy(c => c.Name),
            "CustomerID", "Name", customerID);

        var orders = _context.Order
            .Include(o => o.Customer)
            .Include(o => o.Book)
            .AsNoTracking()
            .AsQueryable();

        if (customerID.HasValue)
        {
            orders = orders.Where(
                o => o.CustomerID == customerID.Value);
        }

        return View(await orders
            .OrderByDescending(o => o.OrderDate)
            .ToListAsync());
    }

    // GET: Orders/Details/5
    public async Task<IActionResult> Details(int? id)
    {
        if (id == null)
            return NotFound();

        var order = await _context.Order
            .Include(o => o.Customer)
            .Include(o => o.Book)
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.OrderID == id);

        if (order == null)
            return NotFound();

        return View(order);
    }

    private void PopulateLists(
        int? customerID = null,
        int? bookID = null)
    {
        ViewData["CustomerID"] = new SelectList(
            _context.Customer.OrderBy(c => c.Name),
            "CustomerID", "Name", customerID);

        ViewData["BookID"] = new SelectList(
            _context.Book.OrderBy(b => b.Title),
            "ID", "Title", bookID);
    }

    // GET: Orders/Create
    public IActionResult Create()
    {
        PopulateLists();

        return View(new Order
        {
            OrderDate = DateTime.Today
        });
    }

    // POST: Orders/Create
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        [Bind("CustomerID,BookID,OrderDate")] Order order)
    {
        ModelState.Remove("Customer");
        ModelState.Remove("Book");

        if (!await _context.Customer.AnyAsync(
            c => c.CustomerID == order.CustomerID))
        {
            ModelState.AddModelError(
                "CustomerID", "Selectează un cititor valid.");
        }

        if (!await _context.Book.AnyAsync(
            b => b.ID == order.BookID))
        {
            ModelState.AddModelError(
                "BookID", "Selectează o carte validă.");
        }

        if (ModelState.IsValid)
        {
            _context.Order.Add(order);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

        PopulateLists(order.CustomerID, order.BookID);

        return View(order);
    }

    // GET: Orders/Edit/5
    public async Task<IActionResult> Edit(int? id)
    {
        if (id == null)
            return NotFound();

        var order = await _context.Order.FindAsync(id);

        if (order == null)
            return NotFound();

        PopulateLists(order.CustomerID, order.BookID);

        return View(order);
    }

    // POST: Orders/Edit/5
    [HttpPost]
    [ActionName("Edit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditPost(int? id)
    {
        if (id == null)
            return NotFound();

        var order = await _context.Order.FindAsync(id);

        if (order == null)
            return NotFound();

        var updated = await TryUpdateModelAsync(
            order, "",
            o => o.CustomerID,
            o => o.BookID,
            o => o.OrderDate);

        if (!await _context.Customer.AnyAsync(
            c => c.CustomerID == order.CustomerID))
        {
            ModelState.AddModelError(
                "CustomerID", "Selectează un cititor valid.");
        }

        if (!await _context.Book.AnyAsync(
            b => b.ID == order.BookID))
        {
            ModelState.AddModelError(
                "BookID", "Selectează o carte validă.");
        }

        if (updated && ModelState.IsValid)
        {
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(Index));
        }

        PopulateLists(order.CustomerID, order.BookID);

        return View("Edit", order);
    }

    // GET: Orders/Delete/5
    public async Task<IActionResult> Delete(int? id)
    {
        if (id == null)
            return NotFound();

        var order = await _context.Order
            .Include(o => o.Customer)
            .Include(o => o.Book)
            .FirstOrDefaultAsync(o => o.OrderID == id);

        if (order == null)
            return NotFound();

        return View(order);
    }

    // POST: Orders/Delete/5
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int id)
    {
        var order = await _context.Order.FindAsync(id);

        if (order != null)
        {
            _context.Order.Remove(order);
            await _context.SaveChangesAsync();
        }

        return RedirectToAction(nameof(Index));
    }
}

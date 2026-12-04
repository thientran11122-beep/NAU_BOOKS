
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class DashboardController : Controller
    {
        private readonly BookService _bookService;

        public DashboardController(BookService bookService)
        {
            _bookService = bookService;
        }

        public async Task<IActionResult> Index()
        {
            ViewBag.TotalBooks = await _bookService.CountAsync();

            return View();
        }
    }
}

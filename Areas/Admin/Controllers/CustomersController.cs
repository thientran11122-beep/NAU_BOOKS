
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;
using NAU_BOOKS.Web.ViewModels;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Admin")]
    public class CustomersController : Controller
    {
        private readonly IMongoCollection<User> _users;
        private readonly OrderService _orderService;
        private readonly MembershipService _membershipService;

        public CustomersController(
            MongoDbService mongoDbService,
            OrderService orderService,
            MembershipService membershipService)
        {
            _users = mongoDbService.Database
                .GetCollection<User>("Users");

            _orderService = orderService;
            _membershipService = membershipService;
        }

        // DANH SÁCH TÀI KHOẢN
        [HttpGet]
        public async Task<IActionResult> Index(
            string? keyword,
            string? role)
        {
            var filter = Builders<User>.Filter.Empty;

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var safeKeyword = Regex.Escape(keyword.Trim());
                var regex = new BsonRegularExpression(safeKeyword, "i");

                filter &= Builders<User>.Filter.Or(
                    Builders<User>.Filter.Regex(x => x.FullName, regex),
                    Builders<User>.Filter.Regex(x => x.Email, regex),
                    Builders<User>.Filter.Regex(x => x.Phone, regex)
                );
            }

            if (!string.IsNullOrWhiteSpace(role) &&
                (role == "Customer" || role == "Admin"))
            {
                filter &= Builders<User>.Filter.Eq(x => x.Role, role);
            }

            var customers = await _users
                .Find(filter)
                .SortByDescending(x => x.CreatedAt)
                .ToListAsync();

            ViewBag.Keyword = keyword;
            ViewBag.SelectedRole = role;

            ViewBag.TotalAccounts = await _users.CountDocumentsAsync(
                Builders<User>.Filter.Empty);

            ViewBag.TotalCustomers = await _users.CountDocumentsAsync(
                Builders<User>.Filter.Eq(x => x.Role, "Customer"));

            ViewBag.TotalAdmins = await _users.CountDocumentsAsync(
                Builders<User>.Filter.Eq(x => x.Role, "Admin"));

            ViewBag.LockedCustomers = await _users.CountDocumentsAsync(
                Builders<User>.Filter.And(
                    Builders<User>.Filter.Eq(x => x.Role, "Customer"),
                    Builders<User>.Filter.Eq(x => x.IsLocked, true)
                ));

            return View(customers);
        }

        // CHI TIẾT KHÁCH HÀNG
        [HttpGet]
        public async Task<IActionResult> Details(string id)
        {
            if (!ObjectId.TryParse(id, out _))
                return NotFound();

            var customer = await _users
                .Find(x => x.Id == id)
                .FirstOrDefaultAsync();

            if (customer == null)
                return NotFound();

            var orders = await _orderService.GetByUserIdAsync(id);

            var model = new AdminCustomerDetailsViewModel
            {
                Customer = customer,
                Orders = orders ?? new List<Order>()
            };
            ViewBag.MembershipTier =
                await _membershipService.GetTierByKeyAsync(customer.MembershipTierKey);

            return View(model);
        }

        // KHÓA TÀI KHOẢN KHÁCH HÀNG
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Lock(string id, string? reason)
        {
            if (!ObjectId.TryParse(id, out _))
                return NotFound();

            var customer = await _users
                .Find(x => x.Id == id)
                .FirstOrDefaultAsync();

            if (customer == null)
                return NotFound();

            // Không cho khóa tài khoản Admin
            if (customer.Role != "Customer")
            {
                TempData["Error"] =
                    "Chỉ được phép khóa tài khoản khách hàng.";

                return RedirectToAction(nameof(Index));
            }

            if (customer.IsLocked)
            {
                TempData["Error"] = "Tài khoản này đã bị khóa.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var update = Builders<User>.Update
                .Set(x => x.IsLocked, true)
                .Set(x => x.LockedAt, DateTime.UtcNow)
                .Set(x => x.LockReason,
                    string.IsNullOrWhiteSpace(reason)
                        ? "Tài khoản bị khóa bởi quản trị viên."
                        : reason.Trim());

            await _users.UpdateOneAsync(
                x => x.Id == id && x.Role == "Customer",
                update
            );

            TempData["Success"] = "Đã khóa tài khoản khách hàng.";
            return RedirectToAction(nameof(Details), new { id });
        }

        // MỞ KHÓA TÀI KHOẢN
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Unlock(string id)
        {
            if (!ObjectId.TryParse(id, out _))
                return NotFound();

            var update = Builders<User>.Update
                .Set(x => x.IsLocked, false)
                .Set(x => x.LockedAt, null)
                .Set(x => x.LockReason, string.Empty);

            var result = await _users.UpdateOneAsync(
                x => x.Id == id && x.Role == "Customer",
                update
            );

            if (result.MatchedCount == 0)
            {
                TempData["Error"] =
                    "Không tìm thấy tài khoản khách hàng cần mở khóa.";
            }
            else
            {
                TempData["Success"] =
                    "Đã mở khóa tài khoản khách hàng.";
            }

            return RedirectToAction(nameof(Details), new { id });
        }
    }
}

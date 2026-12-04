
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Areas.Admin.Models;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    public class BooksController : Controller
    {
        private readonly BookService _bookService;
        private readonly CategoryService _categoryService;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<BooksController> _logger;

        private const long MaxImageSize = 5 * 1024 * 1024;

        private static readonly string[] AllowedExtensions =
        {
            ".jpg", ".jpeg", ".png", ".webp"
        };

        public BooksController(
            BookService bookService,
            CategoryService categoryService,
            IWebHostEnvironment environment,
            ILogger<BooksController> logger)
        {
            _bookService = bookService;
            _categoryService = categoryService;
            _environment = environment;
            _logger = logger;
        }

        // GET: /Admin/Books
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            try
            {
                var books = await _bookService.GetAllAsync();
                await PopulateCategoryNamesAsync(books);
                return View(books);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi tải danh sách sách.");

                TempData["ErrorMessage"] =
                    "Không thể tải danh sách sách. Vui lòng kiểm tra MongoDB.";

                return View(new List<Book>());
            }
        }

        // GET: /Admin/Books/Details/{id}
        [HttpGet]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return NotFound();

            try
            {
                var book = await _bookService.GetByIdAsync(id);

                if (book == null)
                    return NotFound();

                await PopulateCategoryNamesAsync(new[] { book });

                return View(book);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi xem chi tiết sách {BookId}", id);
                return StatusCode(500, "Không thể tải thông tin sách.");
            }
        }

        // GET: /Admin/Books/Create
        [HttpGet]
        public async Task<IActionResult> Create()
        {
            var model = new CreateBookViewModel();
            await PopulateCategoryOptionsAsync(model);
            return View(model);
        }

        // POST: /Admin/Books/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            CreateBookViewModel model)
        {
            if (!string.IsNullOrWhiteSpace(model.Category))
            {
                try
                {
                    var category = await _categoryService.GetByIdAsync(model.Category);
                    if (category == null || !category.IsActive)
                    {
                        ModelState.AddModelError(
                            nameof(model.Category),
                            "Danh mục đã chọn không tồn tại hoặc đang bị ẩn."
                        );
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Lỗi khi xác thực danh mục {CategoryId}.", model.Category);
                    ModelState.AddModelError(
                        string.Empty,
                        "Không thể xác thực danh mục. Vui lòng kiểm tra kết nối MongoDB."
                    );
                }
            }

            // 1. Kiểm tra giá bán và giá gốc
            if (model.OriginalPrice > 0 &&
                model.OriginalPrice < model.Price)
            {
                ModelState.AddModelError(
                    nameof(model.OriginalPrice),
                    "Giá gốc phải lớn hơn hoặc bằng giá bán."
                );
            }

            // 2. Kiểm tra file ảnh
            var imageFile = model.ImageFile;
            string? extension = null;

            if (imageFile == null || imageFile.Length == 0)
            {
                ModelState.AddModelError(
                    nameof(model.ImageFile),
                    "Vui lòng chọn ảnh bìa sách."
                );
            }
            else
            {
                extension = Path.GetExtension(
                    imageFile.FileName
                ).ToLowerInvariant();

                if (!AllowedExtensions.Contains(extension))
                {
                    ModelState.AddModelError(
                        nameof(model.ImageFile),
                        "Chỉ chấp nhận ảnh JPG, JPEG, PNG hoặc WEBP."
                    );
                }

                if (imageFile.Length > MaxImageSize)
                {
                    ModelState.AddModelError(
                        nameof(model.ImageFile),
                        "Dung lượng ảnh không được vượt quá 5 MB."
                    );
                }

                // Kiểm tra nội dung thực tế của file ảnh
                if (AllowedExtensions.Contains(extension))
                {
                    bool validImage = await IsValidImageAsync(
                        imageFile,
                        extension
                    );

                    if (!validImage)
                    {
                        ModelState.AddModelError(
                            nameof(model.ImageFile),
                            "Nội dung file không đúng định dạng ảnh đã chọn."
                        );
                    }
                }
            }

            // 3. Nếu dữ liệu không hợp lệ thì trả lại form
            if (!ModelState.IsValid)
            {
                var validationErrors = ModelState
                    .Where(entry => entry.Value?.Errors.Count > 0)
                    .SelectMany(entry => entry.Value!.Errors.Select(error =>
                        $"{entry.Key}: {error.ErrorMessage}"));

                _logger.LogWarning(
                    "Dữ liệu thêm sách không hợp lệ. Trường lỗi: {ValidationErrors}",
                    string.Join("; ", validationErrors)
                );

                await PopulateCategoryOptionsAsync(model);
                return View(model);
            }

            // 4. Xác định đường dẫn lưu ảnh
            if (string.IsNullOrWhiteSpace(_environment.WebRootPath))
            {
                _logger.LogError("Không xác định được WebRootPath.");
                ModelState.AddModelError(
                    string.Empty,
                    "Không xác định được thư mục lưu ảnh của website."
                );

                return View(model);
            }

            string uploadFolder = Path.Combine(
                _environment.WebRootPath,
                "uploads",
                "books"
            );

            string fileName = $"{Guid.NewGuid():N}{extension}";

            string filePath = Path.Combine(
                uploadFolder,
                fileName
            );

            string imageUrl = $"/uploads/books/{fileName}";

            bool imageSaved = false;

            try
            {
                // 5. Tạo thư mục nếu chưa tồn tại
                Directory.CreateDirectory(uploadFolder);

                // 6. Lưu ảnh vào wwwroot/uploads/books
                await using (var stream = new FileStream(
                    filePath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    await imageFile!.CopyToAsync(stream);
                }

                imageSaved = true;

                // 7. Chuyển dữ liệu biểu mẫu thành Book Model
                var book = new Book
                {
                    Title = model.Title.Trim(),
                    Author = model.Author.Trim(),
                    Category = model.Category.Trim(),
                    Publisher = model.Publisher?.Trim() ?? string.Empty,
                    ISBN = model.ISBN?.Trim() ?? string.Empty,
                    Description = model.Description.Trim(),
                    ImageUrl = imageUrl,
                    Price = model.Price,
                    OriginalPrice = model.OriginalPrice,
                    Stock = model.Stock,
                    IsFeatured = model.IsFeatured,
                    CreatedAt = DateTime.UtcNow
                };

                // 8. Lưu thông tin sách vào MongoDB
                await _bookService.CreateAsync(book);

                // 9. Thông báo thành công
                TempData["SuccessMessage"] =
                    $"Thêm sách '{book.Title}' thành công!";

                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                // 10. Ghi đầy đủ lỗi vào Terminal
                _logger.LogError(
                    ex,
                    "Lỗi khi thêm sách mới: {BookTitle}",
                    model.Title
                );

                // 11. Xóa ảnh nếu quá trình lưu sách thất bại
                if (imageSaved && System.IO.File.Exists(filePath))
                {
                    try
                    {
                        System.IO.File.Delete(filePath);
                    }
                    catch (Exception deleteException)
                    {
                        _logger.LogError(
                            deleteException,
                            "Không thể xóa ảnh tạm {FilePath}",
                            filePath
                        );
                    }
                }

                // 12. Hiển thị thông báo lỗi
                ModelState.AddModelError(
                    string.Empty,
                    "Không thể lưu sách. Vui lòng thử lại hoặc kiểm tra nhật ký ứng dụng."
                );

                await PopulateCategoryOptionsAsync(model);
                return View(model);
            }
        }

        private async Task PopulateCategoryOptionsAsync(CreateBookViewModel model)
        {
            try
            {
                var categories = await _categoryService.GetActiveAsync();
                model.Categories = categories
                    .Where(category => !string.IsNullOrWhiteSpace(category.Id))
                    .Select(category => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
                    {
                        Text = category.Name,
                        Value = category.Id
                    })
                    .ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Lỗi khi tải danh mục sách.");
                ModelState.AddModelError(
                    string.Empty,
                    "Không thể tải danh mục sách từ MongoDB."
                );
                model.Categories = Array.Empty<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>();
            }
        }

        private async Task PopulateCategoryNamesAsync(IEnumerable<Book> books)
        {
            var categories = await _categoryService.GetAllAsync();
            var names = categories
                .Where(category => !string.IsNullOrWhiteSpace(category.Id))
                .ToDictionary(category => category.Id!, category => category.Name);

            foreach (var book in books)
            {
                book.CategoryName = names.TryGetValue(book.Category, out var name)
                    ? name
                    : "Danh mục không tồn tại";
            }
        }

        // Kiểm tra chữ ký nội dung file ảnh
        private static async Task<bool> IsValidImageAsync(
            IFormFile file,
            string extension)
        {
            byte[] header = new byte[12];

            await using var stream = file.OpenReadStream();

            int bytesRead = await stream.ReadAsync(
                header.AsMemory(0, header.Length)
            );

            if (extension == ".jpg" || extension == ".jpeg")
            {
                return bytesRead >= 3 &&
                       header[0] == 0xFF &&
                       header[1] == 0xD8 &&
                       header[2] == 0xFF;
            }

            if (extension == ".png")
            {
                byte[] pngSignature =
                {
                    0x89, 0x50, 0x4E, 0x47,
                    0x0D, 0x0A, 0x1A, 0x0A
                };

                return bytesRead >= 8 &&
                       header.Take(8).SequenceEqual(pngSignature);
            }

            if (extension == ".webp")
            {
                return bytesRead >= 12 &&
                       header[0] == 'R' &&
                       header[1] == 'I' &&
                       header[2] == 'F' &&
                       header[3] == 'F' &&
                       header[8] == 'W' &&
                       header[9] == 'E' &&
                       header[10] == 'B' &&
                       header[11] == 'P';
            }

            return false;
        }

// ============================================
// GET: /Admin/Books/Edit/{id}
// Hiển thị biểu mẫu chỉnh sửa sách
// ============================================
[HttpGet]
public async Task<IActionResult> Edit(string id)
{
    if (string.IsNullOrWhiteSpace(id))
        return NotFound();

    var book = await _bookService.GetByIdAsync(id);

    if (book == null)
        return NotFound();

    var model = new EditBookViewModel
    {
        Id = book.Id!,
        Title = book.Title,
        Author = book.Author,
        Category = book.Category,
        Publisher = book.Publisher,
        ISBN = book.ISBN,
        Description = book.Description,
        Price = book.Price,
        OriginalPrice = book.OriginalPrice,
        Stock = book.Stock,
        IsFeatured = book.IsFeatured,
        CurrentImageUrl = book.ImageUrl
    };

    return View(model);
}


// ============================================
// POST: /Admin/Books/Edit/{id}
// Lưu thông tin sách đã chỉnh sửa
// ============================================
[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> Edit(
    string id,
    EditBookViewModel model)
{
    if (string.IsNullOrWhiteSpace(id) || id != model.Id)
        return BadRequest();

    var existingBook = await _bookService.GetByIdAsync(id);

    if (existingBook == null)
        return NotFound();

    // Kiểm tra giá gốc
    if (model.OriginalPrice > 0 &&
        model.OriginalPrice < model.Price)
    {
        ModelState.AddModelError(
            nameof(model.OriginalPrice),
            "Giá gốc phải lớn hơn hoặc bằng giá bán."
        );
    }

    string? extension = null;

    // Ảnh mới là tùy chọn
    if (model.ImageFile != null)
    {
        extension = Path.GetExtension(
            model.ImageFile.FileName
        ).ToLowerInvariant();

        string[] allowedExtensions =
        {
            ".jpg", ".jpeg", ".png", ".webp"
        };

        if (!allowedExtensions.Contains(extension))
        {
            ModelState.AddModelError(
                nameof(model.ImageFile),
                "Chỉ chấp nhận ảnh JPG, JPEG, PNG hoặc WEBP."
            );
        }

        if (model.ImageFile.Length == 0)
        {
            ModelState.AddModelError(
                nameof(model.ImageFile),
                "File ảnh không hợp lệ."
            );
        }

        if (model.ImageFile.Length > 5 * 1024 * 1024)
        {
            ModelState.AddModelError(
                nameof(model.ImageFile),
                "Dung lượng ảnh không được vượt quá 5 MB."
            );
        }

        if (model.ImageFile.Length > 0 &&
            allowedExtensions.Contains(extension))
        {
            bool validImage = await IsValidBookImageAsync(
                model.ImageFile,
                extension
            );

            if (!validImage)
            {
                ModelState.AddModelError(
                    nameof(model.ImageFile),
                    "Nội dung file không đúng định dạng ảnh."
                );
            }
        }
    }

    if (!ModelState.IsValid)
    {
        model.CurrentImageUrl = existingBook.ImageUrl;
        return View(model);
    }

    string oldImageUrl = existingBook.ImageUrl;
    string? newImagePath = null;
    string imageUrl = oldImageUrl;

    try
    {
        // Nếu Admin chọn ảnh mới thì lưu ảnh mới
        if (model.ImageFile != null && extension != null)
        {
            string uploadFolder = Path.Combine(
                _environment.WebRootPath,
                "uploads",
                "books"
            );

            Directory.CreateDirectory(uploadFolder);

            string fileName = $"{Guid.NewGuid():N}{extension}";

            newImagePath = Path.Combine(
                uploadFolder,
                fileName
            );

            await using (var stream = new FileStream(
                newImagePath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None))
            {
                await model.ImageFile.CopyToAsync(stream);
            }

            imageUrl = $"/uploads/books/{fileName}";
        }

        // Cập nhật thông tin sách
        existingBook.Title = model.Title.Trim();
        existingBook.Author = model.Author.Trim();
        existingBook.Category = model.Category.Trim();
        existingBook.Publisher = model.Publisher?.Trim() ?? "";
        existingBook.ISBN = model.ISBN?.Trim() ?? "";
        existingBook.Description = model.Description.Trim();
        existingBook.Price = model.Price;
        existingBook.OriginalPrice = model.OriginalPrice;
        existingBook.Stock = model.Stock;
        existingBook.IsFeatured = model.IsFeatured;
        existingBook.ImageUrl = imageUrl;

        // Ghi thay đổi vào MongoDB
        bool updated = await _bookService.UpdateAsync(
            id,
            existingBook
        );

        if (!updated)
        {
            throw new Exception(
                "Không tìm thấy sách để cập nhật trong MongoDB."
            );
        }

        // Chỉ xóa ảnh cũ sau khi MongoDB cập nhật thành công
        if (newImagePath != null)
        {
            DeleteOldBookImage(oldImageUrl);
        }

        TempData["SuccessMessage"] =
            $"Cập nhật sách '{existingBook.Title}' thành công!";

        return RedirectToAction(nameof(Index));
    }
    catch (Exception ex)
    {
        Console.WriteLine("========== LỖI CHỈNH SỬA SÁCH ==========");
        Console.WriteLine(ex.ToString());
        Console.WriteLine("========================================");

        // Nếu cập nhật thất bại, xóa ảnh mới vừa tải lên
        if (!string.IsNullOrWhiteSpace(newImagePath) &&
            System.IO.File.Exists(newImagePath))
        {
            try
            {
                System.IO.File.Delete(newImagePath);
            }
            catch (Exception deleteException)
            {
                Console.WriteLine(deleteException);
            }
        }

        model.CurrentImageUrl = oldImageUrl;

        ModelState.AddModelError(
            string.Empty,
            _environment.IsDevelopment()
                ? $"Không thể cập nhật sách: {ex.Message}"
                : "Không thể cập nhật sách. Vui lòng thử lại."
        );

        return View(model);
    }
}


// ============================================
// Kiểm tra nội dung thực tế của file ảnh
// ============================================
private static async Task<bool> IsValidBookImageAsync(
    IFormFile file,
    string extension)
{
    byte[] header = new byte[12];

    await using var stream = file.OpenReadStream();

    int bytesRead = await stream.ReadAsync(
        header.AsMemory(0, header.Length)
    );

    if (extension == ".jpg" || extension == ".jpeg")
    {
        return bytesRead >= 3 &&
               header[0] == 0xFF &&
               header[1] == 0xD8 &&
               header[2] == 0xFF;
    }

    if (extension == ".png")
    {
        byte[] signature =
        {
            0x89, 0x50, 0x4E, 0x47,
            0x0D, 0x0A, 0x1A, 0x0A
        };

        return bytesRead >= 8 &&
               header.Take(8).SequenceEqual(signature);
    }

    if (extension == ".webp")
    {
        return bytesRead >= 12 &&
               header[0] == 'R' &&
               header[1] == 'I' &&
               header[2] == 'F' &&
               header[3] == 'F' &&
               header[8] == 'W' &&
               header[9] == 'E' &&
               header[10] == 'B' &&
               header[11] == 'P';
    }

    return false;
}


// ============================================
// Xóa ảnh cũ trong thư mục uploads/books
// Chỉ xóa file thuộc thư mục ảnh sách của website
// ============================================
private void DeleteOldBookImage(string? imageUrl)
{
    if (string.IsNullOrWhiteSpace(imageUrl))
        return;

    const string imagePrefix = "/uploads/books/";

    if (!imageUrl.StartsWith(
        imagePrefix,
        StringComparison.OrdinalIgnoreCase))
    {
        return;
    }

    string fileName = Path.GetFileName(imageUrl);

    if (string.IsNullOrWhiteSpace(fileName))
        return;

    string uploadFolder = Path.GetFullPath(
        Path.Combine(
            _environment.WebRootPath,
            "uploads",
            "books"
        )
    );

    string filePath = Path.GetFullPath(
        Path.Combine(uploadFolder, fileName)
    );

    if (!filePath.StartsWith(
        uploadFolder + Path.DirectorySeparatorChar,
        StringComparison.OrdinalIgnoreCase))
    {
        return;
    }

    if (System.IO.File.Exists(filePath))
    {
        System.IO.File.Delete(filePath);
    }
}

// POST: /Admin/Books/Delete/{id}
[HttpPost]
[ValidateAntiForgeryToken]
public async Task<IActionResult> Delete(string id)
{
    // Tìm sách trước khi xóa
    var book = await _bookService.GetByIdAsync(id);

    if (book == null)
    {
        TempData["ErrorMessage"] = "Không tìm thấy sách cần xóa.";
        return RedirectToAction(nameof(Index));
    }

    try
    {
        // Xóa dữ liệu sách trong MongoDB
        bool deleted = await _bookService.DeleteAsync(id);

        if (!deleted)
        {
            TempData["ErrorMessage"] = "Không thể xóa sách trong cơ sở dữ liệu.";
            return RedirectToAction(nameof(Index));
        }

        // Xóa ảnh bìa nếu ảnh nằm trong thư mục uploads/books
        try
        {
            if (!string.IsNullOrWhiteSpace(book.ImageUrl))
            {
                string relativePath = book.ImageUrl
                    .Replace('/', Path.DirectorySeparatorChar)
                    .TrimStart(Path.DirectorySeparatorChar);

                string uploadRoot = Path.GetFullPath(
                    Path.Combine(
                        _environment.WebRootPath,
                        "uploads",
                        "books"
                    )
                );

                string imagePath = Path.GetFullPath(
                    Path.Combine(
                        _environment.WebRootPath,
                        relativePath
                    )
                );

                string allowedPrefix =
                    uploadRoot + Path.DirectorySeparatorChar;

                if (imagePath.StartsWith(
                        allowedPrefix,
                        StringComparison.OrdinalIgnoreCase)
                    && System.IO.File.Exists(imagePath))
                {
                    System.IO.File.Delete(imagePath);
                }
            }
        }
        catch
        {
            // Sách đã được xóa khỏi MongoDB.
            // Nếu xóa file ảnh thất bại, không làm hỏng kết quả xóa sách.
        }

        TempData["SuccessMessage"] =
            $"Đã xóa sách '{book.Title}' thành công.";
    }
    catch
    {
        TempData["ErrorMessage"] =
            "Có lỗi xảy ra khi xóa sách. Vui lòng thử lại.";
    }

    return RedirectToAction(nameof(Index));
}

    }
}

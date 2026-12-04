using System.Security.Cryptography;

namespace NAU_BOOKS.Web.Services;

public sealed class ChristmasImageService
{
    private const long MaximumFileSize = 5 * 1024 * 1024;
    private const string ManagedUrlPrefix = "/uploads/christmas/";
    private static readonly HashSet<string> AllowedExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg",
            ".jpeg",
            ".png",
            ".webp"
        };

    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<ChristmasImageService> _logger;

    public ChristmasImageService(
        IWebHostEnvironment environment,
        ILogger<ChristmasImageService> logger)
    {
        _environment = environment;
        _logger = logger;
    }

    public async Task<string> SaveAsync(
        IFormFile file,
        CancellationToken cancellationToken = default)
    {
        var extension = await ValidateAndGetExtensionAsync(
            file,
            cancellationToken);
        var root = GetUploadDirectory();
        Directory.CreateDirectory(root);

        var fileName = $"{Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant()}{extension}";
        var path = Path.Combine(root, fileName);
        try
        {
            await using var output = new FileStream(
                path,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None);
            await file.CopyToAsync(output, cancellationToken);
        }
        catch (Exception ex) when (
            ex is IOException or
            UnauthorizedAccessException or
            OperationCanceledException)
        {
            DeletePartialFile(path);
            throw;
        }

        return ManagedUrlPrefix + fileName;
    }

    public void DeleteManagedImages(IEnumerable<string?> urls)
    {
        foreach (var url in urls.Where(url => !string.IsNullOrWhiteSpace(url))
                     .Distinct(StringComparer.Ordinal))
        {
            if (!TryResolveManagedPath(url!, out var path))
            {
                _logger.LogWarning(
                    "Bỏ qua đường dẫn ảnh Giáng Sinh không thuộc thư mục quản lý: {ImageUrl}",
                    url);
                continue;
            }

            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (IOException ex)
            {
                _logger.LogError(
                    ex,
                    "Không thể xóa ảnh Giáng Sinh {ImageUrl}.",
                    url);
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogError(
                    ex,
                    "Không có quyền xóa ảnh Giáng Sinh {ImageUrl}.",
                    url);
            }
        }
    }

    private async Task<string> ValidateAndGetExtensionAsync(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (file.Length <= 0 || file.Length > MaximumFileSize)
            throw new InvalidDataException("Ảnh phải có dung lượng tối đa 5 MB.");

        var extension = Path.GetExtension(file.FileName);
        if (!AllowedExtensions.Contains(extension))
            throw new InvalidDataException("Chỉ chấp nhận ảnh JPG, JPEG, PNG hoặc WEBP.");

        var mimeType = file.ContentType
            .Split(';', 2)[0]
            .Trim();
        var expectedMimeTypes = extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" => new[] { "image/jpeg", "image/pjpeg" },
            ".png" => new[] { "image/png" },
            ".webp" => new[] { "image/webp" },
            _ => Array.Empty<string>()
        };

        if (!expectedMimeTypes.Contains(mimeType, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Định dạng MIME của ảnh không hợp lệ.");

        var header = new byte[12];
        await using var input = file.OpenReadStream();
        var bytesRead = await input.ReadAsync(
            header.AsMemory(0, header.Length),
            cancellationToken);

        var signatureMatches = extension.ToLowerInvariant() switch
        {
            ".jpg" or ".jpeg" =>
                bytesRead >= 3 &&
                header[0] == 0xFF &&
                header[1] == 0xD8 &&
                header[2] == 0xFF,
            ".png" =>
                bytesRead >= 8 &&
                header.AsSpan(0, 8).SequenceEqual(
                    new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
            ".webp" =>
                bytesRead >= 12 &&
                header.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                header.AsSpan(8, 4).SequenceEqual("WEBP"u8),
            _ => false
        };

        if (!signatureMatches)
            throw new InvalidDataException("Chữ ký nội dung ảnh không khớp với định dạng tệp.");

        return extension.ToLowerInvariant();
    }

    private string GetUploadDirectory()
    {
        if (string.IsNullOrWhiteSpace(_environment.WebRootPath))
            throw new InvalidOperationException("Không xác định được thư mục wwwroot.");

        return Path.Combine(_environment.WebRootPath, "uploads", "christmas");
    }

    private void DeletePartialFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException ex)
        {
            _logger.LogError(ex, "Không thể dọn tệp ảnh Giáng Sinh chưa hoàn tất {ImagePath}.", path);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogError(ex, "Không có quyền dọn tệp ảnh Giáng Sinh chưa hoàn tất {ImagePath}.", path);
        }
    }

    private bool TryResolveManagedPath(string url, out string path)
    {
        path = string.Empty;
        if (!url.StartsWith(ManagedUrlPrefix, StringComparison.Ordinal) ||
            url.Contains('\\') ||
            url.Contains('?') ||
            url.Contains('#'))
        {
            return false;
        }

        var fileName = url[ManagedUrlPrefix.Length..];
        var extension = Path.GetExtension(fileName);
        if (string.IsNullOrWhiteSpace(fileName) ||
            fileName != Path.GetFileName(fileName) ||
            !AllowedExtensions.Contains(extension) ||
            !Guid.TryParseExact(
                Path.GetFileNameWithoutExtension(fileName),
                "N",
                out _))
        {
            return false;
        }

        path = Path.Combine(GetUploadDirectory(), fileName);
        return true;
    }
}

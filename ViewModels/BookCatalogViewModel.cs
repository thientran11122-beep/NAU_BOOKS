using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.ViewModels
{
    public class BookCatalogViewModel
    {
        public IReadOnlyList<Book> Books { get; set; } = Array.Empty<Book>();
        public IReadOnlyList<Category> Categories { get; set; } = Array.Empty<Category>();
        public string? Keyword { get; set; }
        public string? CategoryId { get; set; }
        public string? PageTitle { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 12;
        public int TotalItems { get; set; }
        public int TotalPages { get; set; }
        public IReadOnlyDictionary<string, long> DeliveredSalesByBook { get; set; } =
            new Dictionary<string, long>();
    }
}

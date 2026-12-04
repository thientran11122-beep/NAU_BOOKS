using System.ComponentModel.DataAnnotations;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.ViewModels
{
    public class BookDetailsViewModel
    {
        public Book Book { get; set; } = new();
        public List<string> DescriptionParagraphs { get; set; } = new();
        public List<string> ImageUrls { get; set; } = new();
        public List<Book> RelatedBooks { get; set; } = new();
        public List<BookReview> Reviews { get; set; } = new();
        public Dictionary<int, int> RatingCounts { get; set; } = new();
        public decimal AverageRating { get; set; }
        public bool CanReview { get; set; }
        public bool HasReviewed { get; set; }
        public string ReviewEligibilityMessage { get; set; } = string.Empty;
        public BookReviewInputViewModel ReviewInput { get; set; } = new();
    }

    public class BookReviewInputViewModel
    {
        [Range(1, 5, ErrorMessage = "Validation.InvalidRating")]
        public int Rating { get; set; } = 5;

        [Required(ErrorMessage = "Validation.Required")]
        [StringLength(
            2000,
            MinimumLength = 10,
            ErrorMessage = "Validation.ReviewLength")]
        public string Comment { get; set; } = string.Empty;
    }
}

namespace NAU_BOOKS.Web.Areas.Admin.Models
{
    public sealed class SupportConversationViewModel
    {
        public string Id { get; set; } = string.Empty;

        public string CustomerName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string Phone { get; set; } = string.Empty;

        public string LastMessage { get; set; } = string.Empty;

        public DateTime LastMessageAt { get; set; }

        public string Status { get; set; } = string.Empty;

        public int UnreadByAdmin { get; set; }
    }
}

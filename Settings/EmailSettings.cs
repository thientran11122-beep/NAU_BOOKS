
namespace NAU_BOOKS.Web.Settings
{
    public class EmailSettings
    {
        public string SenderEmail { get; set; } = string.Empty;

        public string AppPassword { get; set; } = string.Empty;

        public string SmtpHost { get; set; } = "smtp.gmail.com";

        public int SmtpPort { get; set; } = 587;

        public string SenderName { get; set; } = "NAU BOOKS";
    }
}

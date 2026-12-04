
using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Options;
using NAU_BOOKS.Web.Settings;

namespace NAU_BOOKS.Web.Services
{
    public class EmailService
    {
        private readonly EmailSettings _settings;
        private readonly ILogger<EmailService> _logger;

        public EmailService(
            IOptions<EmailSettings> settings,
            ILogger<EmailService> logger)
        {
            _settings = settings.Value;
            _logger = logger;
        }

        public async Task SendPasswordResetEmailAsync(
            string recipientEmail,
            string resetUrl)
        {
            if (string.IsNullOrWhiteSpace(_settings.SenderEmail) ||
                string.IsNullOrWhiteSpace(_settings.AppPassword))
            {
                throw new InvalidOperationException(
                    "Chưa cấu hình Gmail SMTP trong User Secrets."
                );
            }

            using var message = new MailMessage();

            message.From = new MailAddress(
                _settings.SenderEmail,
                _settings.SenderName
            );

            message.To.Add(recipientEmail);
            message.Subject = "Đặt lại mật khẩu - NAU BOOKS";
            message.IsBodyHtml = true;

            string safeUrl = WebUtility.HtmlEncode(resetUrl);

            message.Body = $"""
                <!DOCTYPE html>
                <html lang="vi">
                <head>
                    <meta charset="UTF-8">
                </head>
                <body style="margin:0;padding:25px;background:#f5f5f5;font-family:Arial,sans-serif;">
                    <div style="max-width:560px;margin:auto;background:#ffffff;border-radius:12px;padding:30px;">
                        <h2 style="color:#c8102e;text-align:center;">NAU BOOKS</h2>

                        <h3 style="color:#333;">Yêu cầu đặt lại mật khẩu</h3>

                        <p style="color:#555;line-height:1.7;">
                            Chúng tôi nhận được yêu cầu đặt lại mật khẩu
                            cho tài khoản NAU BOOKS của bạn.
                        </p>

                        <p style="text-align:center;margin:30px 0;">
                            <a href="{safeUrl}"
                               style="display:inline-block;background:#c8102e;color:#ffffff;text-decoration:none;padding:14px 25px;border-radius:7px;font-weight:bold;">
                                Đặt lại mật khẩu
                            </a>
                        </p>

                        <p style="color:#777;font-size:13px;line-height:1.7;">
                            Liên kết này chỉ có hiệu lực trong 30 phút
                            và chỉ được sử dụng một lần.
                        </p>

                        <p style="color:#777;font-size:13px;">
                            Nếu bạn không yêu cầu đặt lại mật khẩu,
                            hãy bỏ qua email này.
                        </p>

                        <hr style="border:none;border-top:1px solid #eee;margin:25px 0;">

                        <p style="text-align:center;color:#999;font-size:12px;">
                            © NAU BOOKS - Tri thức lan tỏa, kết nối tương lai.
                        </p>
                    </div>
                </body>
                </html>
                """;

            using var smtp = new SmtpClient(
                _settings.SmtpHost,
                _settings.SmtpPort
            )
            {
                EnableSsl = true,
                UseDefaultCredentials = false,
                Credentials = new NetworkCredential(
                    _settings.SenderEmail,
                    _settings.AppPassword
                ),
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = 20000
            };

            try
            {
                await smtp.SendMailAsync(message);

                _logger.LogInformation(
                    "Đã gửi email khôi phục mật khẩu đến {Email}.",
                    recipientEmail
                );
            }
            catch (SmtpException ex)
            {
                _logger.LogError(
                    ex,
                    "Không thể gửi email khôi phục mật khẩu."
                );

                throw new InvalidOperationException(
                    "Không thể gửi email. Hãy kiểm tra cấu hình Gmail SMTP.",
                    ex
                );
            }
        }
    }
}

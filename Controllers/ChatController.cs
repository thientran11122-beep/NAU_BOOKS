using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Controllers
{
    [ApiController]
    [Route("api/chat")]
    public class ChatController : ControllerBase
    {
        private readonly ChatService _chatService;

        public ChatController(ChatService chatService)
        {
            _chatService = chatService;
        }

        public class CreateChatRequest
        {
            [Required]
            [StringLength(100, MinimumLength = 1)]
            public string? Name { get; set; }

            [EmailAddress]
            [StringLength(254)]
            public string? Email { get; set; }

            [Phone]
            [StringLength(20)]
            public string? Phone { get; set; }
        }

        [HttpPost("create")]
        public async Task<IActionResult> Create(
            [FromBody] CreateChatRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Name))
            {
                ModelState.AddModelError(
                    nameof(request.Name),
                    "Vui lòng nhập tên hợp lệ."
                );
                return ValidationProblem(ModelState);
            }

            var visitorToken = GetOrCreateVisitorToken();
            var conversation = await _chatService.CreateConversationAsync(
                ChatService.HashVisitorToken(visitorToken),
                request.Name.Trim(),
                request.Email?.Trim() ?? string.Empty,
                request.Phone?.Trim() ?? string.Empty
            );

            Response.Headers.CacheControl = "no-store";

            return Ok(new
            {
                conversationId = conversation.Id,
                customerName = conversation.CustomerName
            });
        }

        [HttpGet("{id}/messages")]
        public async Task<IActionResult> Messages(string id)
        {
            var visitorToken = GetVisitorToken();

            if (visitorToken == null)
                return NotFound();

            var conversation = await _chatService.GetVisitorConversationAsync(
                id,
                ChatService.HashVisitorToken(visitorToken)
            );

            if (conversation == null)
                return NotFound();

            Response.Headers.CacheControl = "no-store";
            var messages = await _chatService.GetMessagesAsync(id);

            return Ok(messages);
        }

        private string GetOrCreateVisitorToken()
        {
            var existingToken = GetVisitorToken();

            if (existingToken != null)
                return existingToken;

            var token = Convert.ToHexString(
                RandomNumberGenerator.GetBytes(32)
            );

            Response.Cookies.Append(
                ChatService.VisitorCookieName,
                token,
                new CookieOptions
                {
                    HttpOnly = true,
                    Secure = Request.IsHttps,
                    SameSite = SameSiteMode.Strict,
                    IsEssential = true,
                    Path = "/",
                    MaxAge = TimeSpan.FromDays(90)
                }
            );

            return token;
        }

        private string? GetVisitorToken()
        {
            if (Request.Cookies.TryGetValue(
                    ChatService.VisitorCookieName,
                    out var token) &&
                ChatService.IsValidVisitorToken(token))
            {
                return token;
            }

            return null;
        }
    }
}

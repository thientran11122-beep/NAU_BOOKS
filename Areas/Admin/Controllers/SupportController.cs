using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using NAU_BOOKS.Web.Areas.Admin.Models;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Admin")]
    public class SupportController : Controller
    {
        private readonly ChatService _chatService;

        public SupportController(ChatService chatService)
        {
            _chatService = chatService;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var conversations = await _chatService.GetAdminConversationsAsync();
            var model = conversations
                .Select(conversation => new SupportConversationViewModel
                {
                    Id = conversation.Id!,
                    CustomerName = conversation.CustomerName,
                    Email = conversation.Email,
                    Phone = conversation.Phone,
                    LastMessage = conversation.LastMessage,
                    LastMessageAt = conversation.LastMessageAt,
                    Status = conversation.Status,
                    UnreadByAdmin = conversation.UnreadByAdmin
                })
                .ToList();

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> Messages(string id)
        {
            var conversation = await _chatService.GetConversationAsync(id);

            if (conversation == null)
                return NotFound();

            Response.Headers.CacheControl = "no-store";
            var messages = await _chatService.GetAllMessagesAsync(id);

            return Ok(new
            {
                conversation = new
                {
                    id = conversation.Id,
                    customerName = conversation.CustomerName,
                    email = conversation.Email,
                    phone = conversation.Phone,
                    status = conversation.Status
                },
                messages = messages.Select(message => new
                {
                    id = message.Id,
                    senderId = message.SenderId,
                    senderName = message.SenderName,
                    senderType = message.SenderType,
                    content = message.Content,
                    sentAt = message.SentAt,
                    isRead = message.IsRead
                })
            });
        }
    }
}

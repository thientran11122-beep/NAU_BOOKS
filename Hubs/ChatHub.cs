using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using NAU_BOOKS.Web.Models;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.Hubs
{
    public class ChatHub : Hub
    {
        private const string AdminSupportGroup = "AdminSupport";

        private readonly ChatService _chatService;

        public ChatHub(ChatService chatService)
        {
            _chatService = chatService;
        }

        public async Task JoinVisitorConversation(string conversationId)
        {
            var conversation = await _chatService.GetVisitorConversationAsync(
                conversationId,
                GetVisitorTokenHash()
            );

            if (conversation == null)
                throw new HubException("Không có quyền truy cập hội thoại.");

            await Groups.AddToGroupAsync(
                Context.ConnectionId,
                conversationId);
        }

        [Authorize(Roles = "Admin")]
        public async Task JoinAdminSupport()
        {
            EnsureAdmin();

            await Groups.AddToGroupAsync(
                Context.ConnectionId,
                AdminSupportGroup);
        }

        [Authorize(Roles = "Admin")]
        public async Task JoinAdminConversation(string conversationId)
        {
            EnsureAdmin();

            var conversation = await _chatService
                .GetConversationAsync(conversationId);

            if (conversation == null)
                throw new HubException("Không tìm thấy hội thoại.");

            conversation = await _chatService
                .MarkAdminMessagesReadAsync(conversationId);

            if (conversation == null)
                throw new HubException("Không tìm thấy hội thoại.");

            await Groups.AddToGroupAsync(
                Context.ConnectionId,
                conversationId);

            await Clients.Group(AdminSupportGroup).SendAsync(
                "ConversationUpdated",
                ToSupportSummary(conversation)
            );
        }

        [Authorize(Roles = "Admin")]
        public async Task UpdateConversationStatus(
            string conversationId,
            string status)
        {
            EnsureAdmin();

            if (status is not ("Open" or "Closed"))
                throw new HubException("Trạng thái hội thoại không hợp lệ.");

            var conversation = await _chatService
                .UpdateConversationStatusAsync(conversationId, status);

            if (conversation == null)
                throw new HubException("Không tìm thấy hội thoại.");

            await Clients.Group(AdminSupportGroup).SendAsync(
                "ConversationUpdated",
                ToSupportSummary(conversation)
            );

            await Clients.Group(conversationId).SendAsync(
                "ConversationStatusUpdated",
                conversation.Status
            );
        }

        public async Task SendVisitorMessage(
            string conversationId,
            string content)
        {
            if (string.IsNullOrWhiteSpace(content) || content.Length > 2000)
                throw new HubException("Nội dung tin nhắn không hợp lệ.");

            var message = await _chatService.AddVisitorMessageAsync(
                conversationId,
                GetVisitorTokenHash(),
                content
            );

            await Clients.Group(conversationId)
                .SendAsync("ReceiveMessage", message);

            var conversation = await _chatService
                .GetConversationAsync(conversationId);

            if (conversation == null)
                throw new HubException("Không tìm thấy hội thoại.");

            await Clients.Group(AdminSupportGroup).SendAsync(
                "ConversationUpdated",
                ToSupportSummary(conversation)
            );
        }

        [Authorize(Roles = "Admin")]
        public async Task SendAdminMessage(
            string conversationId,
            string content)
        {
            var user = Context.User;

            if (user?.IsInRole("Admin") != true)
                throw new HubException("Bạn không có quyền gửi tin nhắn.");

            if (string.IsNullOrWhiteSpace(content) || content.Length > 2000)
                throw new HubException("Nội dung tin nhắn không hợp lệ.");

            var adminId = user.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            if (string.IsNullOrWhiteSpace(adminId))
                throw new HubException("Không xác định được tài khoản quản trị.");

            var adminName = user.Identity?.Name ?? "NAU BOOKS Support";
            var message = await _chatService.AddAdminMessageAsync(
                conversationId,
                adminId,
                adminName,
                content
            );

            await Clients.Group(conversationId)
                .SendAsync("ReceiveMessage", message);

            var conversation = await _chatService
                .GetConversationAsync(conversationId);

            if (conversation == null)
                throw new HubException("Không tìm thấy hội thoại.");

            await Clients.Group(AdminSupportGroup).SendAsync(
                "ConversationUpdated",
                ToSupportSummary(conversation)
            );
        }

        private void EnsureAdmin()
        {
            if (Context.User?.IsInRole("Admin") != true)
                throw new HubException("Bạn không có quyền quản trị.");
        }

        private static object ToSupportSummary(Conversation conversation)
        {
            return new
            {
                id = conversation.Id,
                customerName = conversation.CustomerName,
                email = conversation.Email,
                phone = conversation.Phone,
                lastMessage = conversation.LastMessage,
                lastMessageAt = conversation.LastMessageAt,
                status = conversation.Status,
                unreadByAdmin = conversation.UnreadByAdmin
            };
        }

        private string GetVisitorTokenHash()
        {
            var token = Context.GetHttpContext()?
                .Request.Cookies[ChatService.VisitorCookieName];

            if (!ChatService.IsValidVisitorToken(token))
                throw new HubException("Không có quyền truy cập hội thoại.");

            return ChatService.HashVisitorToken(token!);
        }
    }
}

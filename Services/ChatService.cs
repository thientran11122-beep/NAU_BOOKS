using System.Security.Cryptography;
using System.Text;
using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services
{
    public class ChatService
    {
        public const string VisitorCookieName = "NAU_BOOKS.ChatVisitor";

        private readonly IMongoCollection<Conversation> _conversations;
        private readonly IMongoCollection<ChatMessage> _messages;

        public ChatService(MongoDbService mongoDbService)
        {
            _conversations = mongoDbService.Database
                .GetCollection<Conversation>("chat_conversations");

            _messages = mongoDbService.Database
                .GetCollection<ChatMessage>("chat_messages");
        }

        public static bool IsValidVisitorToken(string? token)
        {
            return token is { Length: 64 } &&
                   token.All(Uri.IsHexDigit);
        }

        public static string HashVisitorToken(string token)
        {
            if (!IsValidVisitorToken(token))
                throw new ArgumentException("Visitor token không hợp lệ.", nameof(token));

            return Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(token))
            );
        }

        public async Task<Conversation> CreateConversationAsync(
            string visitorTokenHash,
            string name,
            string email,
            string phone)
        {
            if (!IsValidVisitorToken(visitorTokenHash))
                throw new ArgumentException("Visitor token hash không hợp lệ.", nameof(visitorTokenHash));

            name = name.Trim();
            email = email.Trim();
            phone = phone.Trim();

            if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
                throw new ArgumentException("Tên khách hàng không hợp lệ.", nameof(name));
            if (email.Length > 254 || phone.Length > 20)
                throw new ArgumentException("Thông tin liên hệ vượt quá độ dài cho phép.");

            var existing = await _conversations
                .Find(x => x.VisitorTokenHash == visitorTokenHash &&
                           x.Status == "Open")
                .FirstOrDefaultAsync();

            if (existing != null)
            {
                existing.CustomerName = name;
                existing.Email = email;
                existing.Phone = phone;
                existing.UpdatedAt = DateTime.UtcNow;

                await _conversations.ReplaceOneAsync(
                    x => x.Id == existing.Id,
                    existing);

                return existing;
            }

            var conversation = new Conversation
            {
                VisitorTokenHash = visitorTokenHash,
                CustomerName = name,
                Email = email,
                Phone = phone,
                Status = "Open",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            await _conversations.InsertOneAsync(conversation);

            return conversation;
        }

        public async Task<Conversation?> GetConversationAsync(string id)
        {
            if (!ObjectId.TryParse(id, out _))
                return null;

            return await _conversations
                .Find(x => x.Id == id)
                .FirstOrDefaultAsync();
        }

        public async Task<List<Conversation>> GetAdminConversationsAsync()
        {
            return await _conversations
                .Find(Builders<Conversation>.Filter.Empty)
                .SortByDescending(x => x.LastMessageAt)
                .ToListAsync();
        }

        public async Task<Conversation?> GetVisitorConversationAsync(
            string id,
            string visitorTokenHash)
        {
            if (!ObjectId.TryParse(id, out _) ||
                !IsValidVisitorToken(visitorTokenHash))
            {
                return null;
            }

            return await _conversations
                .Find(x => x.Id == id &&
                           x.VisitorTokenHash == visitorTokenHash)
                .FirstOrDefaultAsync();
        }

        public async Task<List<ChatMessage>> GetMessagesAsync(
            string conversationId)
        {
            if (!ObjectId.TryParse(conversationId, out _))
                return new List<ChatMessage>();

            return await _messages
                .Find(x => x.ConversationId == conversationId)
                .SortBy(x => x.SentAt)
                .Limit(300)
                .ToListAsync();
        }

        public async Task<List<ChatMessage>> GetAllMessagesAsync(
            string conversationId)
        {
            if (!ObjectId.TryParse(conversationId, out _))
                return new List<ChatMessage>();

            return await _messages
                .Find(x => x.ConversationId == conversationId)
                .SortBy(x => x.SentAt)
                .ToListAsync();
        }

        public async Task<Conversation?> MarkAdminMessagesReadAsync(
            string conversationId)
        {
            if (!ObjectId.TryParse(conversationId, out _))
                return null;

            var conversation = await GetConversationAsync(conversationId);

            if (conversation == null)
                return null;

            await _messages.UpdateManyAsync(
                x => x.ConversationId == conversationId &&
                     x.SenderType == "Customer" &&
                     !x.IsRead,
                Builders<ChatMessage>.Update.Set(x => x.IsRead, true)
            );

            return await _conversations.FindOneAndUpdateAsync(
                x => x.Id == conversationId,
                Builders<Conversation>.Update
                    .Set(x => x.UnreadByAdmin, 0)
                    .Set(x => x.UpdatedAt, DateTime.UtcNow),
                new FindOneAndUpdateOptions<Conversation>
                {
                    ReturnDocument = ReturnDocument.After
                }
            );
        }

        public async Task<Conversation?> UpdateConversationStatusAsync(
            string conversationId,
            string status)
        {
            if (status is not ("Open" or "Closed"))
                throw new ArgumentException(
                    "Trạng thái hội thoại không hợp lệ.",
                    nameof(status)
                );

            if (!ObjectId.TryParse(conversationId, out _))
                return null;

            return await _conversations.FindOneAndUpdateAsync(
                x => x.Id == conversationId,
                Builders<Conversation>.Update
                    .Set(x => x.Status, status)
                    .Set(x => x.UpdatedAt, DateTime.UtcNow),
                new FindOneAndUpdateOptions<Conversation>
                {
                    ReturnDocument = ReturnDocument.After
                }
            );
        }

        public async Task<ChatMessage> AddVisitorMessageAsync(
            string conversationId,
            string visitorTokenHash,
            string content)
        {
            ValidateMessageContent(content);

            var conversation = await GetVisitorConversationAsync(
                conversationId,
                visitorTokenHash
            );

            if (conversation == null)
                throw new UnauthorizedAccessException(
                    "Không có quyền gửi tin nhắn trong hội thoại này."
                );

            return await AddMessageAsync(
                conversation,
                conversation.Id!,
                conversation.CustomerName,
                "Customer",
                content
            );
        }

        public async Task<ChatMessage> AddAdminMessageAsync(
            string conversationId,
            string senderId,
            string senderName,
            string content)
        {
            ValidateMessageContent(content);

            if (string.IsNullOrWhiteSpace(senderId) ||
                senderId.Length > 100 ||
                string.IsNullOrWhiteSpace(senderName) ||
                senderName.Length > 100)
            {
                throw new ArgumentException("Thông tin quản trị viên không hợp lệ.");
            }

            var conversation = await GetConversationAsync(conversationId);

            if (conversation == null)
                throw new InvalidOperationException("Không tìm thấy cuộc hội thoại.");

            return await AddMessageAsync(
                conversation,
                senderId,
                senderName,
                "Admin",
                content
            );
        }

        private async Task<ChatMessage> AddMessageAsync(
            Conversation conversation,
            string senderId,
            string senderName,
            string senderType,
            string content)
        {
            var message = new ChatMessage
            {
                ConversationId = conversation.Id!,
                SenderId = senderId,
                SenderName = senderName,
                SenderType = senderType,
                Content = content.Trim(),
                SentAt = DateTime.UtcNow
            };

            await _messages.InsertOneAsync(message);

            var update = Builders<Conversation>.Update
                .Set(x => x.LastMessage, message.Content)
                .Set(x => x.LastMessageAt, message.SentAt)
                .Set(x => x.UpdatedAt, DateTime.UtcNow);

            update = senderType == "Customer"
                ? update.Inc(x => x.UnreadByAdmin, 1)
                : update.Inc(x => x.UnreadByCustomer, 1);

            var result = await _conversations.UpdateOneAsync(
                x => x.Id == conversation.Id,
                update
            );

            if (result.MatchedCount == 0)
                throw new InvalidOperationException(
                    "Không tìm thấy hội thoại để cập nhật tin nhắn."
                );

            return message;
        }

        private static void ValidateMessageContent(string content)
        {
            if (string.IsNullOrWhiteSpace(content) || content.Length > 2000)
                throw new ArgumentException("Nội dung tin nhắn không hợp lệ.", nameof(content));
        }
    }
}

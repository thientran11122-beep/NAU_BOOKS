using MongoDB.Driver;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services;

public sealed class ContactMessageService
{
    private readonly IMongoCollection<ContactMessage> _messages;

    public ContactMessageService(MongoDbService mongoDbService)
    {
        _messages = mongoDbService.Database
            .GetCollection<ContactMessage>("contact_messages");
    }

    public Task CreateAsync(
        ContactMessage message,
        CancellationToken cancellationToken = default)
    {
        return _messages.InsertOneAsync(
            message,
            cancellationToken: cancellationToken);
    }
}

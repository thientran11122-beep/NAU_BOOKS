
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;
using NAU_BOOKS.Web.Settings;

namespace NAU_BOOKS.Web.Services
{
    public class MongoDbService
    {
        private readonly IMongoDatabase _database;
        private readonly ILogger<MongoDbService> _logger;

        public MongoDbService(
            IOptions<MongoDbSettings> settings,
            ILogger<MongoDbService> logger)
        {
            _logger = logger;
            var config = settings.Value;

            var client = new MongoClient(
                config.ConnectionString
            );

            _database = client.GetDatabase(
                config.DatabaseName
            );
        }

        public IMongoDatabase Database => _database;

        public async Task<bool> CheckConnectionAsync()
        {
            try
            {
                await _database.RunCommandAsync<BsonDocument>(
                    new BsonDocument("ping", 1)
                );

                // A ping can succeed even when the configured database name
                // conflicts by case with an existing database. Listing names
                // also verifies that the selected database namespace is usable.
                using var collections = await _database.ListCollectionNamesAsync();
                await collections.MoveNextAsync();

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "MongoDB ping failed.");
                return false;
            }
        }
    }
}

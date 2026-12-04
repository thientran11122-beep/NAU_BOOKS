using Microsoft.Extensions.Caching.Memory;
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;

namespace NAU_BOOKS.Web.Services
{
    public sealed class SiteSettingsService
    {
        private const string CacheKey = "site-settings:current";

        private readonly IMongoCollection<SiteSettings> _settings;
        private readonly IMemoryCache _cache;

        public SiteSettingsService(
            MongoDbService mongoDbService,
            IMemoryCache cache)
        {
            _settings = mongoDbService.Database
                .GetCollection<SiteSettings>("site_settings");
            _cache = cache;
        }

        public async Task<SiteSettings?> GetAsync(
            CancellationToken cancellationToken = default)
        {
            if (_cache.TryGetValue(
                    CacheKey,
                    out SiteSettings? cachedSettings))
            {
                return cachedSettings;
            }

            var settings = await _settings
                .Find(x => x.Id == SiteSettings.DocumentId)
                .FirstOrDefaultAsync(cancellationToken);

            _cache.Set(
                CacheKey,
                settings,
                TimeSpan.FromMinutes(1)
            );

            return settings;
        }

        public async Task<SiteSettings?> GetFromDatabaseAsync(
            CancellationToken cancellationToken = default)
        {
            return await _settings
                .Find(x => x.Id == SiteSettings.DocumentId)
                .FirstOrDefaultAsync(cancellationToken);
        }

        public void RefreshCache(SiteSettings settings)
        {
            _cache.Set(
                CacheKey,
                settings,
                TimeSpan.FromMinutes(1)
            );
        }

        public async Task SaveAsync(
            SiteSettings settings,
            CancellationToken cancellationToken = default)
        {
            settings.Id = SiteSettings.DocumentId;
            settings.UpdatedAt = DateTime.UtcNow;

            await _settings.ReplaceOneAsync(
                x => x.Id == SiteSettings.DocumentId,
                settings,
                new ReplaceOptions { IsUpsert = true },
                cancellationToken
            );

            RefreshCache(settings);
        }
    }
}

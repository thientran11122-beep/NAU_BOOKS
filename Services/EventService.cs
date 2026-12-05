
using MongoDB.Driver;
using NAU_BOOKS.Web.Models;
using MongoDB.Bson;
using System;

namespace NAU_BOOKS.Web.Services
{
    public class EventService
    {
        private readonly IMongoCollection<Event> _events;
        private static readonly StringComparer SlugComparer =
            StringComparer.OrdinalIgnoreCase;

        public EventService(MongoDbService mongoDbService)
        {
            _events = mongoDbService.Database
                .GetCollection<Event>("events");
        }

        public async Task<List<Event>> GetAllAsync()
        {
            return await _events
                .Find(_ => true)
                .SortBy(e => e.SortOrder)
                .ThenByDescending(e => e.CreatedAt)
                .ToListAsync();
        }

        public async Task<List<Event>> GetActiveAsync()
        {
            var now = DateTime.UtcNow;

            return await _events
                .Find(e => e.IsActive && e.EndDate >= now)
                .SortBy(e => e.SortOrder)
                .ThenBy(e => e.StartDate)
                .ToListAsync();
        }

        public async Task<Event?> GetActivePopupAsync(
            CancellationToken cancellationToken = default)
        {
            var now = DateTime.UtcNow;
            return await _events
                .Find(item =>
                    item.IsActive &&
                    item.PopupEnabled &&
                    item.Slug != null &&
                    item.Slug != string.Empty &&
                    item.ImageUrl != null &&
                    item.ImageUrl != string.Empty &&
                    item.StartDate <= now &&
                    item.EndDate >= now)
                .SortBy(item => item.SortOrder)
                .ThenByDescending(item => item.UpdatedAt)
                .FirstOrDefaultAsync(cancellationToken);
        }

        public async Task<Event?> GetByIdAsync(string id)
        {
            if (!ObjectId.TryParse(id, out _))
                return null;

            return await _events
                .Find(e => e.Id == id)
                .FirstOrDefaultAsync();
        }

        public async Task<Event?> GetChristmasAsync()
        {
            var events = await _events
                .Find(e => e.IsActive)
                .SortBy(e => e.SortOrder)
                .ThenByDescending(e => e.CreatedAt)
                .ToListAsync();

            return events.FirstOrDefault(IsChristmasEvent);
        }

        public async Task<Event?> GetBySlugAsync(
            string slug,
            bool includeInactive = false)
        {
            if (string.IsNullOrWhiteSpace(slug))
                return null;

            var filter = includeInactive
                ? FilterDefinition<Event>.Empty
                : Builders<Event>.Filter.Eq(item => item.IsActive, true);
            var events = await _events
                .Find(filter)
                .SortBy(item => item.SortOrder)
                .ThenByDescending(item => item.CreatedAt)
                .ToListAsync();

            var match = events.FirstOrDefault(item =>
                SlugComparer.Equals(item.Slug?.Trim(), slug.Trim()));
            if (match != null)
                return match;

            return slug.Equals("christmas", StringComparison.OrdinalIgnoreCase)
                ? events.FirstOrDefault(IsChristmasEvent)
                : null;
        }

        private static bool IsChristmasEvent(Event item) =>
            SlugComparer.Equals(item.Slug?.Trim(), "christmas") ||
            item.Title?.Contains("Giáng Sinh", StringComparison.OrdinalIgnoreCase) == true ||
            item.Title?.Contains("Christmas", StringComparison.OrdinalIgnoreCase) == true;

        public async Task CreateAsync(Event newEvent)
        {
            newEvent.Id = null;
            newEvent.CreatedAt = DateTime.UtcNow;
            newEvent.UpdatedAt = DateTime.UtcNow;

            await _events.InsertOneAsync(newEvent);
        }

        public async Task<bool> UpdateAsync(Event updatedEvent)
        {
            if (!ObjectId.TryParse(updatedEvent.Id, out _))
                return false;

            updatedEvent.UpdatedAt = DateTime.UtcNow;

            var result = await _events.ReplaceOneAsync(
                e => e.Id == updatedEvent.Id,
                updatedEvent
            );
            return result.MatchedCount > 0;
        }

        public async Task<bool> DeleteAsync(string id)
        {
            if (!ObjectId.TryParse(id, out _))
                return false;

            var result = await _events.DeleteOneAsync(e => e.Id == id);
            return result.DeletedCount > 0;
        }

        public async Task<bool> ToggleStatusAsync(string id)
        {
            var existingEvent = await GetByIdAsync(id);

            if (existingEvent == null)
                return false;

            existingEvent.IsActive = !existingEvent.IsActive;
            existingEvent.UpdatedAt = DateTime.UtcNow;

            return await UpdateAsync(existingEvent);
        }

        public async Task<bool> TogglePopupAsync(string id)
        {
            var existingEvent = await GetByIdAsync(id);
            if (existingEvent == null)
                return false;

            existingEvent.PopupEnabled = !existingEvent.PopupEnabled;
            existingEvent.UpdatedAt = DateTime.UtcNow;

            return await UpdateAsync(existingEvent);
        }
    }
}

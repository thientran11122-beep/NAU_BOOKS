using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;
using NAU_BOOKS.Web.Services;

namespace NAU_BOOKS.Web.ViewComponents;

public sealed class EventPromotionPopupViewComponent : ViewComponent
{
    private readonly EventService _eventService;
    private readonly ILogger<EventPromotionPopupViewComponent> _logger;

    public EventPromotionPopupViewComponent(
        EventService eventService,
        ILogger<EventPromotionPopupViewComponent> logger)
    {
        _eventService = eventService;
        _logger = logger;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        try
        {
            var eventItem = await _eventService.GetActivePopupAsync(
                HttpContext.RequestAborted);
            if (eventItem == null ||
                string.IsNullOrWhiteSpace(eventItem.Slug) ||
                string.IsNullOrWhiteSpace(eventItem.ImageUrl))
            {
                return Content(string.Empty);
            }

            return View(eventItem);
        }
        catch (MongoException ex)
        {
            _logger.LogError(ex, "Unable to load the active event popup.");
            return Content(string.Empty);
        }
    }
}

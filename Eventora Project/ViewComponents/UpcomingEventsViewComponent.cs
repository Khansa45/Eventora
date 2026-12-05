using Eventora_Project.Repositories.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Eventora_Project.ViewComponents
{
    public class UpcomingEventsViewComponent : ViewComponent
    {
        private readonly IEventRepository _events;

        public UpcomingEventsViewComponent(IEventRepository events)
        {
            _events = events;
        }

        public async Task<IViewComponentResult> InvokeAsync(int count = 3)
        {
            var maxCount = count < 1 ? 3 : count;
            var now = DateTime.Now;
            var approvedEvents = await _events.GetApprovedAsync(null, 0);

            var upcomingEvents = approvedEvents
                .Where(e => e.EventDate > now)
                .OrderBy(e => e.EventDate)
                .Take(maxCount)
                .ToList();

            return View(upcomingEvents);
        }
    }
}

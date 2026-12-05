using Eventora_Project.Caching;
using Microsoft.AspNetCore.Mvc;

namespace Eventora_Project.ViewComponents
{
    public class EventCategoriesViewComponent : ViewComponent
    {
        private readonly CategoryCache _categories;

        public EventCategoriesViewComponent(CategoryCache categories)
        {
            _categories = categories;
        }

        public async Task<IViewComponentResult> InvokeAsync()
        {
            var categories = await _categories.GetOrderedAsync();
            return View(categories);
        }
    }
}

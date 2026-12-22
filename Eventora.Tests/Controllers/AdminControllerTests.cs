using Eventora_Project.Authorization;
using Eventora_Project.Caching;
using Eventora_Project.Controllers;
using Eventora_Project.Models;
using Eventora_Project.Repositories.Interfaces;
using Eventora_Project.Repositories.Results;
using Eventora_Project.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;

namespace Eventora.Tests.Controllers;

public class AdminControllerTests
{
    [Fact]
    public async Task ApproveEvent_WhenPending_UpdatesStatusSendsNotificationAndSetsSuccess()
    {
        var repo = new Mock<IEventRepository>();
        repo.Setup(r => r.UpdateStatusAsync(10, "Pending", "Approved"))
            .ReturnsAsync(new EventStatusUpdateResult(EventStatusUpdateResultKind.Updated, "Tech Talk", "head-1"));
        var notifier = new Mock<IEventStatusNotificationSender>();
        var controller = CreateController(repo.Object, notifier.Object);

        var result = await controller.ApproveEvent(10);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminController.Dashboard), redirect.ActionName);
        repo.Verify(r => r.UpdateStatusAsync(10, "Pending", "Approved"), Times.Once);
        notifier.Verify(n => n.SendStatusChangedAsync("head-1", "Tech Talk", "Approved", It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("'Tech Talk' approved!", controller.TempData["Success"]);
    }

    [Fact]
    public async Task ApproveEvent_WhenEventNotFound_SetsErrorAndDoesNotNotify()
    {
        var repo = new Mock<IEventRepository>();
        repo.Setup(r => r.UpdateStatusAsync(99, "Pending", "Approved"))
            .ReturnsAsync(new EventStatusUpdateResult(EventStatusUpdateResultKind.NotFound, null));
        var notifier = new Mock<IEventStatusNotificationSender>();
        var controller = CreateController(repo.Object, notifier.Object);

        await controller.ApproveEvent(99);

        Assert.Equal("Event not found.", controller.TempData["Error"]);
        notifier.Verify(n => n.SendStatusChangedAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ApproveEvent_WhenEventNoLongerPending_SetsConflictErrorAndDoesNotNotify()
    {
        var repo = new Mock<IEventRepository>();
        repo.Setup(r => r.UpdateStatusAsync(10, "Pending", "Approved"))
            .ReturnsAsync(new EventStatusUpdateResult(EventStatusUpdateResultKind.Conflict, "Tech Talk"));
        var notifier = new Mock<IEventStatusNotificationSender>();
        var controller = CreateController(repo.Object, notifier.Object);

        await controller.ApproveEvent(10);

        Assert.Equal("'Tech Talk' is no longer pending.", controller.TempData["Error"]);
        notifier.Verify(n => n.SendStatusChangedAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task RejectEvent_WhenPending_UpdatesStatusSendsNotificationAndSetsSuccess()
    {
        var repo = new Mock<IEventRepository>();
        repo.Setup(r => r.UpdateStatusAsync(10, "Pending", "Rejected"))
            .ReturnsAsync(new EventStatusUpdateResult(EventStatusUpdateResultKind.Updated, "Tech Talk", "head-1"));
        var notifier = new Mock<IEventStatusNotificationSender>();
        var controller = CreateController(repo.Object, notifier.Object);

        var result = await controller.RejectEvent(10);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminController.Dashboard), redirect.ActionName);
        repo.Verify(r => r.UpdateStatusAsync(10, "Pending", "Rejected"), Times.Once);
        notifier.Verify(n => n.SendStatusChangedAsync("head-1", "Tech Talk", "Rejected", It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("'Tech Talk' rejected.", controller.TempData["Success"]);
    }

    [Fact]
    public async Task RejectEvent_WhenEventNoLongerPending_SetsConflictErrorAndDoesNotNotify()
    {
        var repo = new Mock<IEventRepository>();
        repo.Setup(r => r.UpdateStatusAsync(10, "Pending", "Rejected"))
            .ReturnsAsync(new EventStatusUpdateResult(EventStatusUpdateResultKind.Conflict, "Tech Talk"));
        var notifier = new Mock<IEventStatusNotificationSender>();
        var controller = CreateController(repo.Object, notifier.Object);

        await controller.RejectEvent(10);

        Assert.Equal("'Tech Talk' is no longer pending.", controller.TempData["Error"]);
        notifier.Verify(n => n.SendStatusChangedAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ApproveAndReject_OnlyUsePendingAsExpectedStatus()
    {
        var repo = new Mock<IEventRepository>();
        repo.Setup(r => r.UpdateStatusAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new EventStatusUpdateResult(EventStatusUpdateResultKind.NotFound, null));
        var notifier = new Mock<IEventStatusNotificationSender>();
        var controller = CreateController(repo.Object, notifier.Object);

        await controller.ApproveEvent(1);
        await controller.RejectEvent(2);

        repo.Verify(r => r.UpdateStatusAsync(1, "Pending", "Approved"), Times.Once);
        repo.Verify(r => r.UpdateStatusAsync(2, "Pending", "Rejected"), Times.Once);
        repo.Verify(r => r.UpdateStatusAsync(It.IsAny<int>(), It.Is<string>(s => s != "Pending"), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void CategoryManagementActions_RequirePostAntiforgeryAndManageCategoriesPolicy()
    {
        var controllerType = typeof(AdminController);
        var classAuthorize = controllerType
            .GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .ToList();

        Assert.Contains(classAuthorize, a => a.Roles == "Admin");

        var actionNames = new[]
        {
            nameof(AdminController.CreateCategory),
            nameof(AdminController.EditCategory),
            nameof(AdminController.DeleteCategory)
        };

        foreach (var actionName in actionNames)
        {
            var method = controllerType.GetMethod(actionName);
            Assert.NotNull(method);

            Assert.NotEmpty(method!.GetCustomAttributes(typeof(HttpPostAttribute), true).Cast<HttpPostAttribute>());
            Assert.NotEmpty(method.GetCustomAttributes(typeof(ValidateAntiForgeryTokenAttribute), true).Cast<ValidateAntiForgeryTokenAttribute>());

            var methodAuthorize = method
                .GetCustomAttributes(typeof(AuthorizeAttribute), true)
                .Cast<AuthorizeAttribute>()
                .SingleOrDefault(a => !string.IsNullOrEmpty(a.Policy));

            Assert.NotNull(methodAuthorize);
            Assert.Equal(AuthorizationPolicies.CanManageCategories, methodAuthorize!.Policy);
        }
    }

    [Fact]
    public void DeleteEvent_RequiresAdminRoleAndCanDeleteEventsPolicy()
    {
        var controllerType = typeof(AdminController);
        var classAuthorize = controllerType
            .GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .ToList();
        var method = controllerType.GetMethod(nameof(AdminController.DeleteEvent));
        Assert.NotNull(method);

        var methodAuthorize = method!
            .GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .ToList();

        Assert.Contains(classAuthorize, a => a.Roles == "Admin");
        Assert.Contains(methodAuthorize, a => a.Policy == AuthorizationPolicies.CanDeleteEvents);
        Assert.DoesNotContain(methodAuthorize, a => !string.IsNullOrEmpty(a.Roles));
    }

    [Fact]
    public void RegistrationOverview_RequiresGetAdminRoleAndCanViewRegistrationsPolicy()
    {
        var controllerType = typeof(AdminController);
        var classAuthorize = controllerType
            .GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .ToList();
        var method = controllerType.GetMethod(nameof(AdminController.RegistrationOverview));
        Assert.NotNull(method);

        var methodAuthorize = method!
            .GetCustomAttributes(typeof(AuthorizeAttribute), true)
            .Cast<AuthorizeAttribute>()
            .ToList();

        Assert.Contains(classAuthorize, a => a.Roles == "Admin");
        Assert.NotEmpty(method.GetCustomAttributes(typeof(HttpGetAttribute), true).Cast<HttpGetAttribute>());
        Assert.Empty(method.GetCustomAttributes(typeof(HttpPostAttribute), true).Cast<HttpPostAttribute>());
        Assert.Contains(methodAuthorize, a => a.Policy == AuthorizationPolicies.CanViewRegistrations);
        Assert.DoesNotContain(methodAuthorize, a => !string.IsNullOrEmpty(a.Roles));
    }

    [Fact]
    public async Task RegistrationOverview_WhenValid_ReturnsOnlyOversightFields()
    {
        var registeredAt = new DateTime(2026, 12, 20, 9, 30, 0, DateTimeKind.Utc);
        var overview = new RegistrationOverviewPage(
            7,
            2,
            10,
            11,
            new[]
            {
                new RegistrationOverviewItem(31, "Alice Student", registeredAt, "Confirmed")
            });
        var registrations = new Mock<IRegistrationRepository>();
        registrations.Setup(r => r.GetOverviewForEventAsync(7, 2, 10)).ReturnsAsync(overview);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            registrations: registrations.Object);

        var result = await controller.RegistrationOverview(7, 2, 10);

        var json = Assert.IsType<JsonResult>(result);
        Assert.Equal(7, GetProperty(result, "eventId"));
        Assert.Equal(2, GetProperty(result, "page"));
        Assert.Equal(10, GetProperty(result, "pageSize"));
        Assert.Equal(11, GetProperty(result, "totalCount"));

        var items = Assert.IsAssignableFrom<System.Collections.IEnumerable>(GetProperty(result, "registrations"));
        var item = Assert.Single(items.Cast<object>());
        Assert.Equal(31, GetObjectProperty(item, "registrationId"));
        Assert.Equal("Alice Student", GetObjectProperty(item, "studentName"));
        Assert.Equal(registeredAt, GetObjectProperty(item, "registeredAt"));
        Assert.Equal("Confirmed", GetObjectProperty(item, "status"));

        var fields = item.GetType().GetProperties().Select(property => property.Name).OrderBy(name => name).ToArray();
        Assert.Equal(new[] { "registeredAt", "registrationId", "status", "studentName" }, fields);
        Assert.Equal(200, json.StatusCode);
        registrations.Verify(r => r.GetOverviewForEventAsync(7, 2, 10), Times.Once);
    }

    [Theory]
    [InlineData(0, 1, 10)]
    [InlineData(-1, 1, 10)]
    [InlineData(1, 0, 10)]
    [InlineData(1, -1, 10)]
    [InlineData(1, 1, 0)]
    [InlineData(1, 1, -1)]
    [InlineData(1, 1, 51)]
    public async Task RegistrationOverview_WhenParametersInvalid_ReturnsBadRequest(
        int eventId,
        int page,
        int pageSize)
    {
        var registrations = new Mock<IRegistrationRepository>();
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            registrations: registrations.Object);

        var result = await controller.RegistrationOverview(eventId, page, pageSize);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal("Invalid event or pagination parameters.", GetObjectProperty(badRequest.Value!, "message"));
        registrations.Verify(
            r => r.GetOverviewForEventAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()),
            Times.Never);
    }

    [Fact]
    public async Task RegistrationOverview_WhenEventDoesNotExist_ReturnsNotFound()
    {
        var registrations = new Mock<IRegistrationRepository>();
        registrations.Setup(r => r.GetOverviewForEventAsync(99, 1, 10))
            .ReturnsAsync((RegistrationOverviewPage?)null);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            registrations: registrations.Object);

        var result = await controller.RegistrationOverview(99, 1, 10);

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        Assert.Equal("Event not found.", GetObjectProperty(notFound.Value!, "message"));
        registrations.Verify(r => r.GetOverviewForEventAsync(99, 1, 10), Times.Once);
    }

    [Fact]
    public async Task CreateCategory_WhenNameIsValid_AddsCategoryAndInvalidatesCache()
    {
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.NameExistsAsync("Technology", null)).ReturnsAsync(false);
        categories.Setup(c => c.AddAsync(It.IsAny<Category>()))
            .Callback<Category>(category => category.Id = 9)
            .Returns(Task.CompletedTask);
        var cacheSetup = CreateCategoryCache(categories.Object);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories.Object,
            cacheSetup.Cache);

        var result = await controller.CreateCategory("  Technology  ");

        Assert.True(GetSuccess(result));
        Assert.Equal("Category 'Technology' created.", GetMessage(result));
        categories.Verify(c => c.AddAsync(It.Is<Category>(category => category.Name == "Technology")), Times.Once);
        AssertCacheInvalidated(cacheSetup.MemoryCache);
    }

    [Fact]
    public async Task CreateCategory_WhenNameIsInvalid_DoesNotAddOrInvalidateCache()
    {
        var categories = new Mock<ICategoryRepository>();
        var cacheSetup = CreateCategoryCache(categories.Object);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories.Object,
            cacheSetup.Cache);

        var result = await controller.CreateCategory("   ");

        Assert.False(GetSuccess(result));
        Assert.Equal("Category name is required and cannot exceed 50 characters.", GetMessage(result));
        categories.Verify(c => c.NameExistsAsync(It.IsAny<string>(), It.IsAny<int?>()), Times.Never);
        categories.Verify(c => c.AddAsync(It.IsAny<Category>()), Times.Never);
        AssertCacheNotInvalidated(cacheSetup.MemoryCache);
    }

    [Fact]
    public async Task CreateCategory_WhenDuplicateName_DoesNotAddOrInvalidateCache()
    {
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.NameExistsAsync("Sports", null)).ReturnsAsync(true);
        var cacheSetup = CreateCategoryCache(categories.Object);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories.Object,
            cacheSetup.Cache);

        var result = await controller.CreateCategory("Sports");

        Assert.False(GetSuccess(result));
        Assert.Equal("A category with this name already exists.", GetMessage(result));
        categories.Verify(c => c.AddAsync(It.IsAny<Category>()), Times.Never);
        AssertCacheNotInvalidated(cacheSetup.MemoryCache);
    }

    [Fact]
    public async Task CreateCategory_WhenSaveFails_DoesNotInvalidateCache()
    {
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.NameExistsAsync("Academic", null)).ReturnsAsync(false);
        categories.Setup(c => c.AddAsync(It.IsAny<Category>()))
            .ThrowsAsync(new InvalidOperationException("Save failed"));
        var cacheSetup = CreateCategoryCache(categories.Object);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories.Object,
            cacheSetup.Cache);

        await Assert.ThrowsAsync<InvalidOperationException>(() => controller.CreateCategory("Academic"));

        AssertCacheNotInvalidated(cacheSetup.MemoryCache);
    }

    [Fact]
    public async Task EditCategory_WhenNameIsValid_UpdatesCategoryAndInvalidatesCache()
    {
        var category = new Category { Id = 4, Name = "Old Name" };
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.GetByIdAsync(4)).ReturnsAsync(category);
        categories.Setup(c => c.NameExistsAsync("Academic", 4)).ReturnsAsync(false);
        categories.Setup(c => c.UpdateAsync(It.IsAny<Category>())).Returns(Task.CompletedTask);
        var cacheSetup = CreateCategoryCache(categories.Object);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories.Object,
            cacheSetup.Cache);

        var result = await controller.EditCategory(4, " Academic ");

        Assert.True(GetSuccess(result));
        Assert.Equal("Category 'Academic' updated.", GetMessage(result));
        Assert.Equal("Academic", category.Name);
        categories.Verify(c => c.UpdateAsync(category), Times.Once);
        AssertCacheInvalidated(cacheSetup.MemoryCache);
    }

    [Fact]
    public async Task EditCategory_WhenDuplicateName_DoesNotUpdateOrInvalidateCache()
    {
        var category = new Category { Id = 4, Name = "Old Name" };
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.GetByIdAsync(4)).ReturnsAsync(category);
        categories.Setup(c => c.NameExistsAsync("Sports", 4)).ReturnsAsync(true);
        var cacheSetup = CreateCategoryCache(categories.Object);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories.Object,
            cacheSetup.Cache);

        var result = await controller.EditCategory(4, "Sports");

        Assert.False(GetSuccess(result));
        Assert.Equal("A category with this name already exists.", GetMessage(result));
        categories.Verify(c => c.UpdateAsync(It.IsAny<Category>()), Times.Never);
        AssertCacheNotInvalidated(cacheSetup.MemoryCache);
    }

    [Fact]
    public async Task EditCategory_WhenCategoryNotFound_DoesNotUpdateOrInvalidateCache()
    {
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.GetByIdAsync(99)).ReturnsAsync((Category?)null);
        var cacheSetup = CreateCategoryCache(categories.Object);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories.Object,
            cacheSetup.Cache);

        var result = await controller.EditCategory(99, "Academic");

        Assert.False(GetSuccess(result));
        Assert.Equal("Category not found.", GetMessage(result));
        categories.Verify(c => c.NameExistsAsync(It.IsAny<string>(), It.IsAny<int?>()), Times.Never);
        categories.Verify(c => c.UpdateAsync(It.IsAny<Category>()), Times.Never);
        AssertCacheNotInvalidated(cacheSetup.MemoryCache);
    }

    [Fact]
    public async Task DeleteCategory_WhenNoEventsDependOnIt_DeletesCategoryAndInvalidatesCache()
    {
        var category = new Category { Id = 2, Name = "Sports" };
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.GetByIdAsync(2)).ReturnsAsync(category);
        categories.Setup(c => c.HasEventsAsync(2)).ReturnsAsync(false);
        categories.Setup(c => c.DeleteAsync(It.IsAny<Category>())).Returns(Task.CompletedTask);
        var cacheSetup = CreateCategoryCache(categories.Object);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories.Object,
            cacheSetup.Cache);

        var result = await controller.DeleteCategory(2);

        Assert.True(GetSuccess(result));
        Assert.Equal("Category 'Sports' deleted.", GetMessage(result));
        categories.Verify(c => c.DeleteAsync(category), Times.Once);
        AssertCacheInvalidated(cacheSetup.MemoryCache);
    }

    [Fact]
    public async Task DeleteCategory_WhenEventsDependOnIt_DoesNotDeleteOrInvalidateCache()
    {
        var category = new Category { Id = 1, Name = "Technology" };
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.GetByIdAsync(1)).ReturnsAsync(category);
        categories.Setup(c => c.HasEventsAsync(1)).ReturnsAsync(true);
        var cacheSetup = CreateCategoryCache(categories.Object);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories.Object,
            cacheSetup.Cache);

        var result = await controller.DeleteCategory(1);

        Assert.False(GetSuccess(result));
        Assert.Equal("This category cannot be deleted because existing events still use it.", GetMessage(result));
        categories.Verify(c => c.DeleteAsync(It.IsAny<Category>()), Times.Never);
        AssertCacheNotInvalidated(cacheSetup.MemoryCache);
    }

    [Fact]
    public async Task DeleteCategory_WhenForeignKeyViolationOccurs_ReturnsCategoryInUseErrorAndDoesNotInvalidateCache()
    {
        var category = new Category { Id = 1, Name = "Technology" };
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.GetByIdAsync(1)).ReturnsAsync(category);
        categories.Setup(c => c.HasEventsAsync(1)).ReturnsAsync(false);
        categories.Setup(c => c.DeleteAsync(category))
            .ThrowsAsync(new DbUpdateException(
                "Save failed.",
                new Exception("The DELETE statement conflicted with the REFERENCE constraint \"FK_Events_Categories_CategoryId\". The conflict occurred in table \"dbo.Events\", column 'CategoryId'.")));
        var cacheSetup = CreateCategoryCache(categories.Object);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories.Object,
            cacheSetup.Cache);

        var result = await controller.DeleteCategory(1);

        Assert.False(GetSuccess(result));
        Assert.Equal("This category cannot be deleted because existing events still use it.", GetMessage(result));
        categories.Verify(c => c.HasEventsAsync(1), Times.Once);
        categories.Verify(c => c.DeleteAsync(category), Times.Once);
        AssertCacheNotInvalidated(cacheSetup.MemoryCache);
    }

    [Fact]
    public async Task DeleteCategory_WhenNonForeignKeyDbUpdateExceptionOccurs_PropagatesAndDoesNotInvalidateCache()
    {
        var category = new Category { Id = 2, Name = "Sports" };
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.GetByIdAsync(2)).ReturnsAsync(category);
        categories.Setup(c => c.HasEventsAsync(2)).ReturnsAsync(false);
        categories.Setup(c => c.DeleteAsync(category))
            .ThrowsAsync(new DbUpdateException("Save failed.", new InvalidOperationException("Connection timeout.")));
        var cacheSetup = CreateCategoryCache(categories.Object);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories.Object,
            cacheSetup.Cache);

        await Assert.ThrowsAsync<DbUpdateException>(() => controller.DeleteCategory(2));

        AssertCacheNotInvalidated(cacheSetup.MemoryCache);
    }

    [Fact]
    public async Task CategoryCrudRegression_CreateEditAndDeleteStillSucceed()
    {
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.NameExistsAsync("Technology", null)).ReturnsAsync(false);
        categories.Setup(c => c.AddAsync(It.IsAny<Category>()))
            .Callback<Category>(category => category.Id = 1)
            .Returns(Task.CompletedTask);
        var category = new Category { Id = 1, Name = "Technology" };
        categories.Setup(c => c.GetByIdAsync(1)).ReturnsAsync(category);
        categories.Setup(c => c.NameExistsAsync("Tech", 1)).ReturnsAsync(false);
        categories.Setup(c => c.UpdateAsync(It.IsAny<Category>())).Returns(Task.CompletedTask);
        categories.Setup(c => c.HasEventsAsync(1)).ReturnsAsync(false);
        categories.Setup(c => c.DeleteAsync(It.IsAny<Category>())).Returns(Task.CompletedTask);
        var cacheSetup = CreateCategoryCache(categories.Object);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories.Object,
            cacheSetup.Cache);

        var createResult = await controller.CreateCategory("Technology");
        Assert.True(GetSuccess(createResult));
        Assert.Equal("Category 'Technology' created.", GetMessage(createResult));
        AssertCacheInvalidated(cacheSetup.MemoryCache);

        cacheSetup.MemoryCache.Set(CategoryCache.CacheKey, new List<Category> { new() { Id = 1, Name = "Cached" } });
        var editResult = await controller.EditCategory(1, "Tech");
        Assert.True(GetSuccess(editResult));
        Assert.Equal("Category 'Tech' updated.", GetMessage(editResult));
        AssertCacheInvalidated(cacheSetup.MemoryCache);

        cacheSetup.MemoryCache.Set(CategoryCache.CacheKey, new List<Category> { new() { Id = 1, Name = "Cached" } });
        var deleteResult = await controller.DeleteCategory(1);
        Assert.True(GetSuccess(deleteResult));
        Assert.Equal("Category 'Tech' deleted.", GetMessage(deleteResult));
        AssertCacheInvalidated(cacheSetup.MemoryCache);

        categories.Verify(c => c.AddAsync(It.IsAny<Category>()), Times.Once);
        categories.Verify(c => c.UpdateAsync(category), Times.Once);
        categories.Verify(c => c.DeleteAsync(category), Times.Once);
    }

    [Fact]
    public async Task DeleteCategory_WhenCategoryNotFound_DoesNotDeleteOrInvalidateCache()
    {
        var categories = new Mock<ICategoryRepository>();
        categories.Setup(c => c.GetByIdAsync(99)).ReturnsAsync((Category?)null);
        var cacheSetup = CreateCategoryCache(categories.Object);
        var controller = CreateController(
            Mock.Of<IEventRepository>(),
            Mock.Of<IEventStatusNotificationSender>(),
            categories.Object,
            cacheSetup.Cache);

        var result = await controller.DeleteCategory(99);

        Assert.False(GetSuccess(result));
        Assert.Equal("Category not found.", GetMessage(result));
        categories.Verify(c => c.HasEventsAsync(It.IsAny<int>()), Times.Never);
        categories.Verify(c => c.DeleteAsync(It.IsAny<Category>()), Times.Never);
        AssertCacheNotInvalidated(cacheSetup.MemoryCache);
    }

    private static AdminController CreateController(
        IEventRepository repo,
        IEventStatusNotificationSender notifier,
        ICategoryRepository? categories = null,
        CategoryCache? categoryCache = null,
        IRegistrationRepository? registrations = null)
    {
        registrations ??= Mock.Of<IRegistrationRepository>();
        categories ??= Mock.Of<ICategoryRepository>();
        categoryCache ??= new CategoryCache(categories, new MemoryCache(new MemoryCacheOptions()));

        var controller = new AdminController(repo, registrations, notifier, categories, categoryCache, Mock.Of<IUserManagementRepository>(), Mock.Of<IUserRoleManagementService>());
        var httpContext = new DefaultHttpContext();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, Mock.Of<ITempDataProvider>());
        return controller;
    }

    private static (CategoryCache Cache, IMemoryCache MemoryCache) CreateCategoryCache(
        ICategoryRepository categories)
    {
        var memoryCache = new MemoryCache(new MemoryCacheOptions());
        memoryCache.Set(CategoryCache.CacheKey, new List<Category> { new() { Id = 1, Name = "Cached" } });
        return (new CategoryCache(categories, memoryCache), memoryCache);
    }

    private static bool GetSuccess(IActionResult result)
    {
        return (bool)GetProperty(result, "success")!;
    }

    private static string GetMessage(IActionResult result)
    {
        return (string)GetProperty(result, "message")!;
    }

    private static object? GetProperty(IActionResult result, string propertyName)
    {
        var value = Assert.IsType<JsonResult>(result).Value!;
        return GetObjectProperty(value, propertyName);
    }

    private static object? GetObjectProperty(object target, string propertyName)
    {
        return target.GetType().GetProperty(propertyName)?.GetValue(target);
    }

    private static void AssertCacheInvalidated(IMemoryCache memoryCache)
    {
        Assert.False(memoryCache.TryGetValue(CategoryCache.CacheKey, out _));
    }

    private static void AssertCacheNotInvalidated(IMemoryCache memoryCache)
    {
        Assert.True(memoryCache.TryGetValue(CategoryCache.CacheKey, out _));
    }
}



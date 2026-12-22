using Eventora_Project.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;

namespace Eventora.Tests.Middleware;

public class RequestLoggingMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_Success_LogsMethodPathStatusAndElapsed()
    {
        var logger = new Mock<ILogger<RequestLoggingMiddleware>>();
        var middleware = new RequestLoggingMiddleware(async context =>
        {
            context.Response.StatusCode = StatusCodes.Status201Created;
            await Task.Delay(5);
        }, logger.Object);

        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = "/Student/Dashboard";

        await middleware.InvokeAsync(context);

        logger.Verify(
            x => x.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) =>
                    v.ToString()!.Contains("GET") &&
                    v.ToString()!.Contains("/Student/Dashboard") &&
                    v.ToString()!.Contains("201") &&
                    v.ToString()!.Contains("ms")),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task InvokeAsync_DoesNotLogQueryStringValues()
    {
        var logger = new Mock<ILogger<RequestLoggingMiddleware>>();
        var middleware = new RequestLoggingMiddleware(context =>
        {
            context.Response.StatusCode = StatusCodes.Status200OK;
            return Task.CompletedTask;
        }, logger.Object);

        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = "/Student/Dashboard";
        context.Request.QueryString = new QueryString("?search=secret&token=abc123");

        await middleware.InvokeAsync(context);

        logger.Verify(
            x => x.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) =>
                    v.ToString()!.Contains("/Student/Dashboard") &&
                    !v.ToString()!.Contains("secret") &&
                    !v.ToString()!.Contains("token=abc123") &&
                    !v.ToString()!.Contains("?search")),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task InvokeAsync_WhenNextThrows_LogsErrorAndRethrowsOriginalException()
    {
        var logger = new Mock<ILogger<RequestLoggingMiddleware>>();
        var original = new InvalidOperationException("boom");
        var middleware = new RequestLoggingMiddleware(_ => throw original, logger.Object);

        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/Admin/ApproveEvent";

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));

        Assert.Same(original, thrown);
        logger.Verify(
            x => x.Log(
                LogLevel.Error,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) =>
                    v.ToString()!.Contains("POST") &&
                    v.ToString()!.Contains("/Admin/ApproveEvent") &&
                    v.ToString()!.Contains("ms")),
                original,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
        logger.Verify(
            x => x.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Never);
    }

    [Fact]
    public async Task InvokeAsync_DoesNotChangeRequestPathOrResponseStatus()
    {
        var logger = new Mock<ILogger<RequestLoggingMiddleware>>();
        var middleware = new RequestLoggingMiddleware(context =>
        {
            context.Response.StatusCode = StatusCodes.Status202Accepted;
            return Task.CompletedTask;
        }, logger.Object);

        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/Student/RegisterEvent";
        context.Request.PathBase = "/app";
        context.Response.StatusCode = StatusCodes.Status200OK;

        await middleware.InvokeAsync(context);

        Assert.Equal("/app", context.Request.PathBase.Value);
        Assert.Equal("/Student/RegisterEvent", context.Request.Path.Value);
        Assert.Equal(StatusCodes.Status202Accepted, context.Response.StatusCode);
    }

    [Fact]
    public async Task InvokeAsync_LogsFinalStatusCodeAfterDownstreamSetsIt()
    {
        var logger = new Mock<ILogger<RequestLoggingMiddleware>>();
        var middleware = new RequestLoggingMiddleware(context =>
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }, logger.Object);

        var context = new DefaultHttpContext();
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = "/missing";

        await middleware.InvokeAsync(context);

        logger.Verify(
            x => x.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, _) =>
                    v.ToString()!.Contains("404") &&
                    v.ToString()!.Contains("/missing")),
                null,
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }
}

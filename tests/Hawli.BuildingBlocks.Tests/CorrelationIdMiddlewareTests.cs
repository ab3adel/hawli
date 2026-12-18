using Hawli.BuildingBlocks.Contracts;
using Hawli.BuildingBlocks.Observability;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Hawli.BuildingBlocks.Tests;

public class CorrelationIdMiddlewareTests
{
    [Fact]
    public async Task InvokeAsync_PreservesIncomingCorrelationId()
    {
        var accessor = new CorrelationIdAccessor();
        string? observedInPipeline = null;

        var middleware = new CorrelationIdMiddleware(
            _ =>
            {
                observedInPipeline = accessor.CorrelationId;
                return Task.CompletedTask;
            },
            NullLogger<CorrelationIdMiddleware>.Instance);

        var context = new DefaultHttpContext();
        context.Request.Headers[HawliHeaders.CorrelationId] = "corr-12345";

        await middleware.InvokeAsync(context, accessor);

        Assert.Equal("corr-12345", observedInPipeline);
    }

    [Fact]
    public async Task InvokeAsync_GeneratesCorrelationId_WhenMissing()
    {
        var accessor = new CorrelationIdAccessor();
        string? observedInPipeline = null;

        var middleware = new CorrelationIdMiddleware(
            _ =>
            {
                observedInPipeline = accessor.CorrelationId;
                return Task.CompletedTask;
            },
            NullLogger<CorrelationIdMiddleware>.Instance);

        var context = new DefaultHttpContext();

        await middleware.InvokeAsync(context, accessor);

        Assert.False(string.IsNullOrWhiteSpace(observedInPipeline));
        Assert.True(Guid.TryParse(observedInPipeline, out _));
    }
}

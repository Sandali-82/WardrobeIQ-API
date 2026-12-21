using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using WardrobeApi.Services;

namespace WardrobeApi.Tests.UnitTests.Services;

public class GlobalExceptionHandlerTests
{
    [Fact]
    public async Task TryHandleAsync_ReturnsGeneric500WithoutExposingExceptionDetails()
    {
        const string traceId = "test-trace-id";
        const string sensitiveDetail = "internal-database-connection-detail";

        var context = new DefaultHttpContext
        {
            TraceIdentifier = traceId
        };

        context.Response.Body = new MemoryStream();

        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance);

        var exception = new InvalidOperationException(sensitiveDetail);

        var handled = await handler.TryHandleAsync(
            context,
            exception,
            CancellationToken.None);

        handled.Should().BeTrue();

        context.Response.StatusCode.Should()
            .Be(StatusCodes.Status500InternalServerError);

        context.Response.ContentType.Should()
            .StartWith("application/json");

        context.Response.Body.Position = 0;

        using var reader = new StreamReader(context.Response.Body);
        var body = await reader.ReadToEndAsync();

        body.Should().Contain(
            "An unexpected error occurred. Please try again later.");

        body.Should().Contain(traceId);
        body.Should().NotContain(sensitiveDetail);
    }
}

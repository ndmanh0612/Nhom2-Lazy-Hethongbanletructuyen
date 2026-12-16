using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneStore.BuildingBlocks.Infrastructure.Web;
using Xunit;

namespace PhoneStore.UnitTests;

public class RequestCancellationTests
{
    [Theory]
    [InlineData(true, 499)]
    [InlineData(false, 500)]
    public async Task Only_client_cancellation_is_excluded_from_server_errors(bool cancelled, int status)
    {
        var context = new DefaultHttpContext();
        context.RequestAborted = new CancellationToken(cancelled);
        context.Response.Body = new MemoryStream();
        var middleware = new AppExceptionMiddleware(
            _ => throw new OperationCanceledException(), NullLogger<AppExceptionMiddleware>.Instance);
        await middleware.InvokeAsync(context);
        Assert.Equal(status, context.Response.StatusCode);
        Assert.Equal(cancelled, context.Response.Body.Length == 0);
    }
}

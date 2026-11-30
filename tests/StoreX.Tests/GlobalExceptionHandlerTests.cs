using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using StoreX.Api.Infrastructure.Exceptions;

namespace StoreX.Tests;

public sealed class GlobalExceptionHandlerTests
{
    [Fact]
    public async Task TryHandleAsync_WhenValidationFails_ShouldReturnBadRequest()
    {
        var (statusCode, body) = await HandleAsync(
            new ValidationException("The submitted name is invalid."));

        Assert.Equal(StatusCodes.Status400BadRequest, statusCode);
        Assert.Contains("The submitted name is invalid.", body);
        Assert.Contains("Validation.Error", body);
    }

    [Fact]
    public async Task TryHandleAsync_WhenOptimisticConcurrencyFails_ShouldReturnConflict()
    {
        var (statusCode, body) = await HandleAsync(
            new DbUpdateConcurrencyException("Concurrency token mismatch."));

        Assert.Equal(StatusCodes.Status409Conflict, statusCode);
        Assert.Contains("Database.ConcurrencyConflict", body);
        Assert.DoesNotContain("Concurrency token mismatch.", body);
    }

    [Fact]
    public async Task TryHandleAsync_WhenUnexpectedExceptionOccurs_ShouldReturnGenericServerError()
    {
        var (statusCode, body) = await HandleAsync(
            new InvalidOperationException("Sensitive internal database detail."));

        Assert.Equal(StatusCodes.Status500InternalServerError, statusCode);
        Assert.Contains("Server.UnexpectedError", body);
        Assert.DoesNotContain("Sensitive internal database detail.", body);
    }

    private static async Task<(int StatusCode, string Body)> HandleAsync(
        Exception exception)
    {
        var context = new DefaultHttpContext();
        await using var responseBody = new MemoryStream();
        context.Response.Body = responseBody;

        var handler = new GlobalExceptionHandler(
            NullLogger<GlobalExceptionHandler>.Instance);

        var handled = await handler.TryHandleAsync(
            context,
            exception,
            CancellationToken.None);

        Assert.True(handled);

        responseBody.Position = 0;
        using var reader = new StreamReader(responseBody);
        var body = await reader.ReadToEndAsync();

        return (context.Response.StatusCode, body);
    }
}

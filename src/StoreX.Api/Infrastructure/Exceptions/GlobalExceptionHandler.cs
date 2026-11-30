using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace StoreX.Api.Infrastructure.Exceptions;

public sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(
        ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title, detail, code) = exception switch
        {
            ValidationException validationException =>
                (
                    StatusCodes.Status400BadRequest,
                    "Validation failed.",
                    validationException.Message,
                    "Validation.Error"
                ),

            DbUpdateConcurrencyException =>
                (
                    StatusCodes.Status409Conflict,
                    "The resource was changed by another request.",
                    "The data has changed since it was loaded. Refresh and try again.",
                    "Database.ConcurrencyConflict"
                ),

            DbUpdateException dbUpdateException
                when IsConstraintConflict(dbUpdateException) =>
                (
                    StatusCodes.Status409Conflict,
                    "The operation conflicts with existing data.",
                    "The requested change conflicts with an existing record or relationship.",
                    "Database.ConstraintConflict"
                ),

            SqlException sqlException
                when IsConstraintConflict(sqlException) =>
                (
                    StatusCodes.Status409Conflict,
                    "The operation conflicts with existing data.",
                    "The requested change conflicts with an existing record or relationship.",
                    "Database.ConstraintConflict"
                ),

            DbUpdateException dbUpdateException
                when IsValidationConstraintViolation(dbUpdateException) =>
                (
                    StatusCodes.Status400BadRequest,
                    "The submitted data is invalid.",
                    "One or more submitted values violate a database validation constraint.",
                    "Database.Validation"
                ),

            SqlException sqlException
                when IsValidationConstraintViolation(sqlException) =>
                (
                    StatusCodes.Status400BadRequest,
                    "The submitted data is invalid.",
                    "One or more submitted values violate a database validation constraint.",
                    "Database.Validation"
                ),

            _ =>
                (
                    StatusCodes.Status500InternalServerError,
                    "An unexpected error occurred.",
                    "An unexpected error occurred while processing your request.",
                    "Server.UnexpectedError"
                )
        };

        if (statusCode == StatusCodes.Status500InternalServerError)
        {
            _logger.LogError(
                exception,
                "An unexpected error occurred while processing the request.");
        }
        else
        {
            _logger.LogWarning(
                exception,
                "A request failed with status code {StatusCode} and error code {ErrorCode}.",
                statusCode,
                code);
        }

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail
        };

        problemDetails.Extensions["code"] = code;

        httpContext.Response.StatusCode = statusCode;

        await httpContext.Response.WriteAsJsonAsync(
            problemDetails,
            cancellationToken);

        return true;
    }

    private static bool IsConstraintConflict(Exception exception)
    {
        var sqlErrorNumber = FindSqlErrorNumber(exception);

        return sqlErrorNumber is 2601 or 2627 or 547;
    }

    private static bool IsValidationConstraintViolation(Exception exception)
    {
        var sqlErrorNumber = FindSqlErrorNumber(exception);

        // 8115 is arithmetic overflow (including decimal precision overflow).
        return sqlErrorNumber is 515 or 2628 or 8152 or 8115;
    }

    private static int? FindSqlErrorNumber(Exception exception)
    {
        for (Exception? current = exception;
             current is not null;
             current = current.InnerException)
        {
            if (current is SqlException sqlException)
                return sqlException.Number;
        }

        return null;
    }
}

using LigaCup.ApplicationService.Services;
using MySql.Data.MySqlClient;

namespace LigaCup.API.Endpoints;

public static class RequestErrors
{
    public static void UseRequestErrors(this WebApplication app) => app.Use(async (context, next) =>
    {
        try { await next(context); }
        catch (RequestValidationException error) when (!context.Response.HasStarted)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new
            {
                message = error.Message,
                errors = new Dictionary<string, string[]> { [error.Field] = [error.Message] }
            });
        }
        catch (RequestConflictException error) when (!context.Response.HasStarted)
        {
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            await context.Response.WriteAsJsonAsync(new { message = error.Message });
        }
        catch (Exception error) when (!context.Response.HasStarted && LigaCup.Infrastructure.WriteTransaction.IsLockFailure(error))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.Headers.RetryAfter = "1";
            await context.Response.WriteAsJsonAsync(new { message = "Database busy. Retry the command with the same operation ID." });
        }
        catch (Exception error) when (!context.Response.HasStarted && error.GetBaseException() is MySqlException)
        {
            var number = ((MySqlException)error.GetBaseException()).Number;
            var constraint = number is 1062 or 1451 or 1452;
            context.Response.StatusCode = constraint ? StatusCodes.Status409Conflict : StatusCodes.Status503ServiceUnavailable;
            app.Logger.LogWarning("MySQL request failed with database error {Number}.", number);
            await context.Response.WriteAsJsonAsync(new
            {
                message = constraint ? "The change conflicts with an existing record or relationship."
                    : "Database request failed. Check the saved state before retrying. Reuse the same operation ID."
            });
        }
        catch (KeyNotFoundException error) when (!context.Response.HasStarted)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsJsonAsync(new { message = error.Message });
        }
    });
}

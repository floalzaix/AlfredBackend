/**
 * Handles global exceptions to avoid
 * returning 500 Internal Server Error
 * and instead return a more user-friendly error message.
 *
 * Expected AppException errors are mapped to their
 * HTTP status. Unexpected exceptions stay as 500.
 */

//
//  Imports
//

namespace Backend.API;

using Backend.BLL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

//
//  ErrorHandler
//

public class GlobalExceptionHandler(
    ILogger<GlobalExceptionHandler> logger
) : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger = logger;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken
    )
    {
        // Minimal API body binding throws in Development. Invalid JSON and
        // enum values remain client errors, with no parser internals exposed.
        if (exception is BadHttpRequestException badRequest)
        {
            _logger.LogWarning(exception, "Invalid HTTP request");
            httpContext.Response.StatusCode = badRequest.StatusCode;
            await httpContext.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = badRequest.StatusCode,
                    Title = "Requête invalide.",
                    Detail = "Le contenu de la requête est invalide.",
                    Instance = httpContext.Request.Path
                },
                cancellationToken
            );
            return true;
        }

        if (exception is AppException appException)
        {
            if (exception is LoginBlockedException blocked)
                httpContext.Response.Headers.RetryAfter = blocked.RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _logger.LogWarning(
                exception,
                "Handled application exception"
            );

            httpContext.Response.StatusCode = appException.StatusCode;

            await httpContext.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = appException.StatusCode,
                    Title = appException.Title,
                    Detail = appException.Message,
                    Instance = httpContext.Request.Path
                },
                cancellationToken
            );

            return true;
        }

        _logger.LogError(exception, "Unhandled exception");

        // SUP-04: unexpected errors show up in the supervision logs.
        ISupervisionLogger? supervision = httpContext.RequestServices.GetService<ISupervisionLogger>();
        if (supervision is not null)
        {
            await supervision.LogAsync(
                SupervisionLogType.System,
                SupervisionLogLevel.Error,
                $"Erreur inattendue sur {httpContext.Request.Method} {httpContext.Request.Path} : {exception.GetType().Name}",
                cancellationToken: CancellationToken.None);
        }

        httpContext.Response.StatusCode =
            StatusCodes.Status500InternalServerError;

        await httpContext.Response.WriteAsJsonAsync(
            new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Une erreur inattendue s'est produite.",
                Detail = "Veuillez réessayer plus tard.",
                Instance = httpContext.Request.Path
            },
            cancellationToken
        );

        return true;
    }
}

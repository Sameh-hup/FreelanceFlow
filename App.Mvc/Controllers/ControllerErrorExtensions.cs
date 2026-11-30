using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace App.Mvc.Controllers;

public static class ControllerErrorExtensions
{
    private const string GenericMessage = "Something went wrong. Please try again.";

    // Logs the exception and returns text that is safe to show to a user.
    // Business-rule exceptions thrown by the services keep their message; anything else gets a generic one.
    public static string SafeMessage(this ControllerBase controller, Exception ex)
    {
        var logger = controller.HttpContext?.RequestServices
            .GetService<ILoggerFactory>()?
            .CreateLogger(controller.GetType());

        var isBusinessRule = ex is ArgumentException
            or InvalidOperationException
            or UnauthorizedAccessException
            or KeyNotFoundException;

        if (isBusinessRule)
        {
            logger?.LogWarning(ex, "Request rejected in {Controller}", controller.GetType().Name);
            return ex.Message;
        }

        logger?.LogError(ex, "Unexpected error in {Controller}", controller.GetType().Name);
        return GenericMessage;
    }
}

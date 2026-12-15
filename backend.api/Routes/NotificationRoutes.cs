using Backend.API.Controllers;
using Backend.API.DTOs;

using System.Security.Claims;

namespace Backend.API.Routes;

public static class NotificationRoutes
{
    public static void MapNotificationRoutes(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/households/{householdId:guid}").RequireAuthorization("User").WithTags("Notifications");
        group.MapGet("/notifications", (NotificationController controller, ClaimsPrincipal user, Guid householdId,
            [AsParameters] NotificationQueryDTO query, CancellationToken cancellationToken) =>
            controller.Get(user, householdId, query, false, cancellationToken));
        group.MapGet("/activity", (NotificationController controller, ClaimsPrincipal user, Guid householdId,
            [AsParameters] NotificationQueryDTO query, CancellationToken cancellationToken) =>
            controller.Get(user, householdId, query, true, cancellationToken));
    }
}

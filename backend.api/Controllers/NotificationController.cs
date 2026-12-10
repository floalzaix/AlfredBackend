using Backend.API.DTOs;
using Backend.BLL.Interfaces;
using Backend.Models.Exceptions;

using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

namespace Backend.API.Controllers;

public class NotificationController(INotificationService service)
{
    public async Task<IResult> Get(ClaimsPrincipal user, Guid householdId, NotificationQueryDTO query, bool activity, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(user.FindFirst("sub")?.Value, out var userId)) throw new UnauthorizedException();
        var errors = new List<ValidationResult>();
        if (!Validator.TryValidateObject(query, new ValidationContext(query), errors, true))
            throw new BadRequestException(errors[0].ErrorMessage!);
        var offset = query.Offset ?? 0;
        return activity
            ? Results.Ok(await service.GetActivityAsync(userId, householdId, offset, cancellationToken))
            : Results.Ok(await service.GetNotificationsAsync(userId, householdId, offset, cancellationToken));
    }
}

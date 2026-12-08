/**
 * Controller for the platform administration (SUP-02 to SUP-04).
 *
 * Only reachable through the "Admin" policy (global User.Role).
 * Filters arrive as text and are parsed here (400 when invalid).
 */

//
//  Imports
//

using Backend.API.DTOs;
using Backend.BLL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using System.Security.Claims;

namespace Backend.API.Controllers;

//
//  Class
//

public class AdminController(
    IAdminService adminService
)
{
    //
    //  Methods — SUP-02
    //

    public async Task<IResult> GetHouseholds(string? search, CancellationToken cancellationToken)
    {
        List<HouseholdOverview> households = await adminService.GetHouseholdsAsync(search, cancellationToken);
        return Results.Ok(households.Select(ToResponse));
    }

    public async Task<IResult> GetHousehold(Guid householdId, CancellationToken cancellationToken)
    {
        HouseholdMaintenanceView view = await adminService.GetHouseholdAsync(householdId, cancellationToken);
        int online = view.Devices.Count(device => device.State.Status == DeviceStatus.Online);

        return Results.Ok(new AdminHouseholdDetailResponseDTO(
            ToResponse(view.Household),
            view.Members
                .Select(member => new AdminHouseholdMemberResponseDTO(
                    member.UserId, member.Username, member.Email, member.Role.ToString()))
                .ToList(),
            view.Devices.Select(DeviceController.ToResponse).ToList(),
            online,
            view.Devices.Count - online));
    }

    //
    //  Methods — SUP-03
    //

    public async Task<IResult> GetUsers(string? search, CancellationToken cancellationToken)
    {
        List<UserOverview> users = await adminService.GetUsersAsync(search, cancellationToken);
        return Results.Ok(users.Select(ToResponse));
    }

    public async Task<IResult> SetUserStatus(
        ClaimsPrincipal admin, Guid userId, SetUserStatusRequestDTO request, CancellationToken cancellationToken)
    {
        UserOverview user = await adminService.SetSuspensionAsync(
            GetUserId(admin), userId, request.IsSuspended!.Value, request.Reason, cancellationToken);
        return Results.Ok(ToResponse(user));
    }

    //
    //  Methods — SUP-04
    //

    public async Task<IResult> GetLogs(
        DateTime? from, DateTime? to, string? type, string? level, int? limit,
        CancellationToken cancellationToken)
    {
        var filter = new SupervisionLogFilter(
            AsUtc(from),
            AsUtc(to),
            type is null ? null : ParseEnum<SupervisionLogType>(type, "le type"),
            level is null ? null : ParseEnum<SupervisionLogLevel>(level, "le niveau"),
            limit ?? 200);

        List<SupervisionLog> logs = await adminService.GetLogsAsync(filter, cancellationToken);

        return Results.Ok(logs.Select(log => new SupervisionLogResponseDTO(
            log.Id, log.OccurredAt, log.Type.ToString(), log.Level.ToString(), log.Message, log.UserId, log.HouseholdId)));
    }

    //
    //  Helpers
    //

    // Dates without offset are taken as UTC, like the stored ones.
    private static DateTime? AsUtc(DateTime? value) => value switch
    {
        null => null,
        { Kind: DateTimeKind.Utc } utc => utc,
        { Kind: DateTimeKind.Local } local => local.ToUniversalTime(),
        DateTime other => DateTime.SpecifyKind(other, DateTimeKind.Utc)
    };

    private static TEnum ParseEnum<TEnum>(string value, string label) where TEnum : struct, Enum
    {
        return Enum.TryParse(value, ignoreCase: true, out TEnum parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new BadRequestException($"Valeur invalide pour {label} : « {value} ».");
    }

    private static AdminHouseholdResponseDTO ToResponse(HouseholdOverview household) => new(
        household.Id, household.Name, household.CreatedAt, household.MemberCount,
        household.AdminUsernames, household.DeviceCount);

    private static AdminUserResponseDTO ToResponse(UserOverview user) => new(
        user.Id, user.Username, user.Email, user.Role, user.IsSuspended, user.SuspendedAt,
        user.SuspensionReason, user.HouseholdCount);

    private static Guid GetUserId(ClaimsPrincipal user)
    {
        return Guid.TryParse(user.FindFirst("sub")?.Value, out Guid userId)
            ? userId
            : throw new UnauthorizedException();
    }
}

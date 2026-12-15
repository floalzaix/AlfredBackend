/**
 * REST routes for households, members, and invitation codes.
 */

//
//  Imports
//

using Backend.API.Controllers;
using Backend.API.DTOs;

using System.Security.Claims;

namespace Backend.API.Routes;

//
//  Class
//

public static class HouseholdRoutes
{
    public static void MapHouseholdRoutes(this IEndpointRouteBuilder routes)
    {
        var households = routes.MapGroup("/households")
            .RequireAuthorization("User")
            .WithTags("Households");

        // "me" always refers to the authenticated user, never a supplied user id.
        households.MapDelete("/{id:guid}/members/me", async (
            Guid id,
            HouseholdController controller,
            ClaimsPrincipal user,
            CancellationToken cancellationToken) =>
                await controller.Leave(id, user, cancellationToken))
            .WithName("LeaveHousehold")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        households.MapGet("/", async (
            HouseholdController controller,
            ClaimsPrincipal user,
            CancellationToken cancellationToken) =>
                await controller.List(user, cancellationToken))
            .WithName("ListHouseholds")
            .Produces<IReadOnlyList<HouseholdListItemResponseDTO>>(
                StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        households.MapPost("/", async (
            HouseholdController controller,
            CreateHouseholdRequestDTO request,
            ClaimsPrincipal user,
            CancellationToken cancellationToken) =>
                await controller.Create(request, user, cancellationToken))
            .WithName("CreateHousehold")
            .Produces<HouseholdCreatedResponseDTO>(
                StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        households.MapPut("/{id:guid}", async (
            Guid id,
            HouseholdController controller,
            UpdateHouseholdRequestDTO request,
            ClaimsPrincipal user,
            CancellationToken cancellationToken) =>
                await controller.Update(id, request, user, cancellationToken))
            .WithName("UpdateHousehold")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        households.MapDelete("/{id:guid}", async (
            Guid id,
            HouseholdController controller,
            ClaimsPrincipal user,
            CancellationToken cancellationToken) =>
                await controller.Delete(id, user, cancellationToken))
            .WithName("DeleteHousehold")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        households.MapGet("/{householdId:guid}/members", async (
            Guid householdId,
            HouseholdController controller,
            ClaimsPrincipal user,
            CancellationToken cancellationToken) =>
                await controller.ListMembers(
                    householdId,
                    user,
                    cancellationToken))
            .WithName("ListHouseholdMembers")
            .Produces<IEnumerable<HouseholdMemberResponseDTO>>(
                StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        households.MapPost("/{householdId:guid}/invitation-code", async (
            Guid householdId,
            HouseholdController controller,
            ClaimsPrincipal user,
            CancellationToken cancellationToken) =>
                await controller.GenerateInvitationCode(
                    householdId,
                    user,
                    cancellationToken))
            .WithName("GenerateHouseholdInvitationCode")
            .Produces<InvitationCodeResponseDTO>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        households.MapPost(
            "/{householdId:guid}/invitation-code/regenerate",
            async (
                Guid householdId,
                HouseholdController controller,
                ClaimsPrincipal user,
                CancellationToken cancellationToken) =>
                    await controller.RegenerateInvitationCode(
                        householdId,
                        user,
                        cancellationToken))
            .WithName("RegenerateHouseholdInvitationCode")
            .Produces<InvitationCodeResponseDTO>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        households.MapDelete("/{householdId:guid}/invitation-code", async (
            Guid householdId,
            HouseholdController controller,
            ClaimsPrincipal user,
            CancellationToken cancellationToken) =>
                await controller.RevokeInvitationCode(
                    householdId,
                    user,
                    cancellationToken))
            .WithName("RevokeHouseholdInvitationCode")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        households.MapPut(
            "/{householdId:guid}/members/{targetUserId:guid}/role",
            async (
                Guid householdId,
                Guid targetUserId,
                ChangeMemberRoleRequestDTO request,
                HouseholdController controller,
                ClaimsPrincipal user,
                CancellationToken cancellationToken) =>
                    await controller.ChangeMemberRole(
                        householdId,
                        targetUserId,
                        request,
                        user,
                        cancellationToken))
            .WithName("ChangeHouseholdMemberRole")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        households.MapDelete(
            "/{householdId:guid}/members/{targetUserId:guid}",
            async (
                Guid householdId,
                Guid targetUserId,
                HouseholdController controller,
                ClaimsPrincipal user,
                CancellationToken cancellationToken) =>
                    await controller.RemoveMember(
                        householdId,
                        targetUserId,
                        user,
                        cancellationToken))
            .WithName("RemoveHouseholdMember")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        // Redeem a code for the authenticated user.
        households.MapPost("/memberships", async (
            HouseholdController controller,
            JoinHouseholdRequestDTO request,
            ClaimsPrincipal user,
            CancellationToken cancellationToken) =>
                await controller.Join(request, user, cancellationToken))
            .WithName("JoinHouseholdByInvitationCode")
            .Produces<JoinedHouseholdResponseDTO>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }
}

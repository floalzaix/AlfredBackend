/**
 * Route for the authentication of the user.
 * 
 * It is meant to give a token to the user with
 * special privileges "User" or "Admin".
 * 
 * This way with the given token in the header of the requests
 * the user can access routes depending on his privileges.
 * 
 * The auth uses JWT Bearer tokens (local validation, no
 * external auth server).
 */

//
//  Imports
//

using Backend.API.Controllers;
using Backend.API.DTOs;

using Microsoft.AspNetCore.Mvc;

using System.Security.Claims;

namespace Backend.API.Routes;

//
//  Class
//

public static class AuthRoutes
{
    public static void MapAuthRoutes(this IEndpointRouteBuilder mainRouter)
    {
        var authRouter = mainRouter.MapGroup("/auth");

        //
        //  Routes
        //

        authRouter.MapPost("/register", async (
            AuthController authController,
            RegisterRequestDTO registerRequestDTO
        ) =>
        {
            return await authController.Register(registerRequestDTO);
        })
        .Produces(StatusCodes.Status200OK)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status409Conflict);

        authRouter.MapPost("/login", async (
            AuthController authController,
            LoginRequestDTO loginRequestDTO,
            CancellationToken cancellationToken
        ) =>
        {
            return await authController.Login(loginRequestDTO, cancellationToken);
        })
        .Produces(StatusCodes.Status200OK)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status429TooManyRequests)
        .RequireRateLimiting("Authentication");

        authRouter.MapGet("/me/export", (AuthController controller, ClaimsPrincipal user, HttpResponse response,
            CancellationToken cancellationToken) => controller.ExportPersonalData(user, response, cancellationToken))
            .RequireAuthorization("User").Produces(StatusCodes.Status200OK, contentType: "application/json")
            .ProducesProblem(401).ProducesProblem(403).ProducesProblem(404);

        authRouter.MapPost("/logout", async (
            AuthController authController,
            ClaimsPrincipal claimsPrincipal
        ) =>
        {
            return await authController.Logout(claimsPrincipal);
        })
        .RequireAuthorization("User")
        .Produces(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden);

        authRouter.MapGet("/me", async (
            AuthController authController,
            ClaimsPrincipal claimsPrincipal
        ) =>
        {
            return await authController.Me(claimsPrincipal);
        })
        .RequireAuthorization("User")
        .Produces(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden);

        // AUTH-05
        authRouter.MapPatch("/me/username", async (
            AuthController authController,
            ClaimsPrincipal claimsPrincipal,
            UpdateUsernameRequestDTO request
        ) =>
        {
            return await authController.UpdateUsername(claimsPrincipal, request);
        })
        .RequireAuthorization("User")
        .Produces(StatusCodes.Status200OK)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status409Conflict);

        // AUTH-06: 403 when the current password is wrong.
        authRouter.MapPut("/me/password", async (
            AuthController authController,
            ClaimsPrincipal claimsPrincipal,
            ChangePasswordRequestDTO request
        ) =>
        {
            return await authController.ChangePassword(claimsPrincipal, request);
        })
        .RequireAuthorization("User")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden);

        // AUTH-07: 403 on wrong password, 409 when last admin of a household.
        authRouter.MapDelete("/me", async (
            AuthController authController,
            ClaimsPrincipal claimsPrincipal,
            [FromBody] DeleteAccountRequestDTO request
        ) =>
        {
            return await authController.DeleteAccount(claimsPrincipal, request);
        })
        .RequireAuthorization("User")
        .Produces(StatusCodes.Status204NoContent)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status409Conflict);
    }
}

using System.ComponentModel.DataAnnotations;

namespace Backend.API.DTOs;

public sealed class CreateHouseholdRequestDTO
{
    [Required(ErrorMessage = "Le nom du foyer est obligatoire.")]
    [StringLength(
        100,
        MinimumLength = 1,
        ErrorMessage = "Le nom du foyer doit contenir entre 1 et 100 caractères.")]
    public string Name { get; init; } = string.Empty;
}

public sealed class UpdateHouseholdRequestDTO
{
    [Required(ErrorMessage = "Le nom du foyer est obligatoire.")]
    [StringLength(
        100,
        MinimumLength = 1,
        ErrorMessage = "Le nom du foyer doit contenir entre 1 et 100 caractères.")]
    public string Name { get; init; } = string.Empty;
}

public sealed class JoinHouseholdRequestDTO
{
    [Required(ErrorMessage = "Le code d’invitation est requis.")]
    [RegularExpression(
        "^[A-Za-z2-9]{16}$",
        ErrorMessage = "Saisissez les 16 caractères du code d’invitation.")]
    public string InvitationCode { get; init; } = string.Empty;
}

public sealed record HouseholdCreatedResponseDTO(
    Guid Id,
    string Name,
    string? InvitationCode,
    DateTime CreatedAt,
    string Role);

public sealed record HouseholdListItemResponseDTO(
    Guid Id,
    string Name,
    DateTime CreatedAt,
    string Role);

public sealed record HouseholdMemberResponseDTO(
    Guid UserId,
    string Username,
    string Role);

public sealed class ChangeMemberRoleRequestDTO
{
    [Required(ErrorMessage = "Le rôle est requis.")]
    [RegularExpression(
        "^(Admin|Member)$",
        ErrorMessage = "Le rôle doit être Admin ou Member.")]
    public string Role { get; init; } = string.Empty;
}

public sealed record InvitationCodeResponseDTO(string InvitationCode);

public sealed record JoinedHouseholdResponseDTO(Guid HouseholdId);

//
//  Imports
//

using System.ComponentModel.DataAnnotations;

namespace Backend.API.DTOs;

//
//  DTO
//

/**
 * Meant to validate the input or create a new user.
 */
public class RegisterRequestDTO
{
    [Required(ErrorMessage = "Le nom d'utilisateur est requis !")]
    [MinLength(3, ErrorMessage = "Le nom d'utilisateur doit contenir au moins 3 caractères !")]
    [MaxLength(64, ErrorMessage = "Le nom ne doit pas dépasser 64 caractères.")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "L'email est requis !")]
    [EmailAddress(ErrorMessage = "L'email n'est pas valide !")]
    [MaxLength(256, ErrorMessage = "L’email ne doit pas dépasser 256 caractères.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Le mot de passe est requis !")]
    [MinLength(8, ErrorMessage = "Le mot de passe doit contenir au moins 8 caractères !")]
    [
        RegularExpression(
            @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[@$!%*?&])[A-Za-z\d@$!%*?&]{8,}$",
            ErrorMessage = "Le mot de passe doit contenir au moins une majuscule, " +
            "une minuscule, un chiffre et un caractère spécial !"
        )
    ]
    [MaxLength(128, ErrorMessage = "Le mot de passe ne doit pas dépasser 128 caractères.")]
    public string Password { get; set; } = string.Empty;
}

public class LoginRequestDTO
{
    [Required(ErrorMessage = "L'email est requis !")]
    [EmailAddress(ErrorMessage = "L'email n'est pas valide !")]
    [MaxLength(256, ErrorMessage = "L’email ne doit pas dépasser 256 caractères.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Le mot de passe est requis !")]
    [MaxLength(128, ErrorMessage = "Le mot de passe ne doit pas dépasser 128 caractères.")]
    public string Password { get; set; } = string.Empty;
}

/**
 * AUTH-05: body of PATCH /auth/me/username.
 */
public class UpdateUsernameRequestDTO
{
    [Required(ErrorMessage = "Le nom d'utilisateur est requis !")]
    [MinLength(3, ErrorMessage = "Le nom d'utilisateur doit contenir au moins 3 caractères !")]
    [MaxLength(64, ErrorMessage = "Le nom d'utilisateur ne doit pas dépasser 64 caractères !")]
    public string Username { get; set; } = string.Empty;
}

/**
 * AUTH-06: body of PUT /auth/me/password.
 *
 * The new password follows the same rules as on register.
 */
public class ChangePasswordRequestDTO
{
    [Required(ErrorMessage = "Le mot de passe actuel est requis !")]
    [MaxLength(128, ErrorMessage = "Le mot de passe ne doit pas dépasser 128 caractères.")]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Le nouveau mot de passe est requis !")]
    [MinLength(8, ErrorMessage = "Le nouveau mot de passe doit contenir au moins 8 caractères !")]
    [
        RegularExpression(
            @"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[@$!%*?&])[A-Za-z\d@$!%*?&]{8,}$",
            ErrorMessage = "Le nouveau mot de passe doit contenir au moins une majuscule, " +
            "une minuscule, un chiffre et un caractère spécial !"
        )
    ]
    [MaxLength(128, ErrorMessage = "Le mot de passe ne doit pas dépasser 128 caractères.")]
    public string NewPassword { get; set; } = string.Empty;
}

/**
 * AUTH-07: body of DELETE /auth/me (password confirmation).
 */
public class DeleteAccountRequestDTO
{
    [Required(ErrorMessage = "Le mot de passe est requis pour confirmer !")]
    [MaxLength(128, ErrorMessage = "Le mot de passe ne doit pas dépasser 128 caractères.")]
    public string Password { get; set; } = string.Empty;
}

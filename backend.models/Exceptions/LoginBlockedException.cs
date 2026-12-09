namespace Backend.Models.Exceptions;

public sealed class LoginBlockedException(int retryAfterSeconds)
    : AppException($"Trop de tentatives de connexion. Réessayez dans {retryAfterSeconds} secondes.", 429, "Connexion temporairement bloquée")
{
    public int RetryAfterSeconds { get; } = retryAfterSeconds;
}

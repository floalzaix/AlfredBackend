using System.ComponentModel.DataAnnotations;

namespace Backend.API;

/** Additional per-process IP protection for unknown accounts and malformed requests. */
public sealed class AuthRateLimitConfig
{
    [Range(1, 100000)]
    public int PermitLimit { get; set; } = 30;
    [Range(1, 3600)]
    public int WindowSeconds { get; set; } = 60;
}

using System.ComponentModel.DataAnnotations;

namespace Backend.API.DTOs;

public sealed class NotificationQueryDTO
{
    [Range(0, 100000, ErrorMessage = "Le décalage doit être compris entre 0 et 100000.")]
    public int? Offset { get; set; }
}

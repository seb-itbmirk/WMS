
using System.ComponentModel.DataAnnotations;

namespace WMS.API.DTOs.Dispatches;

public class UpdateDispatchStatusDto
{
    [Required]
    [RegularExpression(
        "^(READY|DISPATCHED|IN_TRANSIT|DELIVERED|CANCELLED)$",
        ErrorMessage = "Invalid dispatch status."
    )]
    public string Status { get; set; } = null!;

    [MaxLength(1000)]
    public string? Remarks { get; set; }

    [MaxLength(100)]
    public string? TrackingNumber { get; set; }
}

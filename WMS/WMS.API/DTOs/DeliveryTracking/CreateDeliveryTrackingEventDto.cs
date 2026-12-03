
using System.ComponentModel.DataAnnotations;

namespace WMS.API.DTOs.DeliveryTracking;

public class CreateDeliveryTrackingEventDto
{
    [Required]
    [RegularExpression(
        "^(DISPATCHED|IN_TRANSIT|OUT_FOR_DELIVERY|DELIVERED|DELIVERY_FAILED)$",
        ErrorMessage = "Invalid delivery tracking status."
    )]
    public string Status { get; set; } = null!;

    [MaxLength(250)]
    public string? Location { get; set; }

    [MaxLength(1000)]
    public string? Description { get; set; }

    public DateTime? EventAt { get; set; }

    [Range(1, long.MaxValue)]
    public long? RecordedBy { get; set; }
}

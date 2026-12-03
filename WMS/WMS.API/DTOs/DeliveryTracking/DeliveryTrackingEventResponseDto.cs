
using System;

namespace WMS.API.DTOs.DeliveryTracking;

public class DeliveryTrackingEventResponseDto
{
    public long DeliveryTrackingEventId { get; set; }

    public long DispatchId { get; set; }

    public string DispatchNumber { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string? Location { get; set; }

    public string? Description { get; set; }

    public DateTime EventAt { get; set; }

    public long? RecordedBy { get; set; }

    public string? RecordedByName { get; set; }

    public DateTime CreatedAt { get; set; }
}

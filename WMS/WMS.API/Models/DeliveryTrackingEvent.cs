
using System;

namespace WMS.API.Models;

public partial class DeliveryTrackingEvent
{
    public long DeliveryTrackingEventId { get; set; }

    public long DispatchId { get; set; }

    public string Status { get; set; } = null!;

    public string? Location { get; set; }

    public string? Description { get; set; }

    public DateTime EventAt { get; set; }

    public long? RecordedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual Dispatch Dispatch { get; set; } = null!;

    public virtual AppUser? RecordedByNavigation { get; set; }
}

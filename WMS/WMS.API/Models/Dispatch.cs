
using System;

namespace WMS.API.Models;

public partial class Dispatch
{
    public long DispatchId { get; set; }

    public string DispatchNumber { get; set; } = null!;

    public long PackingTaskId { get; set; }

    public string Status { get; set; } = "PENDING";
    // PENDING, READY, DISPATCHED, IN_TRANSIT, DELIVERED, CANCELLED

    public string? CarrierName { get; set; }

    public string? TrackingNumber { get; set; }

    public string? VehicleNumber { get; set; }

    public string? DriverName { get; set; }

    public string? DriverContactNumber { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? DispatchedAt { get; set; }

    public DateTime? DeliveredAt { get; set; }

    public long? DispatchedBy { get; set; }

    public string? Remarks { get; set; }

    public virtual PackingTask PackingTask { get; set; } = null!;

    public virtual AppUser? DispatchedByNavigation { get; set; }
}

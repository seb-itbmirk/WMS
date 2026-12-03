
using System;

namespace WMS.API.DTOs.Dispatches;

public class DispatchResponseDto
{
    public long DispatchId { get; set; }

    public string DispatchNumber { get; set; } = null!;

    public long PackingTaskId { get; set; }

    public string PackingTaskNumber { get; set; } = null!;

    public long PickingTaskId { get; set; }

    public string PickingTaskNumber { get; set; } = null!;

    public long SalesOrderId { get; set; }

    public string SalesOrderNumber { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string? CarrierName { get; set; }

    public string? TrackingNumber { get; set; }

    public string? VehicleNumber { get; set; }

    public string? DriverName { get; set; }

    public string? DriverContactNumber { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? DispatchedAt { get; set; }

    public DateTime? DeliveredAt { get; set; }

    public long? DispatchedBy { get; set; }

    public string? DispatchedByName { get; set; }

    public string? Remarks { get; set; }
}

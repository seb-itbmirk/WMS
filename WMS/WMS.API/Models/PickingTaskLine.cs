
using System;

namespace WMS.API.Models;

public partial class PickingTaskLine
{
    public long PickingTaskLineId { get; set; }

    public long PickingTaskId { get; set; }

    public long ReservationId { get; set; }

    public long SalesOrderLineId { get; set; }

    public decimal QuantityToPick { get; set; }

    public decimal QuantityPicked { get; set; }

    // PENDING, PICKED, SHORT
    public string Status { get; set; } = "PENDING";

    public DateTime? PickedAt { get; set; }

    public long? PickedBy { get; set; }

    public string? Remarks { get; set; }

    public virtual PickingTask PickingTask { get; set; } = null!;

    public virtual InventoryReservation Reservation { get; set; } = null!;

    public virtual SalesOrderLine SalesOrderLine { get; set; } = null!;

    public virtual AppUser? PickedByNavigation { get; set; }
}

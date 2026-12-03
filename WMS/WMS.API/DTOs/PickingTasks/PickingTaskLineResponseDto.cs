
using System;

namespace WMS.API.DTOs.PickingTasks;

public class PickingTaskLineResponseDto
{
    public long PickingTaskLineId { get; set; }

    public long ReservationId { get; set; }

    public long SalesOrderLineId { get; set; }

    public long ItemId { get; set; }

    public string ItemCode { get; set; } = null!;

    public string ItemName { get; set; } = null!;

    public long LotId { get; set; }

    public string BatchCode { get; set; } = null!;

    public long BinId { get; set; }

    public string BinCode { get; set; } = null!;

    public decimal QuantityToPick { get; set; }

    public decimal QuantityPicked { get; set; }

    public decimal RemainingQuantity =>
        QuantityToPick - QuantityPicked;

    public string Status { get; set; } = null!;

    public DateTime? PickedAt { get; set; }

    public long? PickedBy { get; set; }

    public string? Remarks { get; set; }
}

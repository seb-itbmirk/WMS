
using System;
using System.Collections.Generic;

namespace WMS.API.DTOs.PickingTasks;

public class PickingTaskResponseDto
{
    public long PickingTaskId { get; set; }

    public string PickingTaskNumber { get; set; } = null!;

    public long SalesOrderId { get; set; }

    public string SalesOrderNumber { get; set; } = null!;

    public long? AssignedTo { get; set; }

    public string Status { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public string? Remarks { get; set; }

    public int TotalLines { get; set; }

    public decimal TotalQuantityToPick { get; set; }

    public decimal TotalQuantityPicked { get; set; }

    public List<PickingTaskLineResponseDto> Lines { get; set; } = new();
}

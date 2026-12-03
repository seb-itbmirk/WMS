using System;
using System.Collections.Generic;

namespace WMS.API.DTOs.PackingTasks
{
    public class PackingTaskResponseDto
    {
        public long PackingTaskId { get; set; }

        public string PackingTaskNumber { get; set; } = null!;

        public long PickingTaskId { get; set; }

        public string PickingTaskNumber { get; set; } = null!;

        public long SalesOrderId { get; set; }

        public string SalesOrderNumber { get; set; } = null!;

        public string Status { get; set; } = null!;

        public DateTime CreatedAt { get; set; }

        public DateTime? StartedAt { get; set; }

        public DateTime? CompletedAt { get; set; }

        public long? PackedBy { get; set; }

        public string? PackedByName { get; set; }

        public string? Remarks { get; set; }

        public int TotalPackageLines { get; set; }

        public int CompletedPackageLines { get; set; }

        public decimal TotalQuantityToPack { get; set; }

        public decimal TotalQuantityPacked { get; set; }

        public decimal RemainingQuantity { get; set; }

        public List<PackingTaskLineResponseDto> Lines { get; set; } = new();
    }
}
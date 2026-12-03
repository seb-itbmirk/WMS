namespace WMS.API.DTOs.PackingTasks
{
    public class PackingTaskLineResponseDto
    {
        public long PackingTaskLineId { get; set; }

        public long PickingTaskLineId { get; set; }

        public long ItemId { get; set; }
        public string ItemCode { get; set; } = null!;
        public string ItemName { get; set; } = null!;

        public long LotId { get; set; }
        public string BatchCode { get; set; } = null!;

        public long BinId { get; set; }
        public string BinCode { get; set; } = null!;

        public string PackageNumber { get; set; } = null!;

        public decimal QuantityToPack { get; set; }
        public decimal QuantityPacked { get; set; }
        public decimal RemainingQuantity { get; set; }

        public string Status { get; set; } = null!;

        public DateTime? PackedAt { get; set; }

        public long? PackedBy { get; set; }

        public string? Remarks { get; set; }
    }
}
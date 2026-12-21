
namespace WMS.API.DTOs.GoodsReceipts
{
    public class CreateGoodsReceiptLineDto
    {
        public long ItemId { get; set; }

        // Retained for backward compatibility.
        // The receiving controller will later support
        // creating a lot when this is not supplied.
        public long LotId { get; set; }

        public long? PoLineId { get; set; }

        public decimal ReceivedQuantity { get; set; }

        public long UomId { get; set; }

        public long? ReceivingBinId { get; set; }

        // Supplier batch / lot information.
        public string? BatchCode { get; set; }

        public string? SupplierBatchCode { get; set; }

        public DateOnly? ManufactureDate { get; set; }

        public DateOnly? ExpiryDate { get; set; }

        // Defaults to PENDING.
        // The receiving controller will enforce QC rules.
        public string InspectionStatus { get; set; } = "PENDING";

        public string? Remarks { get; set; }
    }
}

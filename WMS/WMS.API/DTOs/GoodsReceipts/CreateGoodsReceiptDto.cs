
namespace WMS.API.DTOs.GoodsReceipts
{
    public class CreateGoodsReceiptDto
    {
        public string ReceiptNumber { get; set; } = null!;

        public long? PurchaseOrderId { get; set; }

        public long WarehouseId { get; set; }

        public DateTime? ReceiptDate { get; set; }

        // Supplier delivery note or ASN reference.
        // Stored in the existing DeliveryReference database column.
        public string? DeliveryReference { get; set; }

        // Explicit ASN field for frontend/API compatibility.
        // The controller will map this to DeliveryReference.
        public string? AsnNumber { get; set; }

        public long? ReceivingBinId { get; set; }

        public List<CreateGoodsReceiptLineDto> Lines { get; set; } = new();
    }
}

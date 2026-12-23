
using System.ComponentModel.DataAnnotations;

namespace WMS.API.DTOs.PurchaseOrders
{
    public class CreatePurchaseOrderDto
    {
        [Required]
        public string PoNumber { get; set; } = string.Empty;

        [Required]
        public long SupplierId { get; set; }

        [Required]
        [Range(1, long.MaxValue)]
        public long WarehouseId { get; set; }

        [Required]
        public DateOnly OrderDate { get; set; }

        public DateOnly? ExpectedDeliveryDate { get; set; }

        [Required]
        [MinLength(1)]
        public List<CreatePurchaseOrderLineDto> Lines { get; set; } = new();
    }

    public class CreatePurchaseOrderLineDto
    {
        public long ItemId { get; set; }

        public decimal OrderedQuantity { get; set; }

        public long UomId { get; set; }

        public decimal? UnitCost { get; set; }
    }
}

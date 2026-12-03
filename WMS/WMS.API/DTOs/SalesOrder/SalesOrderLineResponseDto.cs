
namespace WMS.API.DTOs.SalesOrders;

public class SalesOrderLineResponseDto
{
    public long SalesOrderLineId { get; set; }

    public long ItemId { get; set; }

    public string ItemCode { get; set; } = string.Empty;

    public string ItemName { get; set; } = string.Empty;

    public decimal OrderedQuantity { get; set; }

    public long UomId { get; set; }

    public string UomCode { get; set; } = string.Empty;

    public string UomName { get; set; } = string.Empty;

    public string? Remarks { get; set; }
}

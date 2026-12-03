
namespace WMS.API.DTOs.SalesOrders;

public class CreateSalesOrderLineDto
{
    public long ItemId { get; set; }

    public decimal OrderedQuantity { get; set; }

    public long UomId { get; set; }

    public string? Remarks { get; set; }
}

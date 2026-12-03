
using System;

namespace WMS.API.Models;

public partial class SalesOrderLine
{
    public long SalesOrderLineId { get; set; }

    public long SalesOrderId { get; set; }

    public long ItemId { get; set; }

    public decimal OrderedQuantity { get; set; }

    public long UomId { get; set; }

    public string? Remarks { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual SalesOrder SalesOrder { get; set; } = null!;

    public virtual Item Item { get; set; } = null!;

    public virtual UnitsOfMeasure Uom { get; set; } = null!;
}

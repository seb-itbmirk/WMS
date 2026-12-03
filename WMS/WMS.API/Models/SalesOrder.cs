
using System;
using System.Collections.Generic;

namespace WMS.API.Models;

public partial class SalesOrder
{
    public long SalesOrderId { get; set; }

    public string SalesOrderNumber { get; set; } = null!;

    public long CustomerId { get; set; }

    public long WarehouseId { get; set; }

    public DateOnly OrderDate { get; set; }

    public DateOnly? RequestedDeliveryDate { get; set; }

    public string Status { get; set; } = "DRAFT";

    public string? Remarks { get; set; }

    public long? CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    // Navigation properties

    public virtual Customer Customer { get; set; } = null!;

    public virtual Warehouse Warehouse { get; set; } = null!;

    public virtual AppUser? CreatedByNavigation { get; set; }

    public virtual ICollection<SalesOrderLine> SalesOrderLines { get; set; }
        = new List<SalesOrderLine>();
}

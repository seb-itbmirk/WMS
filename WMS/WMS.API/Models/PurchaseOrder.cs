
using System;
using System.Collections.Generic;

namespace WMS.API.Models;

public partial class PurchaseOrder
{
    public long PurchaseOrderId { get; set; }

    public string PoNumber { get; set; } = null!;

    public long SupplierId { get; set; }

    // Required destination warehouse
    public long WarehouseId { get; set; }

    public DateOnly OrderDate { get; set; }

    public DateOnly? ExpectedDeliveryDate { get; set; }

    public string Status { get; set; } = null!;

    public long? CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    // Approval workflow fields
    public DateTime? SubmittedAt { get; set; }

    public long? ApprovedBy { get; set; }

    public DateTime? ApprovedAt { get; set; }

    public long? RejectedBy { get; set; }

    public DateTime? RejectedAt { get; set; }

    public string? RejectionReason { get; set; }

    // Receiving cycle tracking
    public int ReceivingCycle { get; set; } = 1;

    // Navigation properties
    public virtual AppUser? CreatedByNavigation { get; set; }

    public virtual Supplier Supplier { get; set; } = null!;

    public virtual Warehouse Warehouse { get; set; } = null!;

    public virtual ICollection<GoodsReceipt> GoodsReceipts { get; set; }
        = new List<GoodsReceipt>();

    public virtual ICollection<PurchaseOrderLine> PurchaseOrderLines { get; set; }
        = new List<PurchaseOrderLine>();

    public virtual ICollection<PurchaseOrderReactivationRequest>
        ReactivationRequests
    { get; set; }
        = new List<PurchaseOrderReactivationRequest>();
}

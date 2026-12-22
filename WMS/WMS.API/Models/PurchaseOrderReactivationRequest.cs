
namespace WMS.API.Models;

public partial class PurchaseOrderReactivationRequest
{
    public long RequestId { get; set; }

    public long PurchaseOrderId { get; set; }

    public int FromCycle { get; set; }

    public int ToCycle { get; set; }

    public long RequestedBy { get; set; }

    public DateTime RequestedAt { get; set; }

    public string Reason { get; set; } = null!;

    public string Status { get; set; } = "PENDING";

    public long? DecidedBy { get; set; }

    public DateTime? DecidedAt { get; set; }

    public string? DecisionRemarks { get; set; }

    // Navigation properties

    public virtual PurchaseOrder PurchaseOrder { get; set; } = null!;

    public virtual AppUser RequestedByNavigation { get; set; } = null!;

    public virtual AppUser? DecidedByNavigation { get; set; }
}

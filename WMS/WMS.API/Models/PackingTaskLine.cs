
using System;

namespace WMS.API.Models;

public partial class PackingTaskLine
{
    public long PackingTaskLineId { get; set; }

    public long PackingTaskId { get; set; }

    public long PickingTaskLineId { get; set; }

    // Carton, box, pallet, or package reference.
    public string PackageNumber { get; set; } = null!;

    // Quantity physically packed.
    public decimal QuantityToPack { get; set; }

    public decimal QuantityPacked { get; set; }

    // PENDING, PACKED, SHORT
    public string Status { get; set; } = "PENDING";

    public DateTime? PackedAt { get; set; }

    public long? PackedBy { get; set; }

    public string? Remarks { get; set; }

    public virtual PackingTask PackingTask { get; set; } = null!;

    public virtual PickingTaskLine PickingTaskLine { get; set; } = null!;

    public virtual AppUser? PackedByNavigation { get; set; }
}

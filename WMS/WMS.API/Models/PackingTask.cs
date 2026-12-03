
using System;
using System.Collections.Generic;

namespace WMS.API.Models;

public partial class PackingTask
{
    public long PackingTaskId { get; set; }

    public string PackingTaskNumber { get; set; } = null!;

    public long PickingTaskId { get; set; }

    // PENDING, IN_PROGRESS, COMPLETED, CANCELLED
    public string Status { get; set; } = "PENDING";

    public DateTime CreatedAt { get; set; }

    public DateTime? StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public long? PackedBy { get; set; }

    public string? Remarks { get; set; }

    public virtual PickingTask PickingTask { get; set; } = null!;

    public virtual AppUser? PackedByNavigation { get; set; }

    public virtual ICollection<PackingTaskLine> PackingTaskLines { get; set; }
        = new List<PackingTaskLine>();
}

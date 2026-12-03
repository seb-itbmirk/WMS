
using System;
using System.Collections.Generic;

namespace WMS.API.Models;

public partial class PickingTask
{
    public long PickingTaskId { get; set; }

    public string PickingTaskNumber { get; set; } = null!;

    public long SalesOrderId { get; set; }

    public long? AssignedTo { get; set; }

    // PENDING, IN_PROGRESS, COMPLETED, CANCELLED
    public string Status { get; set; } = "PENDING";

    public DateTime CreatedAt { get; set; }

    public DateTime? StartedAt { get; set; }

    public DateTime? CompletedAt { get; set; }

    public string? Remarks { get; set; }

    public virtual SalesOrder SalesOrder { get; set; } = null!;

    public virtual AppUser? AssignedToNavigation { get; set; }

    public virtual ICollection<PickingTaskLine> PickingTaskLines { get; set; }
        = new List<PickingTaskLine>();
}

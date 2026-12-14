using System.Text.Json.Serialization;

namespace WMS.API.Models;

public class WarehouseProcess
{
    public long ProcessId { get; set; }
    public string ProcessCode { get; set; } = null!;
    public string ProcessName { get; set; } = null!;
    public string? Description { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; }

    [JsonIgnore]
    public virtual ICollection<WarehouseProcessAssignment> WarehouseAssignments { get; set; }
        = new List<WarehouseProcessAssignment>();
}
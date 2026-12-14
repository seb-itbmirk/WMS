using System.Text.Json.Serialization;

namespace WMS.API.Models;

public class WarehouseProcessAssignment
{
    public long WarehouseId { get; set; }
    public long ProcessId { get; set; }
    public DateTime CreatedAt { get; set; }

    [JsonIgnore]
    public virtual Warehouse Warehouse { get; set; } = null!;

    public virtual WarehouseProcess Process { get; set; } = null!;
}
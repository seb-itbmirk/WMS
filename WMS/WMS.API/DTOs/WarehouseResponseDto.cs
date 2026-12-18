
namespace WMS.API.DTOs;

public class WarehouseResponseDto
{
    public long WarehouseId { get; set; }
    public string WarehouseCode { get; set; } = string.Empty;
    public string WarehouseName { get; set; } = string.Empty;
    public string? City { get; set; }
    public string? Address { get; set; }
    public bool IsActive { get; set; }

    public List<WarehouseProcessAssignmentResponseDto>
        WarehouseProcessAssignments
    { get; set; } = new();
}

public class WarehouseProcessAssignmentResponseDto
{
    public long WarehouseId { get; set; }
    public long ProcessId { get; set; }

    public WarehouseProcessResponseDto? Process { get; set; }
}

public class WarehouseProcessResponseDto
{
    public long ProcessId { get; set; }
    public string ProcessCode { get; set; } = string.Empty;
    public string ProcessName { get; set; } = string.Empty;
    public string? Description { get; set; }
}

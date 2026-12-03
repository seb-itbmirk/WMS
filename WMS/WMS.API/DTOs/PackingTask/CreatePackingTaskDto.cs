
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace WMS.API.DTOs.PackingTasks;

public class CreatePackingTaskDto
{
    [Range(1, long.MaxValue)]
    public long? PackedBy { get; set; }

    [MaxLength(500)]
    public string? Remarks { get; set; }

    [Required]
    [MinLength(1)]
    public List<CreatePackingTaskLineDto> Lines { get; set; } = new();
}

public class CreatePackingTaskLineDto
{
    [Range(1, long.MaxValue)]
    public long PickingTaskLineId { get; set; }

    [Required]
    [MaxLength(100)]
    public string PackageNumber { get; set; } = null!;

    [Range(typeof(decimal), "0.000001", "999999999999")]
    public decimal QuantityToPack { get; set; }

    [MaxLength(500)]
    public string? Remarks { get; set; }
}

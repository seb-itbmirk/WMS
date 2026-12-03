
using System.ComponentModel.DataAnnotations;

namespace WMS.API.DTOs.PickingTasks;

public class CreatePickingTaskDto
{
    [Range(1, long.MaxValue)]
    public long? AssignedTo { get; set; }

    [MaxLength(500)]
    public string? Remarks { get; set; }
}


using System.ComponentModel.DataAnnotations;

namespace WMS.API.DTOs.PickingTasks;

public class ConfirmPickingDto
{
    [Range(typeof(decimal), "0.000001", "999999999999")]
    public decimal QuantityPicked { get; set; }

    [MaxLength(500)]
    public string? Remarks { get; set; }
}

using System.ComponentModel.DataAnnotations;

namespace WMS.API.DTOs.PackingTasks
{
    public class ConfirmPackingDto
    {
        [Range(typeof(decimal), "0.000001", "999999999999")]
        public decimal QuantityPacked { get; set; }

        [MaxLength(500)]
        public string? Remarks { get; set; }
    }
}
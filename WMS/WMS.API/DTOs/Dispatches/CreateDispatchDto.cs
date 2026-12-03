
using System.ComponentModel.DataAnnotations;

namespace WMS.API.DTOs.Dispatches;

public class CreateDispatchDto
{
    [Range(1, long.MaxValue)]
    public long? DispatchedBy { get; set; }

    [MaxLength(150)]
    public string? CarrierName { get; set; }

    [MaxLength(100)]
    public string? TrackingNumber { get; set; }

    [MaxLength(50)]
    public string? VehicleNumber { get; set; }

    [MaxLength(150)]
    public string? DriverName { get; set; }

    [MaxLength(50)]
    public string? DriverContactNumber { get; set; }

    [MaxLength(1000)]
    public string? Remarks { get; set; }
}


using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace WMS.API.DTOs.SalesOrders;

public class CreateSalesOrderDto
{
    [Required]
    public long CustomerId { get; set; }

    [Required]
    public long WarehouseId { get; set; }

    public DateOnly OrderDate { get; set; } = DateOnly.FromDateTime(DateTime.Today);

    public DateOnly? RequestedDeliveryDate { get; set; }

    public string? Remarks { get; set; }

    [Required]
    [MinLength(1, ErrorMessage = "A sales order must contain at least one item.")]
    public List<CreateSalesOrderLineDto> Lines { get; set; } = new();
}

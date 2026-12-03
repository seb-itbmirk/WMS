
using System;
using System.Collections.Generic;

namespace WMS.API.DTOs.SalesOrders;

public class SalesOrderResponseDto
{
    public long SalesOrderId { get; set; }

    public string SalesOrderNumber { get; set; } = string.Empty;

    public long CustomerId { get; set; }

    public string CustomerCode { get; set; } = string.Empty;

    public string CustomerName { get; set; } = string.Empty;

    public long WarehouseId { get; set; }

    public string WarehouseCode { get; set; } = string.Empty;

    public string WarehouseName { get; set; } = string.Empty;

    public DateOnly OrderDate { get; set; }

    public DateOnly? RequestedDeliveryDate { get; set; }

    public string Status { get; set; } = string.Empty;

    public string? Remarks { get; set; }

    public long? CreatedBy { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }

    public List<SalesOrderLineResponseDto> Lines { get; set; } = new();
}

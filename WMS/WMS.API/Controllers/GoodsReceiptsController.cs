using WMS.API.Services;
using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;
using WMS.API.DTOs.GoodsReceipts;
using WMS.API.Models;
using Npgsql;

namespace WMS.API.Controllers
{
    [Route("api/goods-receipts")]
    [ApiController]
    [Authorize]
    public class GoodsReceiptsController : ControllerBase
    {
        private readonly WmsDbContext _context;
        private readonly InventoryPostingService _inventoryPostingService;
        private readonly WarehouseProcessService _warehouseProcessService;

        public GoodsReceiptsController(
            WmsDbContext context,
            InventoryPostingService inventoryPostingService,
            WarehouseProcessService warehouseProcessService)
        {
            _context = context;
            _inventoryPostingService = inventoryPostingService;
            _warehouseProcessService = warehouseProcessService;
        }

        private long? GetCurrentUserId()
        {
            var userId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            return long.TryParse(userId, out var id)
                ? id
                : null;
        }

        private async Task<List<long>> GetAccessibleWarehouseIdsAsync()
        {
            var userId = GetCurrentUserId();

            if (!userId.HasValue)
                return new List<long>();

            return await _context.Database
                .SqlQuery<long>($"""
                    SELECT warehouse_id AS "Value"
                    FROM user_warehouse_access
                    WHERE user_id = {userId.Value}
                    """)
                .ToListAsync();
        }

        private async Task<bool> HasWarehouseAccessAsync(
            long warehouseId)
        {
            var userId = GetCurrentUserId();

            if (!userId.HasValue)
                return false;

            return await _context.Database
                .SqlQuery<bool>($"""
                    SELECT EXISTS (
                        SELECT 1
                        FROM user_warehouse_access
                        WHERE user_id = {userId.Value}
                          AND warehouse_id = {warehouseId}
                    ) AS "Value"
                    """)
                .SingleAsync();
        }

        private async Task<bool> WarehouseSupportsProcessAsync(
            long warehouseId,
            string processCode)
        {
            return await _context.WarehouseProcessAssignments
                .AnyAsync(a =>
                    a.WarehouseId == warehouseId &&
                    a.Process.ProcessCode == processCode &&
                    a.Process.IsActive);
        }

        [HttpGet]
        [Authorize(Policy = "Permission:receiving.view")]
        public async Task<IActionResult> GetAll()
        {
            var warehouseIds =
                await GetAccessibleWarehouseIdsAsync();

            var receipts = await _context.GoodsReceipts
                .AsNoTracking()
                .Where(r => warehouseIds.Contains(r.WarehouseId))
                .OrderByDescending(r => r.ReceiptDate)
                .Select(r => new
                {
                    r.ReceiptId,
                    r.ReceiptNumber,
                    r.PurchaseOrderId,
                    PoNumber = r.PurchaseOrder != null
                        ? r.PurchaseOrder.PoNumber
                        : null,
                    r.WarehouseId,
                    WarehouseName = r.Warehouse.WarehouseName,
                    r.ReceiptDate,
                    r.DeliveryReference,
                    r.Status,
                    Lines = r.GoodsReceiptLines.Select(l => new
                    {
                        l.ReceiptLineId,
                        l.ItemId,
                        ItemCode = l.Item.ItemCode,
                        ItemName = l.Item.ItemName,
                        l.LotId,
                        BatchCode = l.Lot.BatchCode,
                        l.ReceivedQuantity,
                        l.UomId,
                        UomCode = l.Uom.UomCode,
                        l.InspectionStatus,
                        l.PoLineId,
                        l.ReceivingBinId
                    }).ToList()
                })
                .ToListAsync();

            return Ok(receipts);
        }

        [HttpGet("{id:long}")]
        [Authorize(Policy = "Permission:receiving.view")]
        public async Task<IActionResult> GetById(long id)
        {
            var warehouseIds =
                await GetAccessibleWarehouseIdsAsync();

            var receipt = await _context.GoodsReceipts
                .AsNoTracking()
                .Where(r =>
                    r.ReceiptId == id &&
                    warehouseIds.Contains(r.WarehouseId))
                .Select(r => new
                {
                    r.ReceiptId,
                    r.ReceiptNumber,
                    r.PurchaseOrderId,
                    PoNumber = r.PurchaseOrder != null
                        ? r.PurchaseOrder.PoNumber
                        : null,
                    r.WarehouseId,
                    WarehouseName = r.Warehouse.WarehouseName,
                    r.ReceiptDate,
                    r.DeliveryReference,
                    r.Status,
                    r.ReceivedBy,
                    Lines = r.GoodsReceiptLines.Select(l => new
                    {
                        l.ReceiptLineId,
                        l.ItemId,
                        ItemCode = l.Item.ItemCode,
                        ItemName = l.Item.ItemName,
                        l.LotId,
                        BatchCode = l.Lot.BatchCode,
                        l.ReceivedQuantity,
                        l.UomId,
                        UomCode = l.Uom.UomCode,
                        l.InspectionStatus,
                        l.PoLineId,
                        l.ReceivingBinId
                    }).ToList()
                })
                .FirstOrDefaultAsync();

            if (receipt == null)
            {
                return NotFound(new
                {
                    message = "Goods receipt not found."
                });
            }

            return Ok(receipt);
        }

        [HttpPost]
        [Authorize(Policy = "Permission:receiving.manage")]
        public async Task<IActionResult> Create(
            [FromBody] CreateGoodsReceiptDto dto)
        {
            if (dto == null)
            {
                return BadRequest(new
                {
                    message = "Goods receipt details are required."
                });
            }

            var currentUserId = GetCurrentUserId();

            if (!currentUserId.HasValue)
            {
                return Unauthorized(new
                {
                    message = "Unable to identify the authenticated user."
                });
            }

            if (string.IsNullOrWhiteSpace(dto.ReceiptNumber))
            {
                return BadRequest(new
                {
                    message = "Receipt number is required."
                });
            }

            if (dto.WarehouseId <= 0)
            {
                return BadRequest(new
                {
                    message = "A valid warehouse is required."
                });
            }

            if (dto.Lines == null || dto.Lines.Count == 0)
            {
                return BadRequest(new
                {
                    message = "At least one receipt line is required."
                });
            }

            var hasWarehouseAccess =
                await HasWarehouseAccessAsync(dto.WarehouseId);

            if (!hasWarehouseAccess)
            {
                return NotFound(new
                {
                    message = "Warehouse not found."
                });
            }

            if (!await _warehouseProcessService.WarehouseSupportsProcessAsync(
                dto.WarehouseId,
                "RECEIVING"))
            {
                return Conflict(new
                {
                    message = "Receiving is not enabled for this warehouse."
                });
            }

            var receiptNumber = dto.ReceiptNumber.Trim();

            var deliveryReference = dto.DeliveryReference?.Trim();
            var asnNumber = dto.AsnNumber?.Trim();

            if (!string.IsNullOrWhiteSpace(deliveryReference) &&
                !string.IsNullOrWhiteSpace(asnNumber) &&
                !string.Equals(
                    deliveryReference,
                    asnNumber,
                    StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new
                {
                    message = "DeliveryReference and AsnNumber cannot contain different values."
                });
            }

            if (!string.IsNullOrWhiteSpace(asnNumber) &&
                !dto.PurchaseOrderId.HasValue)
            {
                return BadRequest(new
                {
                    message = "A purchase order is required when an ASN number is provided."
                });
            }

            deliveryReference = !string.IsNullOrWhiteSpace(asnNumber)
                ? asnNumber
                : deliveryReference;

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable);

            try
            {
                var receiptExists = await _context.GoodsReceipts
                    .AnyAsync(r => r.ReceiptNumber == receiptNumber);

                if (receiptExists)
                {
                    return Conflict(new
                    {
                        message = "Receipt number already exists."
                    });
                }

                if (!string.IsNullOrWhiteSpace(asnNumber) &&
                    dto.PurchaseOrderId.HasValue)
                {
                    var asnExists = await _context.GoodsReceipts
                        .AnyAsync(r =>
                            r.PurchaseOrderId == dto.PurchaseOrderId.Value &&
                            r.DeliveryReference == asnNumber);

                    if (asnExists)
                    {
                        return Conflict(new
                        {
                            message = "This ASN number has already been used for this purchase order."
                        });
                    }
                }

                var warehouse = await _context.Warehouses
                    .FirstOrDefaultAsync(w =>
                        w.WarehouseId == dto.WarehouseId &&
                        w.IsActive);

                if (warehouse == null)
                {
                    return BadRequest(new
                    {
                        message = "Warehouse does not exist or is inactive."
                    });
                }

                var receivingCycle = 1;

                if (dto.PurchaseOrderId.HasValue)
                {
                    var purchaseOrder = await _context.PurchaseOrders
                        .FirstOrDefaultAsync(p =>
                            p.PurchaseOrderId == dto.PurchaseOrderId.Value);

                    if (purchaseOrder == null)
                    {
                        return BadRequest(new
                        {
                            message = "Purchase order does not exist."
                        });
                    }

                    if (purchaseOrder.Status != "OPEN" &&
                        purchaseOrder.Status != "PARTIALLY_RECEIVED")
                    {
                        return BadRequest(new
                        {
                            message = $"Goods receipts can only be created against OPEN or PARTIALLY_RECEIVED purchase orders. Current status: {purchaseOrder.Status}."
                        });
                    }

                    // Every GRN is permanently associated with the PO cycle
                    // that was active when the GRN was created.
                    receivingCycle = purchaseOrder.ReceivingCycle;
                }

                var receipt = new GoodsReceipt
                {
                    ReceiptNumber = receiptNumber,
                    PurchaseOrderId = dto.PurchaseOrderId,
                    WarehouseId = dto.WarehouseId,
                    ReceiptDate = dto.ReceiptDate ?? DateTime.UtcNow,
                    DeliveryReference = deliveryReference,
                    Status = "DRAFT",
                    ReceivedBy = currentUserId.Value,
                    ReceivingCycle = receivingCycle,
                    GoodsReceiptLines = new List<GoodsReceiptLine>()
                };

                _context.GoodsReceipts.Add(receipt);

                foreach (var line in dto.Lines)
                {
                    if (line.ItemId <= 0 ||
                        line.UomId <= 0 ||
                        line.ReceivedQuantity <= 0)
                    {
                        return BadRequest(new
                        {
                            message = "Every receipt line must have valid item, lot, UOM, and positive received quantity."
                        });
                    }

                    var item = await _context.Items
                        .FirstOrDefaultAsync(i =>
                            i.ItemId == line.ItemId && i.IsActive);

                    if (item == null)
                    {
                        return BadRequest(new
                        {
                            message = $"Item {line.ItemId} does not exist or is inactive."
                        });
                    }

                    if (line.ExpiryDate.HasValue &&
                        line.ManufactureDate.HasValue &&
                        line.ExpiryDate.Value < line.ManufactureDate.Value)
                    {
                        return BadRequest(new
                        {
                            message = $"Expiry date cannot be earlier than manufacture date for item {line.ItemId}."
                        });
                    }
                    InventoryLot? lot;

                    if (line.LotId > 0)
                    {
                        lot = await _context.InventoryLots
                            .FirstOrDefaultAsync(l =>
                                l.LotId == line.LotId &&
                                l.ItemId == line.ItemId);

                        if (lot == null)
                        {
                            return BadRequest(new
                            {
                                message = $"Lot {line.LotId} does not belong to item {line.ItemId}."
                            });
                        }

                        // Existing lots cannot be silently overwritten by receiving data.
                        if (!string.IsNullOrWhiteSpace(line.BatchCode) &&
                            !string.Equals(
                                lot.BatchCode,
                                line.BatchCode.Trim(),
                                StringComparison.OrdinalIgnoreCase))
                        {
                            return BadRequest(new
                            {
                                message = $"Batch code does not match existing lot {line.LotId}."
                            });
                        }
                    }
                    else
                    {
                        if (string.IsNullOrWhiteSpace(line.BatchCode))
                        {
                            return BadRequest(new
                            {
                                message = $"A batch code is required when creating a new lot for item {line.ItemId}."
                            });
                        }

                        var batchCode = line.BatchCode.Trim();

                        var duplicateBatch = await _context.InventoryLots
                            .AnyAsync(l =>
                                l.ItemId == line.ItemId &&
                                l.BatchCode == batchCode);

                        if (duplicateBatch)
                        {
                            return Conflict(new
                            {
                                message = $"Batch code '{batchCode}' already exists for item {line.ItemId}. Use the existing lot instead."
                            });
                        }

                        lot = new InventoryLot
                        {
                            ItemId = line.ItemId,
                            BatchCode = batchCode,
                            SupplierBatchCode = line.SupplierBatchCode?.Trim(),
                            ManufactureDate = line.ManufactureDate,
                            ExpiryDate = line.ExpiryDate,
                            ReceivedDate = DateOnly.FromDateTime(
                                dto.ReceiptDate ?? DateTime.UtcNow),
                            QualityStatus = item.RequiresQualityInspection
                                ? "PENDING"
                                : "APPROVED",
                            Notes = line.Remarks?.Trim(),
                            CreatedAt = DateTime.UtcNow
                        };

                        _context.InventoryLots.Add(lot);
                        await _context.SaveChangesAsync();
                    }

                    var uomExists = await _context.UnitsOfMeasures
                        .AnyAsync(u =>
                            u.UomId == line.UomId &&
                            u.IsActive);

                    if (!uomExists)
                    {
                        return BadRequest(new
                        {
                            message = $"UOM {line.UomId} does not exist or is inactive."
                        });
                    }

                    var inspectionStatus =
                        (line.InspectionStatus ?? "PENDING")
                        .Trim()
                        .ToUpperInvariant();

                    string[] allowedStatuses =
                    {
                        "PENDING",
                        "APPROVED",
                        "REJECTED",
                        "QUARANTINED"
                    };

                    if (!allowedStatuses.Contains(inspectionStatus))
                    {
                        return BadRequest(new
                        {
                            message = $"Invalid inspection status: {inspectionStatus}."
                        });
                    }

                    if (item.RequiresQualityInspection &&
                        inspectionStatus != "PENDING")
                    {
                        return BadRequest(new
                        {
                            message = $"Item {line.ItemId} requires quality inspection. Its receipt inspection status must start as PENDING."
                        });
                    }

                    if (!item.RequiresQualityInspection &&
                        inspectionStatus == "REJECTED")
                    {
                        return BadRequest(new
                        {
                            message = $"Item {line.ItemId} does not require quality inspection; rejected status must be recorded through the appropriate quality workflow."
                        });
                    }

                    long? receivingBinId =
                        line.ReceivingBinId ?? dto.ReceivingBinId;

                    if (!receivingBinId.HasValue ||
                        receivingBinId.Value <= 0)
                    {
                        return BadRequest(new
                        {
                            message = "A receiving bin is required for every receipt line."
                        });
                    }

                    var bin = await _context.StorageBins
                        .Include(b => b.Zone)
                        .FirstOrDefaultAsync(b =>
                            b.BinId == receivingBinId.Value &&
                            b.IsActive);

                    if (bin == null ||
                        bin.Zone.WarehouseId != dto.WarehouseId)
                    {
                        return BadRequest(new
                        {
                            message = $"Receiving bin {receivingBinId} is invalid or does not belong to the selected warehouse."
                        });
                    }

                    if (dto.PurchaseOrderId.HasValue &&
                        !line.PoLineId.HasValue)
                    {
                        return BadRequest(new
                        {
                            message = $"PO line is required for item {line.ItemId} when receiving against a purchase order."
                        });
                    }

                    if (line.PoLineId.HasValue &&
                        !dto.PurchaseOrderId.HasValue)
                    {
                        return BadRequest(new
                        {
                            message = "A purchase order is required for receipt lines linked to a PO line."
                        });
                    }

                    if (line.PoLineId.HasValue)
                    {
                        var poLine = await _context.PurchaseOrderLines
                            .FirstOrDefaultAsync(p =>
                                p.PoLineId == line.PoLineId.Value &&
                                p.PurchaseOrderId == dto.PurchaseOrderId &&
                                p.ItemId == line.ItemId &&
                                p.UomId == line.UomId);

                        if (poLine == null)
                        {
                            return BadRequest(new
                            {
                                message = $"PO line {line.PoLineId} does not match the receipt."
                            });
                        }
                    }

                    receipt.GoodsReceiptLines.Add(
                        new GoodsReceiptLine
                        {
                            ItemId = line.ItemId,
                            LotId = lot.LotId,
                            ReceivedQuantity = line.ReceivedQuantity,
                            UomId = line.UomId,
                            InspectionStatus = inspectionStatus,
                            PoLineId = line.PoLineId,
                            ReceivingBinId = receivingBinId.Value
                        });
                }

                if (dto.PurchaseOrderId.HasValue)
                {
                    var requestedByPoLine = receipt.GoodsReceiptLines
                        .Where(l => l.PoLineId.HasValue)
                        .GroupBy(l => l.PoLineId!.Value)
                        .ToDictionary(
                            g => g.Key,
                            g => g.Sum(l => l.ReceivedQuantity));

                    foreach (var requested in requestedByPoLine)
                    {
                        var poLine = await _context.PurchaseOrderLines
                            .FirstAsync(p =>
                                p.PoLineId == requested.Key);

                        var alreadyReserved =
                            await _context.GoodsReceiptLines
                                .Where(l =>
                                    l.PoLineId == requested.Key &&
                                    l.Receipt.ReceivingCycle == receivingCycle &&
                                    (l.Receipt.Status == "POSTED" ||
                                     l.Receipt.Status == "DRAFT"))
                                .SumAsync(
                                    l => (decimal?)l.ReceivedQuantity) ?? 0m;

                        if (alreadyReserved + requested.Value >
                            poLine.OrderedQuantity)
                        {
                            return BadRequest(new
                            {
                                message = $"Receipt quantity exceeds the remaining ordered quantity for PO line {requested.Key}.",
                                orderedQuantity = poLine.OrderedQuantity,
                                alreadyReserved,
                                requestedQuantity = requested.Value,
                                remainingQuantity =
                                    poLine.OrderedQuantity - alreadyReserved
                            });
                        }
                    }
                }

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return CreatedAtAction(
                    nameof(GetById),
                    new { id = receipt.ReceiptId },
                    new
                    {
                        message = "Goods receipt created successfully.",
                        receiptId = receipt.ReceiptId,
                        receiptNumber = receipt.ReceiptNumber,
                        status = receipt.Status
                    });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();

                return StatusCode(500, new
                {
                    message = "An error occurred while creating the goods receipt.",
                    error = ex.InnerException?.Message ?? ex.Message
                });
            }
        }

        // POST: api/goods-receipts/1/post
        [HttpPost("{id:long}/post")]
        [Authorize(Policy = "Permission:receiving.manage")]
        public async Task<IActionResult> Post(
            long id,
            CancellationToken cancellationToken)
        {
            var currentUserId = GetCurrentUserId();

            if (!currentUserId.HasValue)
            {
                return Unauthorized(new
                {
                    message = "Unable to identify the authenticated user."
                });
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            try
            {
                // -----------------------------------------
                // 1. LOAD GOODS RECEIPT
                // -----------------------------------------

                var receipt = await _context.GoodsReceipts
                    .Include(r => r.GoodsReceiptLines)
                        .ThenInclude(l => l.Item)
                    .Include(r => r.GoodsReceiptLines)
                        .ThenInclude(l => l.Lot)
                    .FirstOrDefaultAsync(
                        r => r.ReceiptId == id,
                        cancellationToken);

                if (receipt == null)
                {
                    return NotFound(new
                    {
                        message = "Goods receipt not found."
                    });
                }

                // -----------------------------------------
                // 2. CHECK WAREHOUSE ACCESS
                // -----------------------------------------

                var hasWarehouseAccess =
                    await HasWarehouseAccessAsync(
                        receipt.WarehouseId);

                if (!hasWarehouseAccess)
                {
                    return NotFound(new
                    {
                        message = "Goods receipt not found."
                    });
                }

                if (!await _warehouseProcessService.WarehouseSupportsProcessAsync(
                    receipt.WarehouseId,
                    "RECEIVING"))
                {
                    return Conflict(new
                    {
                        message = "Receiving is not enabled for this warehouse."
                    });
                }

                // -----------------------------------------
                // 3. VALIDATE RECEIPT STATUS
                // -----------------------------------------

                if (receipt.Status != "DRAFT")
                {
                    return BadRequest(new
                    {
                        message = "Only DRAFT goods receipts can be posted."
                    });
                }

                if (receipt.GoodsReceiptLines.Count == 0)
                {
                    return BadRequest(new
                    {
                        message = "Goods receipt has no receipt lines."
                    });
                }

                var warehouseExists =
                    await _context.Warehouses.AnyAsync(
                        w => w.WarehouseId == receipt.WarehouseId &&
                             w.IsActive,
                        cancellationToken);

                if (!warehouseExists)
                {
                    return BadRequest(new
                    {
                        message = "The receipt warehouse does not exist or is inactive."
                    });
                }

                // -----------------------------------------
                // 3.1 VALIDATE PURCHASE ORDER STATUS
                // -----------------------------------------

                if (receipt.PurchaseOrderId.HasValue)
                {
                    var purchaseOrder = await _context.PurchaseOrders
                        .AsNoTracking()
                        .FirstOrDefaultAsync(
                            po => po.PurchaseOrderId ==
                                  receipt.PurchaseOrderId.Value,
                            cancellationToken);

                    if (purchaseOrder == null)
                    {
                        return BadRequest(new
                        {
                            message = "The purchase order linked to this receipt no longer exists."
                        });
                    }

                    if (purchaseOrder.Status != "OPEN" &&
                        purchaseOrder.Status != "PARTIALLY_RECEIVED")
                    {
                        return BadRequest(new
                        {
                            message = $"Goods receipt cannot be posted because purchase order {purchaseOrder.PoNumber} is {purchaseOrder.Status}. Only OPEN or PARTIALLY_RECEIVED purchase orders can be received."
                        });
                    }

                    if (receipt.ReceivingCycle != purchaseOrder.ReceivingCycle)
                    {
                        return Conflict(new
                        {
                            message = "This goods receipt belongs to an older receiving cycle. Create a new goods receipt for the current purchase order cycle.",
                            receiptCycle = receipt.ReceivingCycle,
                            currentCycle = purchaseOrder.ReceivingCycle
                        });
                    }
                }
                // -----------------------------------------
                // 4. VALIDATE PO RECEIVED QUANTITIES
                // -----------------------------------------

                foreach (var line in receipt.GoodsReceiptLines)
                {
                    if (line.ReceivedQuantity <= 0)
                    {
                        return BadRequest(new
                        {
                            message = $"Invalid received quantity for receipt line {line.ReceiptLineId}."
                        });
                    }

                    if (!line.ReceivingBinId.HasValue)
                    {
                        return BadRequest(new
                        {
                            message = $"Receipt line {line.ReceiptLineId} has no receiving bin."
                        });
                    }

                    if (line.Item == null || !line.Item.IsActive)
                    {
                        return BadRequest(new
                        {
                            message = $"Item ID {line.ItemId} does not exist or is inactive."
                        });
                    }

                    if (line.Lot == null ||
                        line.Lot.ItemId != line.ItemId)
                    {
                        return BadRequest(new
                        {
                            message = $"Inventory lot {line.LotId} does not belong to item {line.ItemId}."
                        });
                    }

                    if (line.UomId != line.Item.BaseUomId)
                    {
                        return BadRequest(new
                        {
                            message = $"Receipt line {line.ReceiptLineId} must use the item's base UOM."
                        });
                    }

                    var receivingBin =
                        await _context.StorageBins
                            .Include(b => b.Zone)
                            .FirstOrDefaultAsync(
                                b => b.BinId == line.ReceivingBinId.Value &&
                                     b.IsActive,
                                cancellationToken);

                    if (receivingBin == null)
                    {
                        return BadRequest(new
                        {
                            message = $"Receiving bin {line.ReceivingBinId} does not exist or is inactive."
                        });
                    }

                    if (receivingBin.Zone.WarehouseId !=
                        receipt.WarehouseId)
                    {
                        return BadRequest(new
                        {
                            message = $"Receiving bin {receivingBin.BinCode} does not belong to the receipt warehouse."
                        });
                    }

                    var inspectionStatus =
                        (line.InspectionStatus ?? string.Empty)
                        .Trim()
                        .ToUpperInvariant();

                    string[] allowedStatuses =
                    {
                        "PENDING",
                        "APPROVED",
                        "REJECTED",
                        "QUARANTINED"
                    };

                    if (!allowedStatuses.Contains(inspectionStatus))
                    {
                        return BadRequest(new
                        {
                            message = $"Invalid inspection status on receipt line {line.ReceiptLineId}."
                        });
                    }

                    if (line.Item.RequiresQualityInspection &&
                        inspectionStatus == "APPROVED" &&
                        line.Lot.QualityStatus != "APPROVED")
                    {
                        return BadRequest(new
                        {
                            message = $"Receipt line {line.ReceiptLineId} cannot be approved before its quality inspection is finalized."
                        });
                    }

                    // -----------------------------------------
                    // 5. VALIDATE PURCHASE ORDER LINE
                    // -----------------------------------------

                    if (receipt.PurchaseOrderId.HasValue &&
                        !line.PoLineId.HasValue)
                    {
                        return BadRequest(new
                        {
                            message = $"Receipt line {line.ReceiptLineId} must be linked to a purchase order line."
                        });
                    }

                    if (line.PoLineId.HasValue)
                    {
                        if (!receipt.PurchaseOrderId.HasValue)
                        {
                            return BadRequest(new
                            {
                                message = "A purchase order is required for receipt lines linked to a PO line."
                            });
                        }

                        var poLine =
                            await _context.PurchaseOrderLines
                                .FirstOrDefaultAsync(
                                    p => p.PoLineId == line.PoLineId.Value &&
                                         p.PurchaseOrderId ==
                                             receipt.PurchaseOrderId.Value &&
                                         p.ItemId == line.ItemId &&
                                         p.UomId == line.UomId,
                                    cancellationToken);

                        if (poLine == null)
                        {
                            return BadRequest(new
                            {
                                message = $"PO line {line.PoLineId} no longer matches the receipt."
                            });
                        }

                        var previouslyReceived =
                            await _context.GoodsReceiptLines
                                .Where(l =>
                                    l.PoLineId == poLine.PoLineId &&
                                    l.ReceiptId != receipt.ReceiptId &&
                                    l.Receipt.ReceivingCycle == receipt.ReceivingCycle &&
                                    (l.Receipt.Status == "POSTED" ||
                                     l.Receipt.Status == "DRAFT"))
                                .SumAsync(
                                    l => (decimal?)l.ReceivedQuantity,
                                    cancellationToken) ?? 0m;

                        var currentReceiptQuantity =
                            receipt.GoodsReceiptLines
                                .Where(l =>
                                    l.PoLineId == poLine.PoLineId)
                                .Sum(l => l.ReceivedQuantity);

                        if (previouslyReceived +
                            currentReceiptQuantity >
                            poLine.OrderedQuantity)
                        {
                            return BadRequest(new
                            {
                                message = $"Receipt quantity exceeds the remaining ordered quantity for PO line {poLine.PoLineId}.",

                                orderedQuantity = poLine.OrderedQuantity,
                                previouslyReceived,
                                currentReceiptQuantity,

                                remainingQuantity =
                                    poLine.OrderedQuantity -
                                    previouslyReceived
                            });
                        }
                    }
                }

                // -----------------------------------------
                // 6. PREPARE INVENTORY MOVEMENTS
                // -----------------------------------------

                var movements =
                    new List<InventoryPostingService.InventoryMovement>();

                foreach (var line in receipt.GoodsReceiptLines)
                {
                    var inspectionStatus =
                        (line.InspectionStatus ?? "PENDING")
                            .Trim()
                            .ToUpperInvariant();

                    // Only approved inventory becomes available.
                    // Pending, rejected and quarantined inventory
                    // must not be available for picking or allocation.

                    var stockStatus =
                        inspectionStatus == "APPROVED"
                            ? "AVAILABLE"
                            : "QUARANTINE";

                    // Update lot quality status.
                    line.Lot.QualityStatus =
                        inspectionStatus == "APPROVED"
                            ? "APPROVED"
                            : inspectionStatus == "PENDING"
                                ? "PENDING"
                                : "QUARANTINED";

                    movements.Add(
                        new InventoryPostingService.InventoryMovement
                        {
                            LotId = line.LotId,

                            FromBinId = null,

                            ToBinId = line.ReceivingBinId.Value,

                            Quantity = line.ReceivedQuantity,

                            UomId = line.UomId,

                            StockStatus = stockStatus,

                            Remarks =
                                $"Goods receipt line {line.ReceiptLineId}"
                        });
                }

                // -----------------------------------------
                // 7. POST INVENTORY THROUGH CENTRAL SERVICE
                // -----------------------------------------

                var inventoryTransaction =
                    await _inventoryPostingService.PostAsync(
                        transactionNumber:
                            $"GR-{Guid.NewGuid():N}",

                        transactionType:
                            "RECEIPT",

                        referenceNumber:
                            receipt.ReceiptNumber,

                        remarks:
                            $"Goods receipt posting: {receipt.ReceiptNumber}",

                        createdBy:
                            currentUserId.Value,

                        postedBy:
                            currentUserId.Value,

                        movements:
                            movements,

                        cancellationToken:
                            cancellationToken);

                // -----------------------------------------
                // 8. UPDATE RECEIPT STATUS
                // -----------------------------------------

                receipt.Status = "POSTED";

                await _context.SaveChangesAsync(cancellationToken);

                // -----------------------------------------
                // 9. UPDATE LINKED PURCHASE ORDER STATUS
                // -----------------------------------------

                string? purchaseOrderStatus = null;

                if (receipt.PurchaseOrderId.HasValue)
                {
                    var purchaseOrder = await _context.PurchaseOrders
                        .Include(po => po.PurchaseOrderLines)
                        .FirstOrDefaultAsync(
                            po => po.PurchaseOrderId ==
                                  receipt.PurchaseOrderId.Value,
                            cancellationToken);

                    if (purchaseOrder != null)
                    {
                        purchaseOrderStatus = purchaseOrder.Status;

                        if (purchaseOrder.Status == "OPEN" ||
                            purchaseOrder.Status == "PARTIALLY_RECEIVED")
                        {
                            var hasReceivedQuantity = false;

                            var allLinesFullyReceived =
                                purchaseOrder.PurchaseOrderLines.Count > 0;

                            foreach (var poLine in purchaseOrder.PurchaseOrderLines)
                            {
                                var receivedQuantity =
                                    await _context.GoodsReceiptLines
                                        .Where(line =>
                                            line.PoLineId == poLine.PoLineId &&
                                            line.Receipt.ReceivingCycle == purchaseOrder.ReceivingCycle &&
                                            line.Receipt.Status == "POSTED")
                                        .SumAsync(
                                            line => (decimal?)line.ReceivedQuantity,
                                            cancellationToken) ?? 0m;

                                if (receivedQuantity > 0)
                                {
                                    hasReceivedQuantity = true;
                                }

                                if (receivedQuantity < poLine.OrderedQuantity)
                                {
                                    allLinesFullyReceived = false;
                                }
                            }

                            if (allLinesFullyReceived)
                            {
                                purchaseOrder.Status = "CLOSED";
                            }
                            else if (hasReceivedQuantity)
                            {
                                purchaseOrder.Status = "PARTIALLY_RECEIVED";
                            }

                            purchaseOrderStatus = purchaseOrder.Status;

                            await _context.SaveChangesAsync(cancellationToken);
                        }
                    }
                }

                // -----------------------------------------
                // 10. COMMIT EVERYTHING
                // -----------------------------------------

                await transaction.CommitAsync(cancellationToken);

                return Ok(new
                {
                    message = "Goods receipt posted successfully.",

                    receiptId = receipt.ReceiptId,

                    receiptNumber = receipt.ReceiptNumber,

                    receiptStatus = receipt.Status,

                    purchaseOrderId = receipt.PurchaseOrderId,

                    purchaseOrderStatus,

                    inventoryTransactionId =
                        inventoryTransaction.TransactionId,

                    transactionNumber =
                        inventoryTransaction.TransactionNumber,

                    transactionType =
                        inventoryTransaction.TransactionType,

                    lineCount =
                        movements.Count
                });
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync(
                    cancellationToken);

                return StatusCode(500, new
                {
                    message = "An error occurred while posting the goods receipt.",
                    error = ex.InnerException?.Message ?? ex.Message
                });
            }
        }
    }
}

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;

namespace WMS.API.Controllers
{
    [ApiController]
    [Route("api/receiving/purchase-orders")]
    [Authorize]
    public class PurchaseOrderReceivingController : ControllerBase
    {
        private readonly WmsDbContext _context;

        public PurchaseOrderReceivingController(WmsDbContext context)
        {
            _context = context;
        }

        // =========================================
        // SCAN PURCHASE ORDER / SHIPMENT REFERENCE
        // GET:
        // api/receiving/purchase-orders/scan/PO-2026-0001
        // =========================================

        [HttpGet("scan/{reference}")]
        [Authorize(Policy = "Permission:receiving.view")]
        public async Task<IActionResult> ScanPurchaseOrder(
            [FromRoute] string reference)
        {
            if (string.IsNullOrWhiteSpace(reference))
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Purchase order reference is required."
                });
            }

            var poNumber = reference.Trim();

            if (poNumber.Length > 50)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Purchase order reference cannot exceed 50 characters."
                });
            }

            var purchaseOrder = await _context.PurchaseOrders
                .AsNoTracking()
                .Where(po => po.PoNumber == poNumber)
                .Select(po => new
                {
                    po.PurchaseOrderId,
                    po.PoNumber,
                    po.SupplierId,

                    Supplier = new
                    {
                        po.Supplier.SupplierId,
                        po.Supplier.SupplierCode,
                        po.Supplier.SupplierName,
                        po.Supplier.ContactPerson,
                        po.Supplier.Phone,
                        po.Supplier.Email,
                        po.Supplier.IsActive
                    },

                    po.OrderDate,
                    po.ExpectedDeliveryDate,
                    po.Status,
                    po.ReceivingCycle,
                    po.CreatedAt,

                    Lines = po.PurchaseOrderLines
                        .OrderBy(line => line.PoLineId)
                        .Select(line => new
                        {
                            line.PoLineId,
                            line.ItemId,

                            ItemCode = line.Item.ItemCode,
                            ItemName = line.Item.ItemName,
                            ItemDescription = line.Item.Description,
                            ItemIsActive = line.Item.IsActive,

                            line.UomId,
                            UomCode = line.Uom.UomCode,
                            UomName = line.Uom.UomName,

                            line.OrderedQuantity,
                            line.UnitCost,

                            ReceivedQuantity =
                                line.GoodsReceiptLines
                                    .Where(receiptLine =>
                                        receiptLine.Receipt.ReceivingCycle == po.ReceivingCycle &&
                                        receiptLine.Receipt.Status == "POSTED")
                                    .Sum(receiptLine =>
                                        (decimal?)receiptLine.ReceivedQuantity)
                                ?? 0m,

                            DraftQuantity =
                                line.GoodsReceiptLines
                                    .Where(receiptLine =>
                                        receiptLine.Receipt.ReceivingCycle == po.ReceivingCycle &&
                                        receiptLine.Receipt.Status == "DRAFT")
                                    .Sum(receiptLine =>
                                        (decimal?)receiptLine.ReceivedQuantity)
                                ?? 0m,

                            Barcode = line.Item.ItemBarcode == null
                                ? null
                                : new
                                {
                                    line.Item.ItemBarcode.BarcodeId,
                                    line.Item.ItemBarcode.BarcodeValue,
                                    line.Item.ItemBarcode.BarcodeType,
                                    line.Item.ItemBarcode.IsPrimary,
                                    line.Item.ItemBarcode.IsActive
                                },

                            RequiresExpiry = line.Item.RequiresExpiry,
                            RequiresQualityInspection =
                                line.Item.RequiresQualityInspection
                        })
                        .ToList()
                })
                .FirstOrDefaultAsync();

            if (purchaseOrder == null)
            {
                return NotFound(new
                {
                    success = false,
                    reference = poNumber,
                    message = "Purchase order was not found."
                });
            }

            if (purchaseOrder.Status != "OPEN" &&
                purchaseOrder.Status != "PARTIALLY_RECEIVED")
            {
                return Conflict(new
                {
                    success = false,
                    purchaseOrder.PurchaseOrderId,
                    purchaseOrder.PoNumber,
                    purchaseOrder.Status,
                    message =
                        $"This purchase order cannot be received. Current status: {purchaseOrder.Status}."
                });
            }

            var lines = purchaseOrder.Lines
                .Select(line => new
                {
                    line.PoLineId,
                    line.ItemId,
                    line.ItemCode,
                    line.ItemName,
                    line.ItemDescription,
                    line.ItemIsActive,
                    line.UomId,
                    line.UomCode,
                    line.UomName,
                    line.OrderedQuantity,
                    line.UnitCost,
                    line.ReceivedQuantity,
                    line.DraftQuantity,

                    RemainingQuantity =
                        line.OrderedQuantity -
                        line.ReceivedQuantity -
                        line.DraftQuantity,

                    line.Barcode,
                    line.RequiresExpiry,
                    line.RequiresQualityInspection
                })
                .ToList();

            var remainingLines = lines
                .Where(line => line.RemainingQuantity > 0)
                .ToList();

            if (remainingLines.Count == 0)
            {
                return Conflict(new
                {
                    success = false,
                    purchaseOrder.PurchaseOrderId,
                    purchaseOrder.PoNumber,
                    purchaseOrder.Status,
                    message =
                        "This purchase order has no remaining quantity available to receive."
                });
            }

            return Ok(new
            {
                success = true,
                message =
                    "Purchase order identified. You can now scan the delivered items.",

                purchaseOrder = new
                {
                    purchaseOrder.PurchaseOrderId,
                    purchaseOrder.PoNumber,
                    purchaseOrder.SupplierId,
                    purchaseOrder.Supplier,
                    purchaseOrder.OrderDate,
                    purchaseOrder.ExpectedDeliveryDate,
                    purchaseOrder.Status,
                    purchaseOrder.ReceivingCycle,
                    purchaseOrder.CreatedAt,

                    Lines = lines,

                    TotalLines = lines.Count,
                    RemainingLines = remainingLines.Count,

                    TotalOrderedQuantity =
                        lines.Sum(line => line.OrderedQuantity),

                    TotalReceivedQuantity =
                        lines.Sum(line => line.ReceivedQuantity),

                    TotalDraftQuantity =
                        lines.Sum(line => line.DraftQuantity),

                    TotalRemainingQuantity =
                        lines.Sum(line => line.RemainingQuantity)
                }
            });
        }

        // =========================================
        // SCAN ITEM BARCODE AGAINST A PURCHASE ORDER
        //
        // GET:
        // api/receiving/purchase-orders/1/scan-item/4800000000012
        // =========================================

        [HttpGet("{purchaseOrderId:long}/scan-item/{barcode}")]
        [Authorize(Policy = "Permission:receiving.view")]
        public async Task<IActionResult> ScanItem(
            long purchaseOrderId,
            string barcode)
        {
            if (purchaseOrderId <= 0)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "A valid purchase order ID is required."
                });
            }

            if (string.IsNullOrWhiteSpace(barcode))
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Item barcode is required."
                });
            }

            barcode = barcode.Trim();

            if (barcode.Length > 150)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Barcode cannot exceed 150 characters."
                });
            }

            var purchaseOrder = await _context.PurchaseOrders
                .AsNoTracking()
                .Where(po => po.PurchaseOrderId == purchaseOrderId)
                .Select(po => new
                {
                    po.PurchaseOrderId,
                    po.PoNumber,
                    po.Status,
                    po.ReceivingCycle
                })
                .FirstOrDefaultAsync();

            if (purchaseOrder == null)
            {
                return NotFound(new
                {
                    success = false,
                    message = "Purchase order was not found."
                });
            }

            if (purchaseOrder.Status != "OPEN" &&
                purchaseOrder.Status != "PARTIALLY_RECEIVED")
            {
                return Conflict(new
                {
                    success = false,
                    purchaseOrder.PoNumber,
                    purchaseOrder.Status,
                    message =
                        "This purchase order is not currently open for receiving."
                });
            }

            // Resolve the scanned item barcode.
            var itemBarcodes = await _context.ItemBarcodes
                .AsNoTracking()
                .Where(b =>
                    b.BarcodeValue == barcode &&
                    b.IsActive)
                .Select(b => new
                {
                    b.BarcodeId,
                    b.BarcodeValue,
                    b.BarcodeType,
                    b.IsPrimary,

                    b.Item.ItemId,
                    b.Item.ItemCode,
                    b.Item.ItemName,
                    b.Item.Description,
                    b.Item.IsActive,

                    b.Item.BaseUomId,
                    BaseUomCode = b.Item.BaseUom.UomCode,

                    b.Item.RequiresExpiry,
                    b.Item.RequiresQualityInspection
                })
                .ToListAsync();

            if (itemBarcodes.Count == 0)
            {
                return NotFound(new
                {
                    success = false,
                    barcode,
                    message =
                        "No active item barcode was found. Register the barcode before receiving this item."
                });
            }

            if (itemBarcodes.Count > 1)
            {
                return Conflict(new
                {
                    success = false,
                    barcode,
                    message =
                        "This barcode is assigned to multiple items. Resolve the duplicate barcode registrations first."
                });
            }

            var item = itemBarcodes[0];

            if (!item.IsActive)
            {
                return Conflict(new
                {
                    success = false,
                    item.ItemCode,
                    message = "The scanned item is inactive."
                });
            }

            // Find all matching PO lines.
            var matchingLines = await _context.PurchaseOrderLines
                .AsNoTracking()
                .Where(line =>
                    line.PurchaseOrderId == purchaseOrderId &&
                    line.ItemId == item.ItemId)
                .Select(line => new
                {
                    line.PoLineId,
                    line.ItemId,
                    line.UomId,
                    UomCode = line.Uom.UomCode,
                    UomName = line.Uom.UomName,
                    line.OrderedQuantity,

                    ReceivedQuantity =
                        line.GoodsReceiptLines
                            .Where(receiptLine =>
                                receiptLine.Receipt.ReceivingCycle == purchaseOrder.ReceivingCycle &&
                                receiptLine.Receipt.Status == "POSTED")
                            .Sum(receiptLine =>
                                (decimal?)receiptLine.ReceivedQuantity)
                        ?? 0m,

                    DraftQuantity =
                        line.GoodsReceiptLines
                            .Where(receiptLine =>
                                receiptLine.Receipt.ReceivingCycle == purchaseOrder.ReceivingCycle &&
                                receiptLine.Receipt.Status == "DRAFT")
                            .Sum(receiptLine =>
                                (decimal?)receiptLine.ReceivedQuantity)
                        ?? 0m
                })
                .ToListAsync();

            if (matchingLines.Count == 0)
            {
                return Conflict(new
                {
                    success = false,
                    barcode,
                    item.ItemId,
                    item.ItemCode,
                    purchaseOrder.PoNumber,
                    message =
                        "The scanned item is not included in this purchase order."
                });
            }

            var availableLines = matchingLines
                .Select(line => new
                {
                    line.PoLineId,
                    line.ItemId,
                    line.UomId,
                    line.UomCode,
                    line.UomName,
                    line.OrderedQuantity,
                    line.ReceivedQuantity,
                    line.DraftQuantity,

                    RemainingQuantity =
                        line.OrderedQuantity -
                        line.ReceivedQuantity -
                        line.DraftQuantity
                })
                .Where(line => line.RemainingQuantity > 0)
                .ToList();

            if (availableLines.Count == 0)
            {
                return Conflict(new
                {
                    success = false,
                    barcode,
                    item.ItemCode,
                    purchaseOrder.PoNumber,
                    message =
                        "This item has already reached its ordered quantity. No remaining quantity is available."
                });
            }

            // Multiple matching PO lines must be resolved explicitly.
            if (availableLines.Count > 1)
            {
                return Conflict(new
                {
                    success = false,
                    requiresLineSelection = true,
                    barcode,
                    purchaseOrder.PoNumber,

                    item = new
                    {
                        item.ItemId,
                        item.ItemCode,
                        item.ItemName,
                        item.Description,
                        item.BaseUomId,
                        item.BaseUomCode
                    },

                    message =
                        "This item appears on multiple PO lines. Select the correct PO line before receiving.",

                    matchingLines = availableLines
                });
            }

            var matchedLine = availableLines[0];

            return Ok(new
            {
                success = true,
                requiresLineSelection = false,

                message =
                    "Item successfully matched to the purchase order.",

                purchaseOrder = new
                {
                    purchaseOrder.PurchaseOrderId,
                    purchaseOrder.PoNumber,
                    purchaseOrder.ReceivingCycle
                },

                barcode = new
                {
                    item.BarcodeId,
                    item.BarcodeValue,
                    item.BarcodeType,
                    item.IsPrimary
                },

                item = new
                {
                    item.ItemId,
                    item.ItemCode,
                    item.ItemName,
                    item.Description,
                    item.BaseUomId,
                    item.BaseUomCode,
                    item.RequiresExpiry,
                    item.RequiresQualityInspection
                },

                poLine = matchedLine,

                receivingDefaults = new
                {
                    quantity = 0m,
                    batchNumber = (string?)null,
                    expiryDate = (DateOnly?)null,
                    manufactureDate = (DateOnly?)null
                }
            });
        }
    }
}

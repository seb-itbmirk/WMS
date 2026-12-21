
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;

namespace WMS.API.Controllers
{
    [ApiController]
    [Route("api/barcodes")]
    [Authorize]
    public class BarcodesController : ControllerBase
    {
        private readonly WmsDbContext _context;

        public BarcodesController(WmsDbContext context)
        {
            _context = context;
        }

        // GET: api/barcodes/scan?value=4800000000012
        [HttpGet("scan")]
        public async Task<IActionResult> Scan(
            [FromQuery] string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Barcode value is required."
                });
            }

            var barcodeValue = value.Trim();

            if (barcodeValue.Length > 150)
            {
                return BadRequest(new
                {
                    success = false,
                    message = "Barcode value cannot exceed 150 characters."
                });
            }

            var matches = new List<object>();

            // =========================================
            // ITEM BARCODE
            // =========================================

            var itemBarcodes = await _context.ItemBarcodes
                .AsNoTracking()
                .Where(b => b.BarcodeValue == barcodeValue)
                .Select(b => new
                {
                    b.BarcodeId,
                    b.ItemId,
                    b.BarcodeValue,
                    b.BarcodeType,
                    b.IsPrimary,
                    b.IsActive,

                    ItemCode = b.Item.ItemCode,
                    ItemName = b.Item.ItemName,
                    ItemDescription = b.Item.Description,
                    ItemIsActive = b.Item.IsActive,

                    BaseUomId = b.Item.BaseUomId,
                    BaseUomCode = b.Item.BaseUom.UomCode,

                    b.Item.StockRotationMethod,
                    b.Item.RequiresExpiry,
                    b.Item.RequiresQualityInspection
                })
                .ToListAsync();

            foreach (var itemBarcode in itemBarcodes)
            {
                var usable = itemBarcode.IsActive &&
                             itemBarcode.ItemIsActive;

                matches.Add(new
                {
                    entityType = "ITEM",
                    barcodeId = itemBarcode.BarcodeId,
                    barcodeValue = itemBarcode.BarcodeValue,
                    barcodeType = itemBarcode.BarcodeType,

                    itemId = itemBarcode.ItemId,
                    itemCode = itemBarcode.ItemCode,
                    itemName = itemBarcode.ItemName,
                    description = itemBarcode.ItemDescription,

                    baseUomId = itemBarcode.BaseUomId,
                    baseUomCode = itemBarcode.BaseUomCode,

                    stockRotationMethod =
                        itemBarcode.StockRotationMethod,

                    requiresExpiry =
                        itemBarcode.RequiresExpiry,

                    requiresQualityInspection =
                        itemBarcode.RequiresQualityInspection,

                    isPrimary = itemBarcode.IsPrimary,
                    isBarcodeActive = itemBarcode.IsActive,
                    isEntityActive = itemBarcode.ItemIsActive,

                    isUsable = usable,

                    message = usable
                        ? "Item barcode recognized."
                        : "Barcode or associated item is inactive."
                });
            }

            // =========================================
            // LOT / BATCH BARCODE
            // =========================================

            var lotBarcodes = await _context.LotBarcodes
                .AsNoTracking()
                .Where(b => b.BarcodeValue == barcodeValue)
                .Select(b => new
                {
                    b.LotBarcodeId,
                    b.LotId,
                    b.BarcodeValue,
                    b.BarcodeType,

                    b.Lot.BatchCode,
                    b.Lot.SupplierBatchCode,

                    b.Lot.ItemId,
                    ItemCode = b.Lot.Item.ItemCode,
                    ItemName = b.Lot.Item.ItemName,
                    ItemIsActive = b.Lot.Item.IsActive,

                    b.Lot.ManufactureDate,
                    b.Lot.ExpiryDate,
                    b.Lot.ReceivedDate,
                    b.Lot.QualityStatus
                })
                .ToListAsync();

            foreach (var lotBarcode in lotBarcodes)
            {
                var usable = lotBarcode.ItemIsActive;

                matches.Add(new
                {
                    entityType = "LOT",
                    barcodeId = lotBarcode.LotBarcodeId,
                    barcodeValue = lotBarcode.BarcodeValue,
                    barcodeType = lotBarcode.BarcodeType,

                    lotId = lotBarcode.LotId,
                    batchCode = lotBarcode.BatchCode,
                    supplierBatchCode =
                        lotBarcode.SupplierBatchCode,

                    itemId = lotBarcode.ItemId,
                    itemCode = lotBarcode.ItemCode,
                    itemName = lotBarcode.ItemName,

                    manufactureDate =
                        lotBarcode.ManufactureDate,

                    expiryDate = lotBarcode.ExpiryDate,
                    receivedDate = lotBarcode.ReceivedDate,
                    qualityStatus = lotBarcode.QualityStatus,

                    isEntityActive = lotBarcode.ItemIsActive,
                    isUsable = usable,

                    message = usable
                        ? "Lot barcode recognized."
                        : "The item associated with this lot is inactive."
                });
            }

            // =========================================
            // LOCATION / BIN BARCODE
            // =========================================

            var locationBarcodes = await _context.LocationBarcodes
                .AsNoTracking()
                .Where(b => b.BarcodeValue == barcodeValue)
                .Select(b => new
                {
                    b.LocationBarcodeId,
                    b.BinId,
                    b.BarcodeValue,
                    b.BarcodeType,

                    b.Bin.BinCode,
                    b.Bin.BinType,
                    BinIsActive = b.Bin.IsActive,

                    b.Bin.ZoneId,
                    ZoneCode = b.Bin.Zone.ZoneCode,
                    ZoneName = b.Bin.Zone.ZoneName,

                    b.Bin.Zone.WarehouseId,
                    WarehouseCode =
                        b.Bin.Zone.Warehouse.WarehouseCode,

                    WarehouseName =
                        b.Bin.Zone.Warehouse.WarehouseName,

                    WarehouseIsActive =
                        b.Bin.Zone.Warehouse.IsActive
                })
                .ToListAsync();

            foreach (var locationBarcode in locationBarcodes)
            {
                var usable = locationBarcode.BinIsActive &&
                             locationBarcode.WarehouseIsActive;

                matches.Add(new
                {
                    entityType = "LOCATION",
                    barcodeId = locationBarcode.LocationBarcodeId,
                    barcodeValue = locationBarcode.BarcodeValue,
                    barcodeType = locationBarcode.BarcodeType,

                    binId = locationBarcode.BinId,
                    binCode = locationBarcode.BinCode,
                    binType = locationBarcode.BinType,

                    zoneId = locationBarcode.ZoneId,
                    zoneCode = locationBarcode.ZoneCode,
                    zoneName = locationBarcode.ZoneName,

                    warehouseId = locationBarcode.WarehouseId,
                    warehouseCode = locationBarcode.WarehouseCode,
                    warehouseName = locationBarcode.WarehouseName,

                    isBinActive = locationBarcode.BinIsActive,
                    isWarehouseActive =
                        locationBarcode.WarehouseIsActive,

                    isUsable = usable,

                    message = usable
                        ? "Location barcode recognized."
                        : "Bin or warehouse is inactive."
                });
            }

            // =========================================
            // RESULT VALIDATION
            // =========================================

            if (matches.Count == 0)
            {
                return NotFound(new
                {
                    success = false,
                    barcodeValue,
                    isAmbiguous = false,
                    matchCount = 0,
                    message =
                        "Barcode not found. Verify that it is registered."
                });
            }

            if (matches.Count > 1)
            {
                return Conflict(new
                {
                    success = false,
                    barcodeValue,
                    isAmbiguous = true,
                    matchCount = matches.Count,
                    message =
                        "This barcode matches multiple records. Resolve the duplicate barcode registrations before continuing.",
                    matches
                });
            }

            return Ok(new
            {
                success = true,
                barcodeValue,
                isAmbiguous = false,
                matchCount = 1,
                result = matches[0]
            });
        }
    }
}

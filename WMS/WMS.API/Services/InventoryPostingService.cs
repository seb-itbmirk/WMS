using Microsoft.EntityFrameworkCore.Storage;
using System.Data;
using Microsoft.EntityFrameworkCore;
using WMS.API.Data;
using WMS.API.Models;

namespace WMS.API.Services;

public class InventoryPostingService
{
    private readonly WmsDbContext _context;

    public InventoryPostingService(WmsDbContext context)
    {
        _context = context;
    }

    public class InventoryMovement
    {
        public long LotId { get; set; }

        public long? FromBinId { get; set; }

        public long? ToBinId { get; set; }

        public decimal Quantity { get; set; }

        public long UomId { get; set; }

        public string StockStatus { get; set; } = "AVAILABLE";

        public string? Remarks { get; set; }
    }

    public async Task<InventoryTransaction> PostAsync(
        string transactionNumber,
        string transactionType,
        string? referenceNumber,
        string? remarks,
        long? createdBy,
        long? postedBy,
        IReadOnlyCollection<InventoryMovement> movements,
        CancellationToken cancellationToken = default)
    {
        // -----------------------------------------
        // 1. BASIC VALIDATION
        // -----------------------------------------

        if (string.IsNullOrWhiteSpace(transactionNumber))
            throw new InvalidOperationException(
                "Transaction number is required.");

        if (string.IsNullOrWhiteSpace(transactionType))
            throw new InvalidOperationException(
                "Transaction type is required.");

        if (movements == null || movements.Count == 0)
            throw new InvalidOperationException(
                "At least one inventory movement is required.");

        transactionNumber = transactionNumber.Trim();
        transactionType = transactionType.Trim().ToUpperInvariant();

        if (transactionNumber.Length > 50)
            throw new InvalidOperationException(
                "Transaction number cannot exceed 50 characters.");

        if (transactionType.Length > 30)
            throw new InvalidOperationException(
                "Transaction type cannot exceed 30 characters.");

        if (referenceNumber?.Length > 100)
            throw new InvalidOperationException(
                "Reference number cannot exceed 100 characters.");

        foreach (var movement in movements)
        {
            if (movement.Quantity <= 0)
                throw new InvalidOperationException(
                    "Movement quantity must be greater than zero.");

            if (movement.LotId <= 0)
                throw new InvalidOperationException(
                    "A valid inventory lot is required.");

            if (movement.UomId <= 0)
                throw new InvalidOperationException(
                    "A valid unit of measure is required.");

            if (!movement.FromBinId.HasValue &&
                !movement.ToBinId.HasValue)
            {
                throw new InvalidOperationException(
                    "A source or destination bin is required.");
            }

            if (movement.FromBinId.HasValue &&
                movement.ToBinId.HasValue &&
                movement.FromBinId.Value == movement.ToBinId.Value)
            {
                throw new InvalidOperationException(
                    "Source and destination bins cannot be the same.");
            }

            if (movement.FromBinId.HasValue &&
                movement.FromBinId.Value <= 0)
            {
                throw new InvalidOperationException(
                    "Source bin ID must be greater than zero.");
            }

            if (movement.ToBinId.HasValue &&
                movement.ToBinId.Value <= 0)
            {
                throw new InvalidOperationException(
                    "Destination bin ID must be greater than zero.");
            }

            if (movement.Quantity > 999999999999.999999m)
                throw new InvalidOperationException(
                    "Movement quantity exceeds the supported database precision.");

            movement.StockStatus = string.IsNullOrWhiteSpace(
                movement.StockStatus)
                ? "AVAILABLE"
                : movement.StockStatus.Trim().ToUpperInvariant();

            if (movement.StockStatus.Length > 20)
                throw new InvalidOperationException(
                    "Stock status cannot exceed 20 characters.");
        }

        // -----------------------------------------
        // 2. BEGIN DATABASE TRANSACTION
        // -----------------------------------------

        var existingTransaction = _context.Database.CurrentTransaction;
        var ownsTransaction = existingTransaction == null;

        await using var dbTransaction = ownsTransaction
            ? await _context.Database.BeginTransactionAsync(
                IsolationLevel.ReadCommitted,
                cancellationToken)
            : null;

        try
        {
            // -----------------------------------------
            // 3. CHECK DUPLICATE TRANSACTION NUMBER
            // -----------------------------------------

            var transactionExists =
                await _context.InventoryTransactions
                    .AnyAsync(
                        t => t.TransactionNumber == transactionNumber,
                        cancellationToken);

            if (transactionExists)
                throw new InvalidOperationException(
                    $"Transaction number '{transactionNumber}' already exists.");

            // -----------------------------------------
            // 4. ACQUIRE INVENTORY LOCKS
            // -----------------------------------------

            var lockKeys = movements
                .SelectMany(m => new[]
                {
                    m.FromBinId.HasValue
                        ? $"{m.LotId}:{m.FromBinId.Value}:{m.StockStatus}"
                        : null,

                    m.ToBinId.HasValue
                        ? $"{m.LotId}:{m.ToBinId.Value}:{m.StockStatus}"
                        : null
                })
                .Where(k => k != null)
                .Distinct()
                .OrderBy(k => k, StringComparer.Ordinal)
                .ToList();

            foreach (var lockKey in lockKeys)
            {
                await _context.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    SELECT pg_advisory_xact_lock(
                        hashtextextended({lockKey!}, 0)
                    )
                    """,
                    cancellationToken);
            }

            // -----------------------------------------
            // 5. INITIALIZE CACHES
            // -----------------------------------------

            var balanceCache =
                new Dictionary<
                    (long LotId, long BinId, string Status),
                    InventoryBalance>();

            var lotCache =
                new Dictionary<long, InventoryLot>();

            var binCache =
                new Dictionary<long, StorageBin>();

            var uomCache =
                new Dictionary<long, UnitsOfMeasure>();

            // -----------------------------------------
            // 6. PROCESS INVENTORY MOVEMENTS
            // -----------------------------------------

            foreach (var movement in movements)
            {
                // Get and validate inventory lot.
                if (!lotCache.TryGetValue(
                    movement.LotId,
                    out var lot))
                {
                    lot = await _context.InventoryLots
                        .Include(l => l.Item)
                        .FirstOrDefaultAsync(
                            l => l.LotId == movement.LotId,
                            cancellationToken)
                        ?? throw new InvalidOperationException(
                            $"Inventory lot {movement.LotId} does not exist.");

                    lotCache.Add(movement.LotId, lot);
                }

                // Validate item.
                if (!lot.Item.IsActive)
                    throw new InvalidOperationException(
                        $"Item '{lot.Item.ItemCode}' is inactive.");

                // Validate unit of measure.
                if (!uomCache.TryGetValue(
                    movement.UomId,
                    out var uom))
                {
                    uom = await _context.UnitsOfMeasures
                        .FirstOrDefaultAsync(
                            u => u.UomId == movement.UomId,
                            cancellationToken)
                        ?? throw new InvalidOperationException(
                            $"Unit of measure {movement.UomId} does not exist.");

                    uomCache.Add(movement.UomId, uom);
                }

                if (!uom.IsActive)
                    throw new InvalidOperationException(
                        $"Unit of measure '{uom.UomCode}' is inactive.");

                // IMPORTANT:
                // Inventory balances must always use the item's base UOM.
                // Convert quantities before calling this service.
                if (movement.UomId != lot.Item.BaseUomId)
                {
                    throw new InvalidOperationException(
                        $"Invalid unit of measure for item '{lot.Item.ItemCode}'. " +
                        $"Expected base UOM ID {lot.Item.BaseUomId}, " +
                        $"received UOM ID {movement.UomId}. " +
                        "Convert the quantity before posting inventory.");
                }

                // Validate source bin.
                if (movement.FromBinId.HasValue)
                {
                    await ValidateBinAsync(
                        movement.FromBinId.Value,
                        binCache,
                        cancellationToken);
                }

                // Validate destination bin.
                if (movement.ToBinId.HasValue)
                {
                    await ValidateBinAsync(
                        movement.ToBinId.Value,
                        binCache,
                        cancellationToken);
                }

                // -----------------------------------------
                // 7. DEDUCT SOURCE STOCK
                // -----------------------------------------

                if (movement.FromBinId.HasValue)
                {
                    var sourceBalance = await GetBalanceAsync(
                        movement.LotId,
                        movement.FromBinId.Value,
                        movement.StockStatus,
                        balanceCache,
                        cancellationToken);

                    if (sourceBalance == null)
                    {
                        throw new InvalidOperationException(
                            $"No stock balance exists for lot {movement.LotId} " +
                            $"in bin {movement.FromBinId.Value}.");
                    }

                    if (sourceBalance.QuantityOnHand < 0 ||
                        sourceBalance.QuantityReserved < 0 ||
                        sourceBalance.QuantityReserved >
                        sourceBalance.QuantityOnHand)
                    {
                        throw new InvalidOperationException(
                            $"Invalid inventory balance detected for lot {movement.LotId}.");
                    }

                    var availableQuantity =
                        sourceBalance.QuantityOnHand -
                        sourceBalance.QuantityReserved;

                    if (availableQuantity < movement.Quantity)
                    {
                        throw new InvalidOperationException(
                            $"Insufficient available stock. " +
                            $"Lot: {movement.LotId}, " +
                            $"Bin: {movement.FromBinId}, " +
                            $"Available: {availableQuantity}, " +
                            $"Requested: {movement.Quantity}.");
                    }

                    sourceBalance.QuantityOnHand -= movement.Quantity;
                    sourceBalance.UpdatedAt = DateTime.UtcNow;
                }

                // -----------------------------------------
                // 8. ADD DESTINATION STOCK
                // -----------------------------------------

                if (movement.ToBinId.HasValue)
                {
                    var destinationBalance = await GetBalanceAsync(
                        movement.LotId,
                        movement.ToBinId.Value,
                        movement.StockStatus,
                        balanceCache,
                        cancellationToken);

                    if (destinationBalance == null)
                    {
                        destinationBalance = new InventoryBalance
                        {
                            LotId = movement.LotId,
                            BinId = movement.ToBinId.Value,
                            StockStatus = movement.StockStatus,
                            QuantityOnHand = movement.Quantity,
                            QuantityReserved = 0,
                            UpdatedAt = DateTime.UtcNow
                        };

                        _context.InventoryBalances.Add(
                            destinationBalance);

                        balanceCache.Add(
                            (
                                movement.LotId,
                                movement.ToBinId.Value,
                                movement.StockStatus
                            ),
                            destinationBalance);
                    }
                    else
                    {
                        destinationBalance.QuantityOnHand +=
                            movement.Quantity;

                        destinationBalance.UpdatedAt = DateTime.UtcNow;
                    }
                }
            }

            // -----------------------------------------
            // 9. CREATE INVENTORY TRANSACTION HEADER
            // -----------------------------------------

            var now = DateTime.UtcNow;

            var inventoryTransaction = new InventoryTransaction
            {
                TransactionNumber = transactionNumber,
                TransactionType = transactionType,
                TransactionDate = now,
                ReferenceNumber = referenceNumber,
                Remarks = remarks,
                Status = "POSTED",
                CreatedBy = createdBy,
                PostedBy = postedBy,
                PostedAt = now
            };

            // -----------------------------------------
            // 10. CREATE TRANSACTION LINES
            // -----------------------------------------

            foreach (var movement in movements)
            {
                inventoryTransaction.InventoryTransactionLines.Add(
                    new InventoryTransactionLine
                    {
                        LotId = movement.LotId,
                        FromBinId = movement.FromBinId,
                        ToBinId = movement.ToBinId,
                        Quantity = movement.Quantity,
                        UomId = movement.UomId,
                        StockStatus = movement.StockStatus,
                        LineRemarks = movement.Remarks
                    });
            }

            _context.InventoryTransactions.Add(
                inventoryTransaction);

            // -----------------------------------------
            // 11. SAVE AND COMMIT
            // -----------------------------------------

            await _context.SaveChangesAsync(cancellationToken);
            if (ownsTransaction && dbTransaction != null)
            {
                await dbTransaction.CommitAsync(cancellationToken);
            }
            return inventoryTransaction;
        }
        catch
        {
            if (ownsTransaction && dbTransaction != null)
            {
                await dbTransaction.RollbackAsync(cancellationToken);
                _context.ChangeTracker.Clear();
            }

            throw;
        }
    }

    // -----------------------------------------
    // VALIDATE STORAGE BIN
    // -----------------------------------------

    private async Task ValidateBinAsync(
        long binId,
        Dictionary<long, StorageBin> binCache,
        CancellationToken cancellationToken)
    {
        if (!binCache.TryGetValue(binId, out var bin))
        {
            bin = await _context.StorageBins
                .FirstOrDefaultAsync(
                    b => b.BinId == binId,
                    cancellationToken)
                ?? throw new InvalidOperationException(
                    $"Storage bin {binId} does not exist.");

            binCache.Add(binId, bin);
        }

        if (!bin.IsActive)
            throw new InvalidOperationException(
                $"Storage bin '{bin.BinCode}' is inactive.");
    }

    // -----------------------------------------
    // GET AND LOCK INVENTORY BALANCE
    // -----------------------------------------

    private async Task<InventoryBalance?> GetBalanceAsync(
        long lotId,
        long binId,
        string stockStatus,
        Dictionary<
            (long LotId, long BinId, string Status),
            InventoryBalance> balanceCache,
        CancellationToken cancellationToken)
    {
        var key = (lotId, binId, stockStatus);

        if (balanceCache.TryGetValue(key, out var cachedBalance))
            return cachedBalance;

        var balance = await _context.InventoryBalances
            .FromSqlInterpolated(
                $"""
                SELECT *
                FROM inventory_balances
                WHERE lot_id = {lotId}
                  AND bin_id = {binId}
                  AND stock_status = {stockStatus}
                FOR UPDATE
                """)
            .SingleOrDefaultAsync(cancellationToken);

        if (balance != null)
            balanceCache.Add(key, balance);

        return balance;
    }
}

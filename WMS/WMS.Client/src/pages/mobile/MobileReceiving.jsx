
import { useCallback, useEffect, useMemo, useState } from 'react'
import api from '../../services/api'
import './mobilereceiving.css'

const getErrorMessage = (error) =>
    error?.response?.data?.message ||
    error?.response?.data?.title ||
    error?.message ||
    'Something went wrong. Please try again.'

export default function MobileReceiving() {
    const [warehouses, setWarehouses] = useState([])
    const [bins, setBins] = useState([])
    const [lots, setLots] = useState([])

    const [warehouseId, setWarehouseId] = useState('')
    const [binId, setBinId] = useState('')

    const [poReference, setPoReference] = useState('')
    const [purchaseOrder, setPurchaseOrder] = useState(null)

    const [barcode, setBarcode] = useState('')
    const [scannedItem, setScannedItem] = useState(null)
    const [matchingLines, setMatchingLines] = useState([])
    const [selectedPoLine, setSelectedPoLine] = useState(null)

    const [quantity, setQuantity] = useState('')
    const [lotId, setLotId] = useState('')
    const [inspectionStatus, setInspectionStatus] = useState('PENDING')

    const [receiptLines, setReceiptLines] = useState([])
    const [deliveryReference, setDeliveryReference] = useState('')

    const [loading, setLoading] = useState(false)
    const [saving, setSaving] = useState(false)
    const [error, setError] = useState('')
    const [success, setSuccess] = useState('')

    const selectedWarehouse = useMemo(
        () => warehouses.find(
            warehouse => String(warehouse.warehouseId) === String(warehouseId)
        ),
        [warehouses, warehouseId]
    )

    const availableBins = useMemo(
        () => bins.filter(
            bin => Number(bin.warehouseId) === Number(warehouseId)
        ),
        [bins, warehouseId]
    )

    const availableLots = useMemo(
        () => lots.filter(
            lot => Number(lot.itemId) === Number(scannedItem?.itemId)
        ),
        [lots, scannedItem]
    )

    const loadInitialData = useCallback(async () => {
        setLoading(true)
        setError('')

        try {
            const [warehouseResponse, binResponse, lotResponse] =
                await Promise.all([
                    api.get('/warehouses'),
                    api.get('/storage-bins'),
                    api.get('/inventory-lots')
                ])

            const activeWarehouses = Array.isArray(warehouseResponse.data)
                ? warehouseResponse.data.filter(item => item.isActive)
                : []

            setWarehouses(activeWarehouses)

            if (activeWarehouses.length === 1) {
                setWarehouseId(String(activeWarehouses[0].warehouseId))
            } else {
                setWarehouseId('')
            }

            setBins(Array.isArray(binResponse.data)
                ? binResponse.data.filter(item => item.isActive)
                : [])

            setLots(Array.isArray(lotResponse.data)
                ? lotResponse.data
                : [])

            if (activeWarehouses.length === 0) {
                setError('You do not have access to an active receiving warehouse.')
            }
        } catch (err) {
            setError(getErrorMessage(err))
        } finally {
            setLoading(false)
        }
    }, [])

    useEffect(() => {
        loadInitialData()
    }, [loadInitialData])

    useEffect(() => {
        setBinId('')
    }, [warehouseId])

    const resetScannedItem = () => {
        setScannedItem(null)
        setMatchingLines([])
        setSelectedPoLine(null)
        setQuantity('')
        setLotId('')
        setInspectionStatus('PENDING')
    }

    const scanPurchaseOrder = async (event) => {
        event.preventDefault()

        if (!poReference.trim()) {
            setError('Enter or scan a purchase order number.')
            return
        }

        setLoading(true)
        setError('')
        setSuccess('')
        resetScannedItem()
        setReceiptLines([])
        setPurchaseOrder(null)

        try {
            const response = await api.get(
                `/receiving/purchase-orders/scan/${encodeURIComponent(
                    poReference.trim()
                )}`
            )

            if (!response.data?.success || !response.data?.purchaseOrder) {
                throw new Error(
                    response.data?.message || 'Purchase order could not be loaded.'
                )
            }

            setPurchaseOrder(response.data.purchaseOrder)
            setSuccess('Purchase order loaded successfully.')
        } catch (err) {
            setError(getErrorMessage(err))
        } finally {
            setLoading(false)
        }
    }

    const scanItem = async (event) => {
        event.preventDefault()

        if (!purchaseOrder) {
            setError('Scan a purchase order first.')
            return
        }

        if (!barcode.trim()) {
            setError('Enter or scan an item barcode.')
            return
        }

        setLoading(true)
        setError('')
        setSuccess('')
        resetScannedItem()

        try {
            const response = await api.get(
                `/receiving/purchase-orders/${purchaseOrder.purchaseOrderId}/scan-item/${encodeURIComponent(
                    barcode.trim()
                )}`
            )

            const result = response.data

            if (!result?.success) {
                throw new Error(
                    result?.message || 'The scanned item could not be matched.'
                )
            }

            setScannedItem(result.item)

            if (result.requiresLineSelection) {
                setMatchingLines(result.matchingLines || [])
                setSuccess('Multiple PO lines match this item. Select the correct line.')
            } else {
                setSelectedPoLine(result.poLine)
                setSuccess('Item matched to the purchase order.')
            }

            setBarcode('')
        } catch (err) {
            const responseData = err?.response?.data

            if (responseData?.requiresLineSelection) {
                setScannedItem(responseData.item || null)
                setMatchingLines(responseData.matchingLines || [])
                setSuccess('Select the correct purchase order line.')
            } else {
                setError(getErrorMessage(err))
            }
        } finally {
            setLoading(false)
        }
    }

    const selectPurchaseOrderLine = (line) => {
        setSelectedPoLine(line)
        setMatchingLines([])
        setSuccess(`PO line ${line.poLineId} selected.`)
        setError('')
    }

    const addReceiptLine = () => {
        setError('')
        setSuccess('')

        if (warehouses.length === 0) {
            setError('You do not have access to an active receiving warehouse.')
            return
        }

        if (!scannedItem || !selectedPoLine) {
            setError('Scan an item and select its purchase order line first.')
            return
        }

        if (!warehouseId || !selectedWarehouse) {
            setError('Select a valid receiving warehouse.')
            return
        }

        if (!binId) {
            setError('Select a receiving bin.')
            return
        }

        const receivedQuantity = Number(quantity)

        if (!Number.isFinite(receivedQuantity) || receivedQuantity <= 0) {
            setError('Enter a valid received quantity greater than zero.')
            return
        }

        if (!lotId) {
            setError('Select an inventory lot for this item.')
            return
        }

        const selectedLot = availableLots.find(
            lot => Number(lot.lotId) === Number(lotId)
        )

        if (!selectedLot) {
            setError('The selected lot does not belong to the scanned item.')
            return
        }

        const remainingQuantity =
            Number(selectedPoLine.orderedQuantity || 0) -
            Number(selectedPoLine.receivedQuantity || 0) -
            Number(selectedPoLine.draftQuantity || 0)

        const alreadyAdded = receiptLines
            .filter(line => Number(line.poLineId) === Number(selectedPoLine.poLineId))
            .reduce((total, line) => total + Number(line.receivedQuantity), 0)

        if (receivedQuantity + alreadyAdded > remainingQuantity) {
            setError(
                `Quantity exceeds the remaining PO quantity of ${Math.max(
                    remainingQuantity - alreadyAdded,
                    0
                )}.`
            )
            return
        }

        const duplicateLine = receiptLines.some(line =>
            Number(line.poLineId) === Number(selectedPoLine.poLineId) &&
            Number(line.lotId) === Number(lotId) &&
            Number(line.receivingBinId) === Number(binId)
        )

        if (duplicateLine) {
            setError('This PO line, lot, and bin combination is already in the receipt.')
            return
        }

        setReceiptLines(current => [
            ...current,
            {
                itemId: scannedItem.itemId,
                itemCode: scannedItem.itemCode,
                itemName: scannedItem.itemName,
                poLineId: selectedPoLine.poLineId,
                uomId: selectedPoLine.uomId,
                uomCode: selectedPoLine.uomCode,
                receivedQuantity,
                lotId: Number(lotId),
                lotBatchCode: selectedLot.batchCode,
                receivingBinId: Number(binId),
                binCode: availableBins.find(
                    bin => Number(bin.binId) === Number(binId)
                )?.binCode,
                inspectionStatus
            }
        ])

        resetScannedItem()
        setSuccess('Item added to the receiving list.')
    }

    const removeReceiptLine = (index) => {
        setReceiptLines(current =>
            current.filter((_, lineIndex) => lineIndex !== index)
        )
    }

    const saveReceipt = async () => {
        setError('')
        setSuccess('')

        if (warehouses.length === 0) {
            setError('You do not have access to an active receiving warehouse.')
            return
        }

        if (!purchaseOrder) {
            setError('Load a purchase order before saving.')
            return
        }

        if (!warehouseId || !selectedWarehouse) {
            setError('Select a valid receiving warehouse.')
            return
        }

        if (receiptLines.length === 0) {
            setError('Add at least one received item.')
            return
        }

        setSaving(true)

        try {
            const receiptNumber = `GR-${Date.now()}`

            const payload = {
                receiptNumber,
                purchaseOrderId: purchaseOrder.purchaseOrderId,
                warehouseId: Number(warehouseId),
                receiptDate: new Date().toISOString(),
                deliveryReference: deliveryReference.trim() || null,
                lines: receiptLines.map(line => ({
                    itemId: line.itemId,
                    lotId: line.lotId,
                    poLineId: line.poLineId,
                    receivedQuantity: line.receivedQuantity,
                    uomId: line.uomId,
                    receivingBinId: line.receivingBinId,
                    inspectionStatus: line.inspectionStatus
                }))
            }

            const response = await api.post('/goods-receipts', payload)

            setSuccess(
                `Goods receipt ${response.data?.receiptNumber || receiptNumber} created successfully as a draft.`
            )

            setReceiptLines([])
            setPurchaseOrder(null)
            setPoReference('')
            setDeliveryReference('')
            resetScannedItem()
        } catch (err) {
            setError(getErrorMessage(err))
        } finally {
            setSaving(false)
        }
    }

    return (
        <main className="mobile-receiving">
            <header className="mobile-receiving-header">
                <div>
                    <h1>Mobile Receiving</h1>
                    <p>Scan purchase orders and record delivered items.</p>
                </div>
            </header>

            {error && (
                <div className="receiving-alert receiving-alert-error" role="alert">
                    {error}
                </div>
            )}

            {success && (
                <div className="receiving-alert receiving-alert-success" role="status">
                    {success}
                </div>
            )}

            <section className="receiving-card">
                <h2>1. Receiving Location</h2>

                <label htmlFor="receiving-warehouse">Warehouse</label>

                {warehouses.length === 1 ? (
                    <input
                        id="receiving-warehouse"
                        type="text"
                        value={`${warehouses[0].warehouseCode} - ${warehouses[0].warehouseName}`}
                        readOnly
                        aria-readonly="true"
                    />
                ) : (
                    <select
                        id="receiving-warehouse"
                        value={warehouseId}
                        onChange={event => setWarehouseId(event.target.value)}
                        disabled={loading || !!purchaseOrder || warehouses.length === 0}
                    >
                        <option value="">Select warehouse</option>
                        {warehouses.map(warehouse => (
                            <option
                                key={warehouse.warehouseId}
                                value={warehouse.warehouseId}
                            >
                                {warehouse.warehouseCode} - {warehouse.warehouseName}
                            </option>
                        ))}
                    </select>
                )}

                {warehouses.length === 0 && !loading && (
                    <p className="receiving-help">
                        No active warehouse is available to your account.
                        Contact your warehouse administrator if you believe this is incorrect.
                    </p>
                )}

                {warehouses.length === 1 && (
                    <p className="receiving-help">
                        Your account has access to one warehouse. The receiving
                        location is automatically selected.
                    </p>
                )}

                <label htmlFor="receiving-bin">Receiving Bin</label>
                <select
                    id="receiving-bin"
                    value={binId}
                    onChange={event => setBinId(event.target.value)}
                    disabled={!warehouseId || loading || !!purchaseOrder}
                >
                    <option value="">Select receiving bin</option>
                    {availableBins.map(bin => (
                        <option key={bin.binId} value={bin.binId}>
                            {bin.binCode} - {bin.binName}
                        </option>
                    ))}
                </select>

                {warehouseId && availableBins.length === 0 && (
                    <p className="receiving-help">
                        No active bins are available for this warehouse.
                    </p>
                )}
            </section>

            {warehouses.length > 0 && (
                <>
                    <section className="receiving-card">
                        <h2>2. Purchase Order</h2>

                        <form onSubmit={scanPurchaseOrder}>
                            <label htmlFor="po-reference">
                                Purchase Order Number
                            </label>

                            <div className="receiving-input-row">
                                <input
                                    id="po-reference"
                                    value={poReference}
                                    onChange={event => setPoReference(event.target.value)}
                                    placeholder="Scan or enter PO number"
                                    disabled={loading}
                                />

                                <button type="submit" disabled={loading}>
                                    Load PO
                                </button>
                            </div>
                        </form>

                        {purchaseOrder && (
                            <div className="receiving-detail">
                                <strong>
                                    {purchaseOrder.poNumber || purchaseOrder.purchaseOrderNumber}
                                </strong>
                                <span>
                                    Supplier: {purchaseOrder.supplierName || 'N/A'}
                                </span>
                                <span>
                                    Status: {purchaseOrder.status || 'N/A'}
                                </span>
                            </div>
                        )}
                    </section>

                    <section className="receiving-card">
                        <h2>3. Scan Items</h2>

                        <form onSubmit={scanItem}>
                            <label htmlFor="item-barcode">Item Barcode</label>

                            <div className="receiving-input-row">
                                <input
                                    id="item-barcode"
                                    value={barcode}
                                    onChange={event => setBarcode(event.target.value)}
                                    placeholder="Scan or enter item barcode"
                                    disabled={!purchaseOrder || loading}
                                />

                                <button
                                    type="submit"
                                    disabled={!purchaseOrder || loading}
                                >
                                    Scan Item
                                </button>
                            </div>
                        </form>

                        {scannedItem && (
                            <div className="receiving-detail">
                                <strong>{scannedItem.itemCode}</strong>
                                <span>{scannedItem.itemName}</span>
                                <span>
                                    Barcode: {scannedItem.barcode || barcode || 'N/A'}
                                </span>
                            </div>
                        )}

                        {matchingLines.length > 0 && (
                            <div className="receiving-line-selection">
                                <h3>Select the matching PO line</h3>

                                {matchingLines.map(line => (
                                    <button
                                        type="button"
                                        className="receiving-option"
                                        key={line.poLineId}
                                        onClick={() => selectPurchaseOrderLine(line)}
                                    >
                                        <strong>PO Line #{line.poLineId}</strong>
                                        <span>
                                            Ordered: {line.orderedQuantity} {line.uomCode}
                                        </span>
                                        <span>
                                            Received: {line.receivedQuantity}
                                        </span>
                                        <span>
                                            Draft: {line.draftQuantity}
                                        </span>
                                        <span>
                                            Remaining: {
                                                Number(line.orderedQuantity) -
                                                Number(line.receivedQuantity) -
                                                Number(line.draftQuantity)
                                            }
                                        </span>
                                    </button>
                                ))}
                            </div>
                        )}

                        {selectedPoLine && (
                            <div className="receiving-item-entry">
                                <h3>Receiving Details</h3>

                                <div className="receiving-detail">
                                    <strong>PO Line #{selectedPoLine.poLineId}</strong>
                                    <span>
                                        UOM: {selectedPoLine.uomCode || selectedPoLine.uomId}
                                    </span>
                                    <span>
                                        Remaining: {
                                            Number(selectedPoLine.orderedQuantity) -
                                            Number(selectedPoLine.receivedQuantity) -
                                            Number(selectedPoLine.draftQuantity)
                                        }
                                    </span>
                                </div>

                                <label htmlFor="received-quantity">
                                    Actual Received Quantity
                                </label>
                                <input
                                    id="received-quantity"
                                    type="number"
                                    min="0.000001"
                                    step="0.000001"
                                    value={quantity}
                                    onChange={event => setQuantity(event.target.value)}
                                    placeholder="Enter quantity"
                                />

                                <label htmlFor="inventory-lot">Inventory Lot</label>
                                <select
                                    id="inventory-lot"
                                    value={lotId}
                                    onChange={event => setLotId(event.target.value)}
                                >
                                    <option value="">Select existing lot</option>
                                    {availableLots.map(lot => (
                                        <option key={lot.lotId} value={lot.lotId}>
                                            {lot.batchCode || `Lot #${lot.lotId}`}
                                            {lot.expiryDate
                                                ? ` - Expiry: ${String(lot.expiryDate).slice(0, 10)}`
                                                : ''}
                                        </option>
                                    ))}
                                </select>

                                {availableLots.length === 0 && (
                                    <p className="receiving-help">
                                        No existing inventory lots are registered for this item.
                                        This screen currently requires an existing lot.
                                    </p>
                                )}

                                <label htmlFor="inspection-status">
                                    Inspection Status
                                </label>
                                <select
                                    id="inspection-status"
                                    value={inspectionStatus}
                                    onChange={event => setInspectionStatus(event.target.value)}
                                >
                                    <option value="PENDING">Pending</option>
                                    <option value="QUARANTINED">Quarantined</option>
                                </select>

                                <button
                                    type="button"
                                    onClick={addReceiptLine}
                                    disabled={availableLots.length === 0}
                                >
                                    Add Item to Receipt
                                </button>
                            </div>
                        )}
                    </section>

                    <section className="receiving-card">
                        <h2>4. Delivery Information</h2>

                        <label htmlFor="delivery-reference">
                            Delivery Note / ASN Reference
                        </label>
                        <input
                            id="delivery-reference"
                            value={deliveryReference}
                            onChange={event => setDeliveryReference(event.target.value)}
                            placeholder="Enter delivery note or ASN number"
                        />
                    </section>

                    <section className="receiving-card">
                        <h2>5. Receipt Items ({receiptLines.length})</h2>

                        {receiptLines.length === 0 ? (
                            <p className="receiving-empty">
                                No items have been added yet.
                            </p>
                        ) : (
                            <div className="receiving-items">
                                {receiptLines.map((line, index) => (
                                    <article
                                        className="receiving-item"
                                        key={`${line.poLineId}-${line.lotId}-${line.receivingBinId}-${index}`}
                                    >
                                        <div>
                                            <strong>{line.itemCode}</strong>
                                            <span>{line.itemName}</span>
                                            <span>
                                                PO Line: #{line.poLineId}
                                            </span>
                                            <span>
                                                Quantity: {line.receivedQuantity} {line.uomCode}
                                            </span>
                                            <span>
                                                Lot: {line.lotBatchCode || line.lotId}
                                            </span>
                                            <span>Bin: {line.binCode}</span>
                                            <span>
                                                Inspection: {line.inspectionStatus}
                                            </span>
                                        </div>

                                        <button
                                            type="button"
                                            className="receiving-remove-button"
                                            onClick={() => removeReceiptLine(index)}
                                        >
                                            Remove
                                        </button>
                                    </article>
                                ))}
                            </div>
                        )}

                        <button
                            type="button"
                            className="receiving-save-button"
                            onClick={saveReceipt}
                            disabled={saving || receiptLines.length === 0}
                        >
                            {saving ? 'Saving Receipt...' : 'Save Goods Receipt Draft'}
                        </button>

                        <p className="receiving-help">
                            Saving creates a draft goods receipt. Inventory is not
                            posted by this action.
                        </p>
                    </section>
                </>
            )}

            {loading && (
                <div className="receiving-loading">
                    Loading...
                </div>
            )}
        </main>
    )
}


import { useEffect, useMemo, useState } from 'react'
import api from '../../../services/api'
import './orderallocation.css'

const getValue = (obj, name) =>
    obj?.[name] ?? obj?.[name.charAt(0).toLowerCase() + name.slice(1)]

const getArray = data => {
    if (Array.isArray(data)) return data
    if (Array.isArray(data?.$values)) return data.$values
    if (Array.isArray(data?.data)) return data.data
    if (Array.isArray(data?.data?.$values)) return data.data.$values
    return []
}

const getError = error =>
    error.response?.data?.message ||
    error.response?.data?.title ||
    error.message ||
    'An unexpected error occurred.'

const formatDate = value => {
    if (!value) return '—'

    const date = new Date(value)
    return Number.isNaN(date.getTime())
        ? String(value).slice(0, 10)
        : date.toLocaleDateString()
}

const formatQuantity = value =>
    Number(value || 0).toLocaleString(undefined, {
        maximumFractionDigits: 6
    })

const statusClass = status => {
    switch (String(status || '').toUpperCase()) {
        case 'DRAFT':
            return 'oa-status-draft'
        case 'ALLOCATED':
            return 'oa-status-allocated'
        case 'PICKED':
            return 'oa-status-picked'
        case 'PACKED':
            return 'oa-status-packed'
        case 'DISPATCHED':
            return 'oa-status-dispatched'
        case 'DELIVERED':
            return 'oa-status-delivered'
        case 'CANCELLED':
            return 'oa-status-cancelled'
        default:
            return 'oa-status-default'
    }
}

function OrderAllocationPage() {
    const [orders, setOrders] = useState([])
    const [allocations, setAllocations] = useState([])

    const [selectedOrder, setSelectedOrder] = useState(null)

    const [loading, setLoading] = useState(true)
    const [allocationLoading, setAllocationLoading] = useState(false)
    const [processing, setProcessing] = useState(false)

    const [searchTerm, setSearchTerm] = useState('')
    const [statusFilter, setStatusFilter] = useState('ALL')

    const [error, setError] = useState('')
    const [success, setSuccess] = useState('')

    const loadOrders = async () => {
        try {
            setLoading(true)
            setError('')

            const response = await api.get('/sales-orders')
            setOrders(getArray(response.data))
        } catch (err) {
            setError(getError(err))
        } finally {
            setLoading(false)
        }
    }

    const loadAllocations = async orderId => {
        try {
            setAllocationLoading(true)

            const response = await api.get(
                `/sales-orders/${orderId}/allocation`
            )

            setAllocations(getArray(response.data))
        } catch (err) {
            setAllocations([])
            setError(getError(err))
        } finally {
            setAllocationLoading(false)
        }
    }

    useEffect(() => {
        loadOrders()
    }, [])

    const filteredOrders = useMemo(() => {
        return orders.filter(order => {
            const orderNumber = String(
                getValue(order, 'SalesOrderNumber') || ''
            ).toLowerCase()

            const customer = String(
                getValue(order, 'CustomerName') || ''
            ).toLowerCase()

            const warehouse = String(
                getValue(order, 'WarehouseName') || ''
            ).toLowerCase()

            const status = String(
                getValue(order, 'Status') || ''
            ).toUpperCase()

            const matchesSearch =
                orderNumber.includes(searchTerm.toLowerCase()) ||
                customer.includes(searchTerm.toLowerCase()) ||
                warehouse.includes(searchTerm.toLowerCase())

            const matchesStatus =
                statusFilter === 'ALL' || status === statusFilter

            return matchesSearch && matchesStatus
        })
    }, [orders, searchTerm, statusFilter])

    const draftCount = orders.filter(
        o => getValue(o, 'Status') === 'DRAFT'
    ).length

    const allocatedCount = orders.filter(
        o => getValue(o, 'Status') === 'ALLOCATED'
    ).length

    const totalCount = orders.length

    const openOrder = async order => {
        setSelectedOrder(order)
        setAllocations([])
        setError('')
        setSuccess('')

        if (getValue(order, 'Status') === 'ALLOCATED') {
            await loadAllocations(getValue(order, 'SalesOrderId'))
        }
    }

    const closeDetails = () => {
        if (processing) return

        setSelectedOrder(null)
        setAllocations([])
        setError('')
        setSuccess('')
    }

    const handleAllocate = async () => {
        if (!selectedOrder) return

        const orderId = getValue(selectedOrder, 'SalesOrderId')
        const orderNumber = getValue(selectedOrder, 'SalesOrderNumber')

        const confirmed = window.confirm(
            `Allocate available inventory for ${orderNumber}?\n\n` +
            'The system will reserve stock according to the item stock rotation method (FIFO or FEFO).'
        )

        if (!confirmed) return

        try {
            setProcessing(true)
            setError('')
            setSuccess('')

            const response = await api.post(
                `/sales-orders/${orderId}/allocation`
            )

            setSuccess(
                response.data?.message ||
                'Inventory successfully allocated.'
            )

            await loadOrders()

            const updatedOrderResponse = await api.get(
                `/sales-orders/${orderId}`
            )

            setSelectedOrder(updatedOrderResponse.data)

            await loadAllocations(orderId)
        } catch (err) {
            setError(getError(err))
        } finally {
            setProcessing(false)
        }
    }

    const handleRelease = async () => {
        if (!selectedOrder) return

        const orderId = getValue(selectedOrder, 'SalesOrderId')
        const orderNumber = getValue(selectedOrder, 'SalesOrderNumber')

        const confirmed = window.confirm(
            `Release inventory reservations for ${orderNumber}?\n\n` +
            'This will return the reserved quantities to available inventory.'
        )

        if (!confirmed) return

        try {
            setProcessing(true)
            setError('')
            setSuccess('')

            const response = await api.delete(
                `/sales-orders/${orderId}/allocation`
            )

            setSuccess(
                response.data?.message ||
                'Inventory reservations successfully released.'
            )

            await loadOrders()

            const updatedOrderResponse = await api.get(
                `/sales-orders/${orderId}`
            )

            setSelectedOrder(updatedOrderResponse.data)
            setAllocations([])
        } catch (err) {
            setError(getError(err))
        } finally {
            setProcessing(false)
        }
    }

    const orderLines = getArray(
        getValue(selectedOrder, 'Lines')
    )

    const totalReserved = allocations.reduce(
        (total, allocation) =>
            total + Number(getValue(allocation, 'ReservedQuantity') || 0),
        0
    )

    return (
        <div className="oa-page">

            <div className="oa-header">
                <div>
                    <h1>Order Allocation</h1>
                    <p>
                        Reserve available warehouse inventory for customer orders.
                    </p>
                </div>

                <button
                    className="oa-refresh-btn"
                    onClick={loadOrders}
                    disabled={loading}
                >
                    ↻ Refresh
                </button>
            </div>

            <div className="oa-summary">

                <div className="oa-summary-card">
                    <span>Total Sales Orders</span>
                    <strong>{totalCount}</strong>
                </div>

                <div className="oa-summary-card">
                    <span>Pending Allocation</span>
                    <strong>{draftCount}</strong>
                </div>

                <div className="oa-summary-card">
                    <span>Allocated Orders</span>
                    <strong>{allocatedCount}</strong>
                </div>

            </div>

            {error && (
                <div className="oa-alert oa-alert-error">
                    {error}
                    <button onClick={() => setError('')}>×</button>
                </div>
            )}

            {success && !selectedOrder && (
                <div className="oa-alert oa-alert-success">
                    {success}
                    <button onClick={() => setSuccess('')}>×</button>
                </div>
            )}

            <div className="oa-toolbar">

                <input
                    type="text"
                    placeholder="Search order number, customer or warehouse..."
                    value={searchTerm}
                    onChange={e => setSearchTerm(e.target.value)}
                />

                <select
                    value={statusFilter}
                    onChange={e => setStatusFilter(e.target.value)}
                >
                    <option value="ALL">All Statuses</option>
                    <option value="DRAFT">Draft</option>
                    <option value="ALLOCATED">Allocated</option>
                    <option value="PICKED">Picked</option>
                    <option value="PACKED">Packed</option>
                    <option value="DISPATCHED">Dispatched</option>
                    <option value="DELIVERED">Delivered</option>
                    <option value="CANCELLED">Cancelled</option>
                </select>

            </div>

            <div className="oa-table-container">
                <table className="oa-table">
                    <thead>
                        <tr>
                            <th>Sales Order</th>
                            <th>Customer</th>
                            <th>Warehouse</th>
                            <th>Order Date</th>
                            <th>Delivery Date</th>
                            <th>Items</th>
                            <th>Status</th>
                            <th>Action</th>
                        </tr>
                    </thead>

                    <tbody>
                        {loading ? (
                            <tr>
                                <td colSpan="8" className="oa-empty">
                                    Loading sales orders...
                                </td>
                            </tr>
                        ) : filteredOrders.length === 0 ? (
                            <tr>
                                <td colSpan="8" className="oa-empty">
                                    No sales orders found.
                                </td>
                            </tr>
                        ) : (
                            filteredOrders.map(order => {
                                const orderId = getValue(order, 'SalesOrderId')
                                const status = getValue(order, 'Status')
                                const lines = getArray(getValue(order, 'Lines'))

                                return (
                                    <tr key={orderId}>
                                        <td className="oa-order-number">
                                            {getValue(order, 'SalesOrderNumber')}
                                        </td>

                                        <td>
                                            {getValue(order, 'CustomerName')}
                                        </td>

                                        <td>
                                            {getValue(order, 'WarehouseName')}
                                        </td>

                                        <td>
                                            {formatDate(getValue(order, 'OrderDate'))}
                                        </td>

                                        <td>
                                            {formatDate(
                                                getValue(order, 'RequestedDeliveryDate')
                                            )}
                                        </td>

                                        <td>{lines.length}</td>

                                        <td>
                                            <span className={`oa-status ${statusClass(status)}`}>
                                                {status}
                                            </span>
                                        </td>

                                        <td>
                                            <button
                                                className="oa-view-btn"
                                                onClick={() => openOrder(order)}
                                            >
                                                View / Allocate
                                            </button>
                                        </td>
                                    </tr>
                                )
                            })
                        )}
                    </tbody>
                </table>
            </div>

            {selectedOrder && (
                <div
                    className="oa-modal-overlay"
                    onMouseDown={e => {
                        if (e.target === e.currentTarget) closeDetails()
                    }}
                >
                    <div className="oa-modal">

                        <div className="oa-modal-header">
                            <div>
                                <h2>Order Allocation</h2>
                                <p>
                                    {getValue(selectedOrder, 'SalesOrderNumber')}
                                </p>
                            </div>

                            <button
                                className="oa-close-btn"
                                onClick={closeDetails}
                                disabled={processing}
                            >
                                ×
                            </button>
                        </div>

                        <div className="oa-modal-body">

                            {error && (
                                <div className="oa-alert oa-alert-error">
                                    {error}
                                    <button onClick={() => setError('')}>×</button>
                                </div>
                            )}

                            {success && (
                                <div className="oa-alert oa-alert-success">
                                    {success}
                                    <button onClick={() => setSuccess('')}>×</button>
                                </div>
                            )}

                            <div className="oa-order-info">
                                <div>
                                    <span>Customer</span>
                                    <strong>
                                        {getValue(selectedOrder, 'CustomerName')}
                                    </strong>
                                </div>

                                <div>
                                    <span>Warehouse</span>
                                    <strong>
                                        {getValue(selectedOrder, 'WarehouseName')}
                                    </strong>
                                </div>

                                <div>
                                    <span>Order Date</span>
                                    <strong>
                                        {formatDate(getValue(selectedOrder, 'OrderDate'))}
                                    </strong>
                                </div>

                                <div>
                                    <span>Status</span>
                                    <strong>
                                        <span className={`oa-status ${statusClass(getValue(selectedOrder, 'Status'))}`}>
                                            {getValue(selectedOrder, 'Status')}
                                        </span>
                                    </strong>
                                </div>
                            </div>

                            <h3>Order Items</h3>

                            <div className="oa-table-container">
                                <table className="oa-table">
                                    <thead>
                                        <tr>
                                            <th>Item Code</th>
                                            <th>Item Name</th>
                                            <th>Ordered Quantity</th>
                                            <th>UOM</th>
                                        </tr>
                                    </thead>

                                    <tbody>
                                        {orderLines.map(line => (
                                            <tr key={getValue(line, 'SalesOrderLineId')}>
                                                <td>{getValue(line, 'ItemCode')}</td>
                                                <td>{getValue(line, 'ItemName')}</td>
                                                <td>
                                                    {formatQuantity(
                                                        getValue(line, 'OrderedQuantity')
                                                    )}
                                                </td>
                                                <td>{getValue(line, 'UomCode')}</td>
                                            </tr>
                                        ))}
                                    </tbody>
                                </table>
                            </div>

                            <div className="oa-allocation-heading">
                                <div>
                                    <h3>Inventory Reservations</h3>
                                    <p>
                                        Reserved stock by lot and storage bin.
                                    </p>
                                </div>

                                <div className="oa-reserved-total">
                                    Total Reserved: {formatQuantity(totalReserved)}
                                </div>
                            </div>

                            {allocationLoading ? (
                                <div className="oa-empty">
                                    Loading reservations...
                                </div>
                            ) : allocations.length === 0 ? (
                                <div className="oa-empty oa-empty-panel">
                                    No inventory reservations found.
                                </div>
                            ) : (
                                <div className="oa-table-container">
                                    <table className="oa-table">
                                        <thead>
                                            <tr>
                                                <th>Item</th>
                                                <th>Batch / Lot</th>
                                                <th>Expiry Date</th>
                                                <th>Zone</th>
                                                <th>Bin</th>
                                                <th>Reserved Quantity</th>
                                                <th>Reservation Status</th>
                                            </tr>
                                        </thead>

                                        <tbody>
                                            {allocations.map(allocation => (
                                                <tr key={getValue(allocation, 'ReservationId')}>
                                                    <td>
                                                        <strong>
                                                            {getValue(allocation, 'ItemCode')}
                                                        </strong>
                                                        <small>
                                                            {getValue(allocation, 'ItemName')}
                                                        </small>
                                                    </td>

                                                    <td>
                                                        {getValue(allocation, 'BatchCode')}
                                                    </td>

                                                    <td>
                                                        {formatDate(
                                                            getValue(allocation, 'ExpiryDate')
                                                        )}
                                                    </td>

                                                    <td>
                                                        {getValue(allocation, 'ZoneCode')}
                                                    </td>

                                                    <td>
                                                        {getValue(allocation, 'BinCode')}
                                                    </td>

                                                    <td>
                                                        {formatQuantity(
                                                            getValue(allocation, 'ReservedQuantity')
                                                        )}
                                                    </td>

                                                    <td>
                                                        <span className={`oa-status ${getValue(allocation, 'Status') === 'ACTIVE' ? 'oa-status-allocated' : 'oa-status-default'}`}>
                                                            {getValue(allocation, 'Status')}
                                                        </span>
                                                    </td>
                                                </tr>
                                            ))}
                                        </tbody>
                                    </table>
                                </div>
                            )}

                        </div>

                        <div className="oa-modal-footer">

                            {getValue(selectedOrder, 'Status') === 'DRAFT' && (
                                <button
                                    className="oa-primary-btn"
                                    onClick={handleAllocate}
                                    disabled={processing || allocationLoading}
                                >
                                    {processing ? 'Allocating...' : 'Allocate Inventory'}
                                </button>
                            )}

                            {getValue(selectedOrder, 'Status') === 'ALLOCATED' && (
                                <button
                                    className="oa-danger-btn"
                                    onClick={handleRelease}
                                    disabled={processing || allocationLoading}
                                >
                                    {processing ? 'Releasing...' : 'Release Allocation'}
                                </button>
                            )}

                            <button
                                className="oa-secondary-btn"
                                onClick={closeDetails}
                                disabled={processing}
                            >
                                Close
                            </button>

                        </div>

                    </div>
                </div>
            )}

        </div>
    )
}

export default OrderAllocationPage

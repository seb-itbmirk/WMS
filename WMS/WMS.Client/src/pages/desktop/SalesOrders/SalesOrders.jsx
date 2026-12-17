
import { useEffect, useMemo, useState } from 'react'
import api from '../../../services/api'
import './salesorders.css'

const getValue = (obj, name) =>
    obj?.[name] ?? obj?.[name.charAt(0).toLowerCase() + name.slice(1)]

const getArray = (data) =>
    Array.isArray(data) ? data :
    Array.isArray(data?.$values) ? data.$values :
    Array.isArray(data?.data) ? data.data :
    Array.isArray(data?.data?.$values) ? data.data.$values : []

const errorMessage = (err) =>
    typeof err?.response?.data === 'string'
        ? err.response.data
        : err?.response?.data?.message ||
          err?.response?.data?.title ||
          err?.message ||
          'An unexpected error occurred.'

const today = () => {
    const d = new Date()
    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}

const blankLine = (rowKey = 1) => ({
    rowKey,
    itemId: '',
    orderedQuantity: '',
    uomId: '',
    remarks: ''
})

const blankOrder = () => ({
    customerId: '',
    warehouseId: '',
    orderDate: today(),
    requestedDeliveryDate: '',
    remarks: '',
    lines: [blankLine()]
})

const dateText = (value) => {
    if (!value) return '—'
    const date = new Date(`${String(value).slice(0, 10)}T00:00:00`)
    return Number.isNaN(date.getTime())
        ? String(value).slice(0, 10)
        : date.toLocaleDateString('en-US', {
            year: 'numeric',
            month: 'short',
            day: 'numeric'
        })
}

const statusClass = (status) => ({
    DRAFT: 'so-status-draft',
    ALLOCATED: 'so-status-allocated',
    PICKED: 'so-status-picked',
    PACKED: 'so-status-packed',
    DISPATCHED: 'so-status-dispatched',
    DELIVERED: 'so-status-delivered',
    CANCELLED: 'so-status-cancelled'
}[String(status || '').toUpperCase()] || 'so-status-default')

function SalesOrdersPage() {
    const [orders, setOrders] = useState([])
    const [customers, setCustomers] = useState([])
    const [warehouses, setWarehouses] = useState([])
    const [items, setItems] = useState([])
    const [units, setUnits] = useState([])

    const [loading, setLoading] = useState(true)
    const [optionsLoading, setOptionsLoading] = useState(false)
    const [saving, setSaving] = useState(false)

    const [error, setError] = useState('')
    const [success, setSuccess] = useState('')

    const [searchTerm, setSearchTerm] = useState('')
    const [filterStatus, setFilterStatus] = useState('ALL')

    const [showCreateModal, setShowCreateModal] = useState(false)
    const [showDetailsModal, setShowDetailsModal] = useState(false)

    const [selectedOrder, setSelectedOrder] = useState(null)
    const [createForm, setCreateForm] = useState(blankOrder)

    const loadOrders = async () => {
        try {
            setLoading(true)
            const response = await api.get('/sales-orders')
            setOrders(getArray(response.data))
            setError('')
        } catch (err) {
            setError(errorMessage(err))
        } finally {
            setLoading(false)
        }
    }

    const loadDropdownData = async () => {
        setOptionsLoading(true)

        const results = await Promise.allSettled([
            api.get('/customers/active'),
            api.get('/warehouses'),
            api.get('/items'),
            api.get('/units-of-measure')
        ])

        if (results[0].status === 'fulfilled')
            setCustomers(getArray(results[0].value.data))

        if (results[1].status === 'fulfilled')
            setWarehouses(getArray(results[1].value.data))

        if (results[2].status === 'fulfilled')
            setItems(getArray(results[2].value.data).filter(x =>
                getValue(x, 'IsActive') !== false
            ))

        if (results[3].status === 'fulfilled')
            setUnits(getArray(results[3].value.data).filter(x =>
                getValue(x, 'IsActive') !== false
            ))

        const failed = results.find(x => x.status === 'rejected')
        if (failed) setError(errorMessage(failed.reason))

        setOptionsLoading(false)
    }

    useEffect(() => {
        loadOrders()
        loadDropdownData()
    }, [])

    const customerName = (id) => {
        const customer = customers.find(x =>
            Number(getValue(x, 'CustomerId')) === Number(id)
        )

        return customer
            ? `${getValue(customer, 'CustomerCode')} - ${getValue(customer, 'CustomerName')}`
            : `Customer #${id}`
    }

    const warehouseName = (id) => {
        const warehouse = warehouses.find(x =>
            Number(getValue(x, 'WarehouseId')) === Number(id)
        )

        return warehouse
            ? `${getValue(warehouse, 'WarehouseCode')} - ${getValue(warehouse, 'WarehouseName')}`
            : `Warehouse #${id}`
    }

    const filteredOrders = useMemo(() => {
        return orders.filter(order => {
            const orderNumber = String(
                getValue(order, 'SalesOrderNumber') ||
                getValue(order, 'OrderNumber') || ''
            ).toLowerCase()

            const customer = customerName(
                getValue(order, 'CustomerId')
            ).toLowerCase()

            const status = String(
                getValue(order, 'Status') || ''
            ).toUpperCase()

            const matchesSearch =
                orderNumber.includes(searchTerm.toLowerCase()) ||
                customer.includes(searchTerm.toLowerCase())

            const matchesStatus =
                filterStatus === 'ALL' || status === filterStatus

            return matchesSearch && matchesStatus
        })
    }, [orders, customers, searchTerm, filterStatus])

    const draftCount = orders.filter(x =>
        String(getValue(x, 'Status')).toUpperCase() === 'DRAFT'
    ).length

    const allocatedCount = orders.filter(x =>
        String(getValue(x, 'Status')).toUpperCase() === 'ALLOCATED'
    ).length

    const completedCount = orders.filter(x =>
        ['DELIVERED'].includes(
            String(getValue(x, 'Status')).toUpperCase()
        )
    ).length

    const openCreate = () => {
        setCreateForm(blankOrder())
        setError('')
        setSuccess('')
        setShowCreateModal(true)
    }

    const closeCreate = () => {
        if (!saving) setShowCreateModal(false)
    }

    const updateHeaderField = (field, value) => {
        setCreateForm(previous => ({
            ...previous,
            [field]: value
        }))
    }

    const addCreateLine = () => {
        setCreateForm(previous => {
            const nextKey = previous.lines.reduce(
                (max, line) => Math.max(max, line.rowKey), 0
            ) + 1

            return {
                ...previous,
                lines: [...previous.lines, blankLine(nextKey)]
            }
        })
    }

    const removeCreateLine = (rowKey) => {
        setCreateForm(previous => ({
            ...previous,
            lines: previous.lines.length <= 1
                ? previous.lines
                : previous.lines.filter(line => line.rowKey !== rowKey)
        }))
    }

    const updateCreateLine = (rowKey, field, value) => {
        setCreateForm(previous => ({
            ...previous,
            lines: previous.lines.map(line =>
                line.rowKey === rowKey
                    ? { ...line, [field]: value }
                    : line
            )
        }))
    }

    const handleCreate = async (event) => {
        event.preventDefault()
        setError('')
        setSuccess('')

        if (!createForm.customerId)
            return setError('Please select a customer.')

        if (!createForm.warehouseId)
            return setError('Please select a warehouse.')

        if (!createForm.orderDate)
            return setError('Order date is required.')

        if (
            createForm.requestedDeliveryDate &&
            createForm.requestedDeliveryDate < createForm.orderDate
        ) {
            return setError('Requested delivery date cannot be earlier than order date.')
        }

        for (let index = 0; index < createForm.lines.length; index++) {
            const line = createForm.lines[index]

            if (!line.itemId || !line.uomId)
                return setError(`Please select an item and UOM for line ${index + 1}.`)

            if (!line.orderedQuantity || Number(line.orderedQuantity) <= 0)
                return setError(`Line ${index + 1} must have a quantity greater than zero.`)
        }

        const payload = {
            customerId: Number(createForm.customerId),
            warehouseId: Number(createForm.warehouseId),
            orderDate: createForm.orderDate,
            requestedDeliveryDate: createForm.requestedDeliveryDate || null,
            remarks: createForm.remarks || null,
            lines: createForm.lines.map(line => ({
                itemId: Number(line.itemId),
                orderedQuantity: Number(line.orderedQuantity),
                uomId: Number(line.uomId),
                remarks: line.remarks || null
            }))
        }

        try {
            setSaving(true)
            await api.post('/sales-orders', payload)

            setShowCreateModal(false)
            setCreateForm(blankOrder())
            setSuccess('Sales order created successfully.')

            await loadOrders()
        } catch (err) {
            setError(errorMessage(err))
        } finally {
            setSaving(false)
        }
    }

    const openDetails = async (id) => {
        try {
            setError('')
            const response = await api.get(`/sales-orders/${id}`)
            setSelectedOrder(response.data)
            setShowDetailsModal(true)
        } catch (err) {
            setError(errorMessage(err))
        }
    }

    const orderLines = getArray(
        getValue(selectedOrder, 'Lines') ||
        getValue(selectedOrder, 'SalesOrderLines')
    )

    const closeDetails = () => {
        setShowDetailsModal(false)
        setSelectedOrder(null)
    }

    return (
        <div className="so-page">

            <div className="so-page-header">
                <div>
                    <h1>Sales Orders</h1>
                    <p>Manage customer orders and outbound fulfillment.</p>
                </div>

                <button
                    type="button"
                    className="so-primary-button"
                    onClick={openCreate}
                >
                    + Create Sales Order
                </button>
            </div>

            {error && !showCreateModal && !showDetailsModal && (
                <div className="so-alert so-alert-error">{error}</div>
            )}

            {success && (
                <div className="so-alert so-alert-success">{success}</div>
            )}

            <div className="so-summary-grid">
                <div className="so-summary-card">
                    <span>Total Orders</span>
                    <strong>{orders.length}</strong>
                </div>

                <div className="so-summary-card">
                    <span>Draft Orders</span>
                    <strong>{draftCount}</strong>
                </div>

                <div className="so-summary-card">
                    <span>Allocated Orders</span>
                    <strong>{allocatedCount}</strong>
                </div>

                <div className="so-summary-card">
                    <span>Delivered Orders</span>
                    <strong>{completedCount}</strong>
                </div>
            </div>

            <div className="so-toolbar">
                <input
                    type="text"
                    placeholder="Search order number or customer..."
                    value={searchTerm}
                    onChange={e => setSearchTerm(e.target.value)}
                />

                <select
                    value={filterStatus}
                    onChange={e => setFilterStatus(e.target.value)}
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

                <button
                    type="button"
                    className="so-secondary-button"
                    onClick={loadOrders}
                >
                    Refresh
                </button>
            </div>

            <div className="so-table-wrapper">
                <table className="so-table">
                    <thead>
                        <tr>
                            <th>Sales Order</th>
                            <th>Customer</th>
                            <th>Warehouse</th>
                            <th>Order Date</th>
                            <th>Delivery Date</th>
                            <th>Status</th>
                            <th>Actions</th>
                        </tr>
                    </thead>

                    <tbody>
                        {loading ? (
                            <tr>
                                <td colSpan="7" className="so-table-message">
                                    Loading sales orders...
                                </td>
                            </tr>
                        ) : filteredOrders.length === 0 ? (
                            <tr>
                                <td colSpan="7" className="so-table-message">
                                    No sales orders found.
                                </td>
                            </tr>
                        ) : (
                            filteredOrders.map(order => {
                                const id = getValue(order, 'SalesOrderId')

                                return (
                                    <tr key={id}>
                                        <td className="so-order-number">
                                            {getValue(order, 'SalesOrderNumber') ||
                                             getValue(order, 'OrderNumber') ||
                                             `SO-${id}`}
                                        </td>

                                        <td>{customerName(getValue(order, 'CustomerId'))}</td>

                                        <td>{warehouseName(getValue(order, 'WarehouseId'))}</td>

                                        <td>{dateText(getValue(order, 'OrderDate'))}</td>

                                        <td>{dateText(getValue(order, 'RequestedDeliveryDate'))}</td>

                                        <td>
                                            <span className={`so-status ${statusClass(getValue(order, 'Status'))}`}>
                                                {getValue(order, 'Status')}
                                            </span>
                                        </td>

                                        <td>
                                            <button
                                                type="button"
                                                className="so-view-button"
                                                onClick={() => openDetails(id)}
                                            >
                                                View
                                            </button>
                                        </td>
                                    </tr>
                                )
                            })
                        )}
                    </tbody>
                </table>
            </div>

            {/* CREATE SALES ORDER MODAL */}

            {showCreateModal && (
                <div
                    className="po-modal-overlay"
                    onMouseDown={e => {
                        if (e.target === e.currentTarget) closeCreate()
                    }}
                >
                    <div className="po-modal po-create-modal" role="dialog" aria-modal="true">

                        <div className="po-modal-header">
                            <div>
                                <h2>Create Sales Order</h2>
                                <p>Enter the customer order details and items.</p>
                            </div>

                            <button
                                type="button"
                                className="po-modal-close"
                                onClick={closeCreate}
                                disabled={saving}
                            >
                                ×
                            </button>
                        </div>

                        <form className="po-modal-form" onSubmit={handleCreate}>

                            <div className="po-modal-body">

                                {error && (
                                    <div className="po-alert po-alert-error">
                                        {error}
                                    </div>
                                )}

                                {optionsLoading ? (
                                    <div className="so-table-message">
                                        Loading form data...
                                    </div>
                                ) : (
                                    <>
                                        <div className="po-form-grid">

                                            <div className="po-form-group po-full-width">
                                                <label>Customer *</label>
                                                <select
                                                    value={createForm.customerId}
                                                    onChange={e => updateHeaderField('customerId', e.target.value)}
                                                    required
                                                >
                                                    <option value="">Select customer</option>
                                                    {customers.map(customer => (
                                                        <option
                                                            key={getValue(customer, 'CustomerId')}
                                                            value={getValue(customer, 'CustomerId')}
                                                        >
                                                            {getValue(customer, 'CustomerCode')} - {getValue(customer, 'CustomerName')}
                                                        </option>
                                                    ))}
                                                </select>
                                            </div>

                                            <div className="po-form-group po-full-width">
                                                <label>Warehouse *</label>
                                                <select
                                                    value={createForm.warehouseId}
                                                    onChange={e => updateHeaderField('warehouseId', e.target.value)}
                                                    required
                                                >
                                                    <option value="">Select warehouse</option>
                                                    {warehouses.map(warehouse => (
                                                        <option
                                                            key={getValue(warehouse, 'WarehouseId')}
                                                            value={getValue(warehouse, 'WarehouseId')}
                                                        >
                                                            {getValue(warehouse, 'WarehouseCode')} - {getValue(warehouse, 'WarehouseName')}
                                                        </option>
                                                    ))}
                                                </select>
                                            </div>

                                            <div className="po-form-group">
                                                <label>Order Date *</label>
                                                <input
                                                    type="date"
                                                    value={createForm.orderDate}
                                                    onChange={e => updateHeaderField('orderDate', e.target.value)}
                                                    required
                                                />
                                            </div>

                                            <div className="po-form-group">
                                                <label>Requested Delivery Date</label>
                                                <input
                                                    type="date"
                                                    min={createForm.orderDate}
                                                    value={createForm.requestedDeliveryDate}
                                                    onChange={e => updateHeaderField('requestedDeliveryDate', e.target.value)}
                                                />
                                            </div>

                                            <div className="po-form-group po-full-width">
                                                <label>Remarks</label>
                                                <textarea
                                                    value={createForm.remarks}
                                                    onChange={e => updateHeaderField('remarks', e.target.value)}
                                                    placeholder="Optional order remarks"
                                                    rows="3"
                                                />
                                            </div>

                                        </div>

                                        <div className="po-lines-heading">
                                            <div>
                                                <h3>Sales Order Items</h3>
                                                <p>Add one or more items to this order.</p>
                                            </div>

                                            <button
                                                type="button"
                                                className="po-secondary-button"
                                                onClick={addCreateLine}
                                            >
                                                + Add Item
                                            </button>
                                        </div>

                                        <div className="po-edit-lines">
                                            {createForm.lines.map((line, index) => (
                                                <div className="po-edit-line-card" key={line.rowKey}>

                                                    <div className="po-edit-line-heading">
                                                        <strong>Item {index + 1}</strong>

                                                        <button
                                                            type="button"
                                                            className="po-remove-button"
                                                            onClick={() => removeCreateLine(line.rowKey)}
                                                            disabled={createForm.lines.length === 1 || saving}
                                                        >
                                                            Remove
                                                        </button>
                                                    </div>

                                                    <div className="po-form-grid">

                                                        <div className="po-form-group po-full-width">
                                                            <label>Item *</label>
                                                            <select
                                                                value={line.itemId}
                                                                onChange={e => updateCreateLine(line.rowKey, 'itemId', e.target.value)}
                                                                required
                                                            >
                                                                <option value="">Select item</option>
                                                                {items.map(item => (
                                                                    <option
                                                                        key={getValue(item, 'ItemId')}
                                                                        value={getValue(item, 'ItemId')}
                                                                    >
                                                                        {getValue(item, 'ItemCode')} - {getValue(item, 'ItemName')}
                                                                    </option>
                                                                ))}
                                                            </select>
                                                        </div>

                                                        <div className="po-form-group">
                                                            <label>Ordered Quantity *</label>
                                                            <input
                                                                type="number"
                                                                min="0.000001"
                                                                step="0.000001"
                                                                value={line.orderedQuantity}
                                                                onChange={e => updateCreateLine(line.rowKey, 'orderedQuantity', e.target.value)}
                                                                required
                                                            />
                                                        </div>

                                                        <div className="po-form-group">
                                                            <label>Unit of Measure *</label>
                                                            <select
                                                                value={line.uomId}
                                                                onChange={e => updateCreateLine(line.rowKey, 'uomId', e.target.value)}
                                                                required
                                                            >
                                                                <option value="">Select UOM</option>
                                                                {units.map(unit => (
                                                                    <option
                                                                        key={getValue(unit, 'UomId')}
                                                                        value={getValue(unit, 'UomId')}
                                                                    >
                                                                        {getValue(unit, 'UomCode')} - {getValue(unit, 'UomName')}
                                                                    </option>
                                                                ))}
                                                            </select>
                                                        </div>

                                                        <div className="po-form-group po-full-width">
                                                            <label>Line Remarks</label>
                                                            <input
                                                                type="text"
                                                                value={line.remarks}
                                                                onChange={e => updateCreateLine(line.rowKey, 'remarks', e.target.value)}
                                                                placeholder="Optional"
                                                            />
                                                        </div>

                                                    </div>
                                                </div>
                                            ))}
                                        </div>
                                    </>
                                )}
                            </div>

                            <div className="po-modal-actions">
                                <button
                                    type="button"
                                    className="po-secondary-button"
                                    onClick={closeCreate}
                                    disabled={saving}
                                >
                                    Cancel
                                </button>

                                <button
                                    type="submit"
                                    className="po-primary-button"
                                    disabled={saving || optionsLoading}
                                >
                                    {saving ? 'Creating...' : 'Create Sales Order'}
                                </button>
                            </div>

                        </form>
                    </div>
                </div>
            )}

            {/* SALES ORDER DETAILS MODAL */}

            {showDetailsModal && selectedOrder && (
                <div
                    className="po-modal-overlay"
                    onMouseDown={e => {
                        if (e.target === e.currentTarget) closeDetails()
                    }}
                >
                    <div className="po-modal" role="dialog" aria-modal="true">

                        <div className="po-modal-header">
                            <div>
                                <h2>Sales Order Details</h2>
                                <p>
                                    {getValue(selectedOrder, 'SalesOrderNumber') ||
                                     getValue(selectedOrder, 'OrderNumber')}
                                </p>
                            </div>

                            <button
                                type="button"
                                className="po-modal-close"
                                onClick={closeDetails}
                            >
                                ×
                            </button>
                        </div>

                        <div className="po-modal-body">

                            <div className="so-detail-grid">
                                <div>
                                    <span>Customer</span>
                                    <strong>{customerName(getValue(selectedOrder, 'CustomerId'))}</strong>
                                </div>

                                <div>
                                    <span>Warehouse</span>
                                    <strong>{warehouseName(getValue(selectedOrder, 'WarehouseId'))}</strong>
                                </div>

                                <div>
                                    <span>Order Date</span>
                                    <strong>{dateText(getValue(selectedOrder, 'OrderDate'))}</strong>
                                </div>

                                <div>
                                    <span>Requested Delivery</span>
                                    <strong>{dateText(getValue(selectedOrder, 'RequestedDeliveryDate'))}</strong>
                                </div>

                                <div>
                                    <span>Status</span>
                                    <strong>{getValue(selectedOrder, 'Status')}</strong>
                                </div>

                                <div>
                                    <span>Remarks</span>
                                    <strong>{getValue(selectedOrder, 'Remarks') || '—'}</strong>
                                </div>
                            </div>

                            <div className="po-lines-heading">
                                <div>
                                    <h3>Ordered Items</h3>
                                    <p>{orderLines.length} item lines</p>
                                </div>
                            </div>

                            {orderLines.length === 0 ? (
                                <div className="so-table-message">
                                    No sales order lines found.
                                </div>
                            ) : (
                                <div className="po-table-wrapper">
                                    <table className="po-table">
                                        <thead>
                                            <tr>
                                                <th>Item Code</th>
                                                <th>Item Name</th>
                                                <th>Quantity</th>
                                                <th>UOM</th>
                                            </tr>
                                        </thead>

                                        <tbody>
                                            {orderLines.map((line, index) => (
                                                <tr key={getValue(line, 'SalesOrderLineId') || index}>
                                                    <td>{getValue(line, 'ItemCode')}</td>
                                                    <td>{getValue(line, 'ItemName')}</td>
                                                    <td>
                                                        {Number(getValue(line, 'OrderedQuantity') || 0).toLocaleString()}
                                                    </td>
                                                    <td>{getValue(line, 'UomCode')}</td>
                                                </tr>
                                            ))}
                                        </tbody>
                                    </table>
                                </div>
                            )}

                        </div>

                        <div className="po-modal-actions">
                            <button
                                type="button"
                                className="po-primary-button"
                                onClick={closeDetails}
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

export default SalesOrdersPage

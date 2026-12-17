
import { useEffect, useMemo, useState } from 'react'
import api from '../../../services/api'
import './picking.css'

const value = (obj, key) =>
    obj?.[key] ?? obj?.[key.charAt(0).toLowerCase() + key.slice(1)]

const array = data => {
    if (Array.isArray(data)) return data
    if (Array.isArray(data?.$values)) return data.$values
    if (Array.isArray(data?.data)) return array(data.data)
    return []
}

const errorMessage = error =>
    error.response?.data?.message ||
    error.response?.data?.title ||
    error.message ||
    'An unexpected error occurred.'

const quantity = number =>
    Number(number || 0).toLocaleString(undefined, {
        maximumFractionDigits: 6
    })

const date = input => {
    if (!input) return '—'
    const parsed = new Date(input)
    return Number.isNaN(parsed.getTime())
        ? String(input).slice(0, 10)
        : parsed.toLocaleDateString()
}

const statusClass = status => {
    switch (String(status || '').toUpperCase()) {
        case 'PENDING':
            return 'pick-status-pending'
        case 'IN_PROGRESS':
            return 'pick-status-progress'
        case 'COMPLETED':
            return 'pick-status-completed'
        case 'CANCELLED':
            return 'pick-status-cancelled'
        default:
            return 'pick-status-default'
    }
}

function PickingPage() {
    const [tasks, setTasks] = useState([])
    const [salesOrders, setSalesOrders] = useState([])
    const [selectedTask, setSelectedTask] = useState(null)
    const [taskLines, setTaskLines] = useState([])

    const [loading, setLoading] = useState(true)
    const [detailsLoading, setDetailsLoading] = useState(false)
    const [processing, setProcessing] = useState(false)

    const [search, setSearch] = useState('')
    const [statusFilter, setStatusFilter] = useState('ALL')

    const [showGenerateModal, setShowGenerateModal] = useState(false)
    const [selectedSalesOrderId, setSelectedSalesOrderId] = useState('')

    const [confirmQuantities, setConfirmQuantities] = useState({})
    const [error, setError] = useState('')
    const [success, setSuccess] = useState('')

    const loadTasks = async () => {
        try {
            setLoading(true)
            setError('')

            const response = await api.get('/picking-tasks')
            setTasks(array(response.data))
        } catch (err) {
            setError(errorMessage(err))
        } finally {
            setLoading(false)
        }
    }

    const loadSalesOrders = async () => {
        try {
            const response = await api.get('/sales-orders')

            const eligible = array(response.data).filter(
                order =>
                    String(value(order, 'Status')).toUpperCase() === 'ALLOCATED'
            )

            setSalesOrders(eligible)
        } catch (err) {
            setError(errorMessage(err))
        }
    }

    useEffect(() => {
        loadTasks()
        loadSalesOrders()
    }, [])

    const filteredTasks = useMemo(() => {
        return tasks.filter(task => {
            const taskNumber = String(
                value(task, 'PickingTaskNumber') || value(task, 'TaskNumber') || ''
            ).toLowerCase()

            const orderNumber = String(
                value(task, 'SalesOrderNumber') || ''
            ).toLowerCase()

            const status = String(value(task, 'Status') || '').toUpperCase()

            const matchesSearch =
                taskNumber.includes(search.toLowerCase()) ||
                orderNumber.includes(search.toLowerCase())

            const matchesStatus =
                statusFilter === 'ALL' || status === statusFilter

            return matchesSearch && matchesStatus
        })
    }, [tasks, search, statusFilter])

    const openTask = async task => {
        const taskId = value(task, 'PickingTaskId')

        try {
            setSelectedTask(task)
            setTaskLines([])
            setConfirmQuantities({})
            setError('')
            setSuccess('')
            setDetailsLoading(true)

            const response = await api.get(`/picking-tasks/${taskId}`)
            const details = response.data

            setSelectedTask(details)
            setTaskLines(array(value(details, 'Lines')))
        } catch (err) {
            setError(errorMessage(err))
        } finally {
            setDetailsLoading(false)
        }
    }

    const closeTask = () => {
        if (processing) return

        setSelectedTask(null)
        setTaskLines([])
        setConfirmQuantities({})
        setError('')
        setSuccess('')
    }

    const generateTask = async () => {
        if (!selectedSalesOrderId) {
            setError('Please select a sales order.')
            return
        }

        try {
            setProcessing(true)
            setError('')
            setSuccess('')

            await api.post(
                `/picking-tasks/sales-orders/${selectedSalesOrderId}`
            )

            setSuccess('Picking task successfully generated.')
            setShowGenerateModal(false)
            setSelectedSalesOrderId('')

            await loadTasks()
            await loadSalesOrders()
        } catch (err) {
            setError(errorMessage(err))
        } finally {
            setProcessing(false)
        }
    }

    const startTask = async () => {
        const taskId = value(selectedTask, 'PickingTaskId')

        if (!window.confirm('Start this picking task?')) return

        try {
            setProcessing(true)
            setError('')
            setSuccess('')

            await api.put(`/picking-tasks/${taskId}/start`)

            setSuccess('Picking task started.')
            await refreshSelectedTask(taskId)
        } catch (err) {
            setError(errorMessage(err))
        } finally {
            setProcessing(false)
        }
    }

    const refreshSelectedTask = async taskId => {
        const response = await api.get(`/picking-tasks/${taskId}`)
        const details = response.data

        setSelectedTask(details)
        setTaskLines(array(value(details, 'Lines')))

        await loadTasks()
        await loadSalesOrders()
    }

    const confirmLine = async line => {
        const taskId = value(selectedTask, 'PickingTaskId')
        const lineId = value(line, 'PickingTaskLineId')

        const enteredQuantity = Number(
            confirmQuantities[lineId] ??
            value(line, 'PickedQuantity') ??
            0
        )

        const requiredQuantity = Number(
            value(line, 'RequiredQuantity') ??
            value(line, 'AllocatedQuantity') ??
            value(line, 'QuantityToPick') ??
            0
        )

        if (!Number.isFinite(enteredQuantity) || enteredQuantity <= 0) {
            setError('Enter a valid picked quantity greater than zero.')
            return
        }

        if (enteredQuantity > requiredQuantity) {
            setError('Picked quantity cannot exceed the required quantity.')
            return
        }

        try {
            setProcessing(true)
            setError('')
            setSuccess('')

            await api.put(
                `/picking-tasks/${taskId}/lines/${lineId}/confirm`,
                {
                    pickedQuantity: enteredQuantity
                }
            )

            setSuccess('Picking quantity confirmed.')
            await refreshSelectedTask(taskId)
        } catch (err) {
            setError(errorMessage(err))
        } finally {
            setProcessing(false)
        }
    }

    const pendingCount = tasks.filter(
        task => String(value(task, 'Status')).toUpperCase() === 'PENDING'
    ).length

    const inProgressCount = tasks.filter(
        task => String(value(task, 'Status')).toUpperCase() === 'IN_PROGRESS'
    ).length

    const completedCount = tasks.filter(
        task => String(value(task, 'Status')).toUpperCase() === 'COMPLETED'
    ).length

    const taskStatus = String(
        value(selectedTask, 'Status') || ''
    ).toUpperCase()

    const canStart = taskStatus === 'PENDING'
    const canPick = taskStatus === 'IN_PROGRESS'

    return (
        <div className="picking-page">

            <div className="picking-header">
                <div>
                    <h1>Picking Management</h1>
                    <p>
                        Manage warehouse picking tasks and confirm picked inventory.
                    </p>
                </div>

                <div className="picking-header-actions">
                    <button
                        className="picking-refresh-btn"
                        onClick={() => {
                            loadTasks()
                            loadSalesOrders()
                        }}
                        disabled={loading}
                    >
                        ↻ Refresh
                    </button>

                    <button
                        className="picking-primary-btn"
                        onClick={() => {
                            setError('')
                            setShowGenerateModal(true)
                        }}
                    >
                        + Generate Picking Task
                    </button>
                </div>
            </div>

            {error && (
                <div className="picking-alert picking-alert-error">
                    {error}
                    <button onClick={() => setError('')}>×</button>
                </div>
            )}

            {success && !selectedTask && (
                <div className="picking-alert picking-alert-success">
                    {success}
                    <button onClick={() => setSuccess('')}>×</button>
                </div>
            )}

            <div className="picking-summary">
                <div className="picking-summary-card">
                    <span>Total Picking Tasks</span>
                    <strong>{tasks.length}</strong>
                </div>

                <div className="picking-summary-card">
                    <span>Pending</span>
                    <strong>{pendingCount}</strong>
                </div>

                <div className="picking-summary-card">
                    <span>In Progress</span>
                    <strong>{inProgressCount}</strong>
                </div>

                <div className="picking-summary-card">
                    <span>Completed</span>
                    <strong>{completedCount}</strong>
                </div>
            </div>

            <div className="picking-toolbar">
                <input
                    type="text"
                    placeholder="Search task number or sales order..."
                    value={search}
                    onChange={e => setSearch(e.target.value)}
                />

                <select
                    value={statusFilter}
                    onChange={e => setStatusFilter(e.target.value)}
                >
                    <option value="ALL">All Statuses</option>
                    <option value="PENDING">Pending</option>
                    <option value="IN_PROGRESS">In Progress</option>
                    <option value="COMPLETED">Completed</option>
                    <option value="CANCELLED">Cancelled</option>
                </select>
            </div>

            <div className="picking-table-container">
                <table className="picking-table">
                    <thead>
                        <tr>
                            <th>Picking Task</th>
                            <th>Sales Order</th>
                            <th>Warehouse</th>
                            <th>Created Date</th>
                            <th>Assigned To</th>
                            <th>Status</th>
                            <th>Action</th>
                        </tr>
                    </thead>

                    <tbody>
                        {loading ? (
                            <tr>
                                <td colSpan="7" className="picking-empty">
                                    Loading picking tasks...
                                </td>
                            </tr>
                        ) : filteredTasks.length === 0 ? (
                            <tr>
                                <td colSpan="7" className="picking-empty">
                                    No picking tasks found.
                                </td>
                            </tr>
                        ) : filteredTasks.map(task => (
                            <tr key={value(task, 'PickingTaskId')}>
                                <td className="picking-task-number">
                                    {value(task, 'PickingTaskNumber') ||
                                        `PICK-${value(task, 'PickingTaskId')}`}
                                </td>

                                <td>{value(task, 'SalesOrderNumber') || '—'}</td>
                                <td>{value(task, 'WarehouseName') || '—'}</td>
                                <td>{date(value(task, 'CreatedAt'))}</td>
                                <td>{value(task, 'AssignedToName') || 'Unassigned'}</td>

                                <td>
                                    <span className={`picking-status ${statusClass(value(task, 'Status'))}`}>
                                        {value(task, 'Status')}
                                    </span>
                                </td>

                                <td>
                                    <button
                                        className="picking-view-btn"
                                        onClick={() => openTask(task)}
                                    >
                                        View Task
                                    </button>
                                </td>
                            </tr>
                        ))}
                    </tbody>
                </table>
            </div>

            {showGenerateModal && (
                <div className="picking-modal-overlay">
                    <div className="picking-small-modal">
                        <div className="picking-modal-header">
                            <div>
                                <h2>Generate Picking Task</h2>
                                <p>Select an allocated sales order.</p>
                            </div>

                            <button
                                className="picking-close-btn"
                                onClick={() => setShowGenerateModal(false)}
                            >
                                ×
                            </button>
                        </div>

                        <div className="picking-modal-body">
                            <label>Allocated Sales Order</label>

                            <select
                                value={selectedSalesOrderId}
                                onChange={e => setSelectedSalesOrderId(e.target.value)}
                            >
                                <option value="">Select sales order</option>

                                {salesOrders.map(order => (
                                    <option
                                        key={value(order, 'SalesOrderId')}
                                        value={value(order, 'SalesOrderId')}
                                    >
                                        {value(order, 'SalesOrderNumber')}
                                    </option>
                                ))}
                            </select>

                            {salesOrders.length === 0 && (
                                <p className="picking-helper">
                                    No allocated sales orders are currently available.
                                </p>
                            )}
                        </div>

                        <div className="picking-modal-footer">
                            <button
                                className="picking-secondary-btn"
                                onClick={() => setShowGenerateModal(false)}
                                disabled={processing}
                            >
                                Cancel
                            </button>

                            <button
                                className="picking-primary-btn"
                                onClick={generateTask}
                                disabled={processing || !selectedSalesOrderId}
                            >
                                {processing ? 'Generating...' : 'Generate Task'}
                            </button>
                        </div>
                    </div>
                </div>
            )}

            {selectedTask && (
                <div
                    className="picking-modal-overlay"
                    onMouseDown={e => {
                        if (e.target === e.currentTarget) closeTask()
                    }}
                >
                    <div className="picking-large-modal">

                        <div className="picking-modal-header">
                            <div>
                                <h2>Picking Task Details</h2>
                                <p>
                                    {value(selectedTask, 'PickingTaskNumber') ||
                                        `PICK-${value(selectedTask, 'PickingTaskId')}`}
                                </p>
                            </div>

                            <button
                                className="picking-close-btn"
                                onClick={closeTask}
                                disabled={processing}
                            >
                                ×
                            </button>
                        </div>

                        <div className="picking-modal-body">

                            {error && (
                                <div className="picking-alert picking-alert-error">
                                    {error}
                                    <button onClick={() => setError('')}>×</button>
                                </div>
                            )}

                            {success && (
                                <div className="picking-alert picking-alert-success">
                                    {success}
                                    <button onClick={() => setSuccess('')}>×</button>
                                </div>
                            )}

                            <div className="picking-detail-grid">
                                <div>
                                    <span>Sales Order</span>
                                    <strong>{value(selectedTask, 'SalesOrderNumber') || '—'}</strong>
                                </div>

                                <div>
                                    <span>Warehouse</span>
                                    <strong>{value(selectedTask, 'WarehouseName') || '—'}</strong>
                                </div>

                                <div>
                                    <span>Created Date</span>
                                    <strong>{date(value(selectedTask, 'CreatedAt'))}</strong>
                                </div>

                                <div>
                                    <span>Task Status</span>
                                    <strong>
                                        <span className={`picking-status ${statusClass(taskStatus)}`}>
                                            {taskStatus}
                                        </span>
                                    </strong>
                                </div>
                            </div>

                            <div className="picking-section-heading">
                                <div>
                                    <h3>Picking Instructions</h3>
                                    <p>
                                        Pick the allocated quantity from the specified lot and bin.
                                    </p>
                                </div>
                            </div>

                            {detailsLoading ? (
                                <div className="picking-empty">
                                    Loading task details...
                                </div>
                            ) : taskLines.length === 0 ? (
                                <div className="picking-empty">
                                    No picking lines found.
                                </div>
                            ) : (
                                <div className="picking-table-container">
                                    <table className="picking-table">
                                        <thead>
                                            <tr>
                                                <th>Item</th>
                                                <th>Lot / Batch</th>
                                                <th>Zone</th>
                                                <th>Bin</th>
                                                <th>Required</th>
                                                <th>Picked</th>
                                                <th>Confirm Quantity</th>
                                                <th>Action</th>
                                            </tr>
                                        </thead>

                                        <tbody>
                                            {taskLines.map(line => {
                                                const lineId = value(line, 'PickingTaskLineId')

                                                const required = Number(
                                                    value(line, 'RequiredQuantity') ??
                                                    value(line, 'AllocatedQuantity') ??
                                                    value(line, 'QuantityToPick') ??
                                                    0
                                                )

                                                const picked = Number(
                                                    value(line, 'PickedQuantity') || 0
                                                )

                                                const remaining = Math.max(0, required - picked)

                                                const lineComplete =
                                                    remaining <= 0 ||
                                                    String(value(line, 'Status')).toUpperCase() === 'COMPLETED'

                                                return (
                                                    <tr key={lineId}>
                                                        <td>
                                                            <strong>{value(line, 'ItemCode') || '—'}</strong>
                                                            <small>{value(line, 'ItemName') || ''}</small>
                                                        </td>

                                                        <td>{value(line, 'BatchCode') || '—'}</td>
                                                        <td>{value(line, 'ZoneCode') || '—'}</td>
                                                        <td>{value(line, 'BinCode') || '—'}</td>

                                                        <td>{quantity(required)}</td>
                                                        <td>{quantity(picked)}</td>

                                                        <td>
                                                            {canPick && !lineComplete ? (
                                                                <input
                                                                    className="picking-quantity-input"
                                                                    type="number"
                                                                    min="0"
                                                                    max={remaining}
                                                                    step="any"
                                                                    value={confirmQuantities[lineId] ?? remaining}
                                                                    onChange={e =>
                                                                        setConfirmQuantities(previous => ({
                                                                            ...previous,
                                                                            [lineId]: e.target.value
                                                                        }))
                                                                    }
                                                                />
                                                            ) : (
                                                                <span>
                                                                    {lineComplete ? 'Completed' : '—'}
                                                                </span>
                                                            )}
                                                        </td>

                                                        <td>
                                                            {canPick && !lineComplete ? (
                                                                <button
                                                                    className="picking-confirm-btn"
                                                                    disabled={processing}
                                                                    onClick={() => confirmLine(line)}
                                                                >
                                                                    Confirm
                                                                </button>
                                                            ) : (
                                                                <span className="picking-line-status">
                                                                    {lineComplete ? '✓ Done' : 'Waiting'}
                                                                </span>
                                                            )}
                                                        </td>
                                                    </tr>
                                                )
                                            })}
                                        </tbody>
                                    </table>
                                </div>
                            )}

                        </div>

                        <div className="picking-modal-footer">
                            {canStart && (
                                <button
                                    className="picking-primary-btn"
                                    onClick={startTask}
                                    disabled={processing || detailsLoading}
                                >
                                    {processing ? 'Starting...' : 'Start Picking'}
                                </button>
                            )}

                            <button
                                className="picking-secondary-btn"
                                onClick={closeTask}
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

export default PickingPage

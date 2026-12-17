
import { useEffect, useMemo, useState } from 'react'
import api from '../../../services/api'
import './packing.css'

const getValue = (obj, key) =>
    obj?.[key] ?? obj?.[key.charAt(0).toLowerCase() + key.slice(1)]

const getArray = data => {
    if (Array.isArray(data)) return data
    if (Array.isArray(data?.$values)) return data.$values
    if (Array.isArray(data?.data)) return getArray(data.data)
    return []
}

const getError = error =>
    error.response?.data?.message ||
    error.response?.data?.title ||
    error.message ||
    'An unexpected error occurred.'

const formatQuantity = value =>
    Number(value || 0).toLocaleString(undefined, {
        maximumFractionDigits: 6
    })

const formatDate = value => {
    if (!value) return '—'
    const date = new Date(value)
    return Number.isNaN(date.getTime())
        ? String(value).slice(0, 10)
        : date.toLocaleDateString()
}

const statusClass = status => {
    switch (String(status || '').toUpperCase()) {
        case 'PENDING':
            return 'packing-status-pending'
        case 'IN_PROGRESS':
            return 'packing-status-progress'
        case 'COMPLETED':
            return 'packing-status-completed'
        case 'CANCELLED':
            return 'packing-status-cancelled'
        default:
            return 'packing-status-default'
    }
}

function PackingPage() {
    const [tasks, setTasks] = useState([])
    const [completedPickingTasks, setCompletedPickingTasks] = useState([])

    const [selectedTask, setSelectedTask] = useState(null)
    const [taskLines, setTaskLines] = useState([])

    const [selectedPickingTask, setSelectedPickingTask] = useState(null)
    const [packageLines, setPackageLines] = useState([])
    const [packageRemarks, setPackageRemarks] = useState('')

    const [confirmQuantities, setConfirmQuantities] = useState({})

    const [loading, setLoading] = useState(true)
    const [detailsLoading, setDetailsLoading] = useState(false)
    const [processing, setProcessing] = useState(false)

    const [search, setSearch] = useState('')
    const [statusFilter, setStatusFilter] = useState('ALL')

    const [showCreateModal, setShowCreateModal] = useState(false)
    const [showPackageModal, setShowPackageModal] = useState(false)

    const [error, setError] = useState('')
    const [success, setSuccess] = useState('')

    const loadTasks = async () => {
        try {
            setLoading(true)
            setError('')

            const response = await api.get('/packing-tasks')
            setTasks(getArray(response.data))
        } catch (err) {
            setError(getError(err))
        } finally {
            setLoading(false)
        }
    }

    const loadCompletedPickingTasks = async () => {
        try {
            const response = await api.get('/picking-tasks')

            const completed = getArray(response.data).filter(
                task =>
                    String(getValue(task, 'Status')).toUpperCase() === 'COMPLETED'
            )

            setCompletedPickingTasks(completed)
        } catch (err) {
            setError(getError(err))
        }
    }

    useEffect(() => {
        loadTasks()
        loadCompletedPickingTasks()
    }, [])

    const filteredTasks = useMemo(() => {
        return tasks.filter(task => {
            const packingNumber = String(
                getValue(task, 'PackingTaskNumber') || ''
            ).toLowerCase()

            const pickingNumber = String(
                getValue(task, 'PickingTaskNumber') || ''
            ).toLowerCase()

            const salesOrderNumber = String(
                getValue(task, 'SalesOrderNumber') || ''
            ).toLowerCase()

            const status = String(
                getValue(task, 'Status') || ''
            ).toUpperCase()

            const matchesSearch =
                packingNumber.includes(search.toLowerCase()) ||
                pickingNumber.includes(search.toLowerCase()) ||
                salesOrderNumber.includes(search.toLowerCase())

            const matchesStatus =
                statusFilter === 'ALL' || status === statusFilter

            return matchesSearch && matchesStatus
        })
    }, [tasks, search, statusFilter])

    const openTask = async task => {
        const taskId = getValue(task, 'PackingTaskId')

        try {
            setSelectedTask(task)
            setTaskLines([])
            setConfirmQuantities({})
            setError('')
            setSuccess('')
            setDetailsLoading(true)

            const response = await api.get(`/packing-tasks/${taskId}`)

            setSelectedTask(response.data)
            setTaskLines(getArray(getValue(response.data, 'Lines')))
        } catch (err) {
            setError(getError(err))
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

    const openCreateModal = () => {
        setError('')
        setSuccess('')
        setSelectedPickingTask(null)
        setPackageLines([])
        setPackageRemarks('')
        setShowCreateModal(true)
    }

    const loadPickingTaskDetails = async pickingTaskId => {
        if (!pickingTaskId) {
            setSelectedPickingTask(null)
            setPackageLines([])
            return
        }

        try {
            setError('')

            const response = await api.get(
                `/picking-tasks/${pickingTaskId}`
            )

            const pickingTask = response.data
            const lines = getArray(getValue(pickingTask, 'Lines'))

            setSelectedPickingTask(pickingTask)

            setPackageLines(
                lines.map(line => ({
                    pickingTaskLineId: getValue(line, 'PickingTaskLineId'),
                    itemCode: getValue(line, 'ItemCode'),
                    itemName: getValue(line, 'ItemName'),
                    batchCode: getValue(line, 'BatchCode'),
                    binCode: getValue(line, 'BinCode'),
                    quantityPicked: Number(
                        getValue(line, 'QuantityPicked') || 0
                    ),
                    packageNumber: 'PKG-001',
                    quantityToPack: Number(
                        getValue(line, 'QuantityPicked') || 0
                    ),
                    remarks: ''
                }))
            )
        } catch (err) {
            setError(getError(err))
            setSelectedPickingTask(null)
            setPackageLines([])
        }
    }

    const updatePackageLine = (index, field, newValue) => {
        setPackageLines(previous =>
            previous.map((line, i) =>
                i === index
                    ? { ...line, [field]: newValue }
                    : line
            )
        )
    }

    const addPackageLine = index => {
        const source = packageLines[index]

        if (!source) return

        const remaining = packageLines
            .filter(line =>
                line.pickingTaskLineId === source.pickingTaskLineId
            )
            .reduce(
                (total, line) => total + Number(line.quantityToPack || 0),
                0
            )

        const available = source.quantityPicked - remaining

        if (available <= 0) {
            setError('There is no remaining quantity available to assign.')
            return
        }

        const nextPackageNumber =
            `PKG-${String(packageLines.length + 1).padStart(3, '0')}`

        setPackageLines(previous => [
            ...previous,
            {
                ...source,
                packageNumber: nextPackageNumber,
                quantityToPack: available,
                remarks: ''
            }
        ])

        setError('')
    }

    const removePackageLine = index => {
        if (packageLines.length <= 1) {
            setError('At least one package line is required.')
            return
        }

        setPackageLines(previous =>
            previous.filter((_, i) => i !== index)
        )
    }

    const createPackingTask = async () => {
        if (!selectedPickingTask) {
            setError('Select a completed picking task.')
            return
        }

        if (packageLines.length === 0) {
            setError('Add at least one package line.')
            return
        }

        for (const line of packageLines) {
            if (!line.packageNumber.trim()) {
                setError('Every package must have a package number.')
                return
            }

            if (
                !Number.isFinite(Number(line.quantityToPack)) ||
                Number(line.quantityToPack) <= 0
            ) {
                setError('Every package must have a quantity greater than zero.')
                return
            }
        }

        // Validate that package quantities exactly match picked quantities.
        const totals = {}

        packageLines.forEach(line => {
            const id = line.pickingTaskLineId

            totals[id] = (totals[id] || 0) +
                Number(line.quantityToPack)
        })

        for (const pickingLine of getArray(
            getValue(selectedPickingTask, 'Lines')
        )) {
            const id = getValue(pickingLine, 'PickingTaskLineId')
            const picked = Number(
                getValue(pickingLine, 'QuantityPicked') || 0
            )

            if (Math.abs((totals[id] || 0) - picked) > 0.000001) {
                setError(
                    `Package quantities for ${getValue(pickingLine, 'ItemCode')} must equal its picked quantity (${formatQuantity(picked)}).`
                )
                return
            }
        }

        const payload = {
            remarks: packageRemarks.trim() || null,
            lines: packageLines.map(line => ({
                pickingTaskLineId: line.pickingTaskLineId,
                packageNumber: line.packageNumber.trim(),
                quantityToPack: Number(line.quantityToPack),
                remarks: line.remarks?.trim() || null
            }))
        }

        try {
            setProcessing(true)
            setError('')

            await api.post(
                `/packing-tasks/picking-tasks/${getValue(selectedPickingTask, 'PickingTaskId')}`,
                payload
            )

            setSuccess('Packing task successfully created.')
            setShowCreateModal(false)

            await loadTasks()
            await loadCompletedPickingTasks()
        } catch (err) {
            setError(getError(err))
        } finally {
            setProcessing(false)
        }
    }

    const refreshSelectedTask = async taskId => {
        const response = await api.get(`/packing-tasks/${taskId}`)

        setSelectedTask(response.data)
        setTaskLines(getArray(getValue(response.data, 'Lines')))

        await loadTasks()
    }

    const startPacking = async () => {
        const taskId = getValue(selectedTask, 'PackingTaskId')

        if (!window.confirm('Start this packing task?')) return

        try {
            setProcessing(true)
            setError('')
            setSuccess('')

            await api.put(`/packing-tasks/${taskId}/start`)

            setSuccess('Packing task started.')
            await refreshSelectedTask(taskId)
        } catch (err) {
            setError(getError(err))
        } finally {
            setProcessing(false)
        }
    }

    const confirmPackedQuantity = async line => {
        const taskId = getValue(selectedTask, 'PackingTaskId')
        const lineId = getValue(line, 'PackingTaskLineId')

        const remaining = Number(
            getValue(line, 'RemainingQuantity') ??
            (
                Number(getValue(line, 'QuantityToPack') || 0) -
                Number(getValue(line, 'QuantityPacked') || 0)
            )
        )

        const packedQuantity = Number(confirmQuantities[lineId] ?? remaining)

        if (!Number.isFinite(packedQuantity) || packedQuantity <= 0) {
            setError('Enter a valid packed quantity greater than zero.')
            return
        }

        if (packedQuantity > remaining) {
            setError('Packed quantity cannot exceed the remaining package quantity.')
            return
        }

        try {
            setProcessing(true)
            setError('')
            setSuccess('')

            await api.put(
                `/packing-tasks/${taskId}/lines/${lineId}/confirm`,
                {
                    quantityPacked: packedQuantity
                }
            )

            setSuccess('Packed quantity confirmed.')
            setConfirmQuantities({})

            await refreshSelectedTask(taskId)
        } catch (err) {
            setError(getError(err))
        } finally {
            setProcessing(false)
        }
    }

    const pendingCount = tasks.filter(
        task => getValue(task, 'Status') === 'PENDING'
    ).length

    const inProgressCount = tasks.filter(
        task => getValue(task, 'Status') === 'IN_PROGRESS'
    ).length

    const completedCount = tasks.filter(
        task => getValue(task, 'Status') === 'COMPLETED'
    ).length

    const taskStatus = String(
        getValue(selectedTask, 'Status') || ''
    ).toUpperCase()

    const canStart = taskStatus === 'PENDING'
    const canPack = taskStatus === 'IN_PROGRESS'

    const totalToPack = Number(
        getValue(selectedTask, 'TotalQuantityToPack') || 0
    )

    const totalPacked = Number(
        getValue(selectedTask, 'TotalQuantityPacked') || 0
    )

    const packingProgress = totalToPack > 0
        ? Math.min(100, (totalPacked / totalToPack) * 100)
        : 0

    return (
        <div className="packing-page">

            <div className="packing-header">
                <div>
                    <h1>Packing Management</h1>
                    <p>
                        Manage packages, verify packed quantities and prepare orders for dispatch.
                    </p>
                </div>

                <div className="packing-header-actions">
                    <button
                        className="packing-refresh-btn"
                        onClick={() => {
                            loadTasks()
                            loadCompletedPickingTasks()
                        }}
                        disabled={loading}
                    >
                        ↻ Refresh
                    </button>

                    <button
                        className="packing-primary-btn"
                        onClick={openCreateModal}
                    >
                        + Create Packing Task
                    </button>
                </div>
            </div>

            {error && !selectedTask && (
                <div className="packing-alert packing-alert-error">
                    {error}
                    <button onClick={() => setError('')}>×</button>
                </div>
            )}

            {success && !selectedTask && (
                <div className="packing-alert packing-alert-success">
                    {success}
                    <button onClick={() => setSuccess('')}>×</button>
                </div>
            )}

            <div className="packing-summary">
                <div className="packing-summary-card">
                    <span>Total Packing Tasks</span>
                    <strong>{tasks.length}</strong>
                </div>

                <div className="packing-summary-card">
                    <span>Pending</span>
                    <strong>{pendingCount}</strong>
                </div>

                <div className="packing-summary-card">
                    <span>In Progress</span>
                    <strong>{inProgressCount}</strong>
                </div>

                <div className="packing-summary-card">
                    <span>Completed</span>
                    <strong>{completedCount}</strong>
                </div>
            </div>

            <div className="packing-toolbar">
                <input
                    type="text"
                    placeholder="Search packing task, picking task or sales order..."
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

            <div className="packing-table-container">
                <table className="packing-table">
                    <thead>
                        <tr>
                            <th>Packing Task</th>
                            <th>Picking Task</th>
                            <th>Sales Order</th>
                            <th>Created Date</th>
                            <th>Package Lines</th>
                            <th>Progress</th>
                            <th>Status</th>
                            <th>Action</th>
                        </tr>
                    </thead>

                    <tbody>
                        {loading ? (
                            <tr>
                                <td colSpan="8" className="packing-empty">
                                    Loading packing tasks...
                                </td>
                            </tr>
                        ) : filteredTasks.length === 0 ? (
                            <tr>
                                <td colSpan="8" className="packing-empty">
                                    No packing tasks found.
                                </td>
                            </tr>
                        ) : filteredTasks.map(task => (
                            <tr key={getValue(task, 'PackingTaskId')}>
                                <td className="packing-task-number">
                                    {getValue(task, 'PackingTaskNumber')}
                                </td>

                                <td>{getValue(task, 'PickingTaskNumber')}</td>
                                <td>{getValue(task, 'SalesOrderNumber')}</td>
                                <td>{formatDate(getValue(task, 'CreatedAt'))}</td>

                                <td>
                                    {getValue(task, 'CompletedPackageLines') || 0}
                                    {' / '}
                                    {getValue(task, 'TotalPackageLines') || 0}
                                </td>

                                <td>
                                    {formatQuantity(getValue(task, 'TotalQuantityPacked'))}
                                    {' / '}
                                    {formatQuantity(getValue(task, 'TotalQuantityToPack'))}
                                </td>

                                <td>
                                    <span className={`packing-status ${statusClass(getValue(task, 'Status'))}`}>
                                        {getValue(task, 'Status')}
                                    </span>
                                </td>

                                <td>
                                    <button
                                        className="packing-view-btn"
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

            {/* CREATE PACKING TASK */}

            {showCreateModal && (
                <div className="packing-modal-overlay">
                    <div className="packing-modal">

                        <div className="packing-modal-header">
                            <div>
                                <h2>Create Packing Task</h2>
                                <p>Assign completed picking quantities to packages.</p>
                            </div>

                            <button
                                className="packing-close-btn"
                                onClick={() => setShowCreateModal(false)}
                                disabled={processing}
                            >
                                ×
                            </button>
                        </div>

                        <div className="packing-modal-body">

                            {error && (
                                <div className="packing-alert packing-alert-error">
                                    {error}
                                    <button onClick={() => setError('')}>×</button>
                                </div>
                            )}

                            <div className="packing-form-group">
                                <label>Completed Picking Task</label>

                                <select
                                    value={getValue(selectedPickingTask, 'PickingTaskId') || ''}
                                    onChange={e => loadPickingTaskDetails(e.target.value)}
                                >
                                    <option value="">Select picking task</option>

                                    {completedPickingTasks.map(task => (
                                        <option
                                            key={getValue(task, 'PickingTaskId')}
                                            value={getValue(task, 'PickingTaskId')}
                                        >
                                            {getValue(task, 'PickingTaskNumber')}
                                            {' — '}
                                            {getValue(task, 'SalesOrderNumber')}
                                        </option>
                                    ))}
                                </select>

                                {completedPickingTasks.length === 0 && (
                                    <small>
                                        No completed picking tasks are currently available.
                                    </small>
                                )}
                            </div>

                            {selectedPickingTask && (
                                <>
                                    <div className="packing-selected-info">
                                        <div>
                                            <span>Picking Task</span>
                                            <strong>
                                                {getValue(selectedPickingTask, 'PickingTaskNumber')}
                                            </strong>
                                        </div>

                                        <div>
                                            <span>Sales Order</span>
                                            <strong>
                                                {getValue(selectedPickingTask, 'SalesOrderNumber')}
                                            </strong>
                                        </div>
                                    </div>

                                    <div className="packing-section-heading">
                                        <div>
                                            <h3>Package Assignment</h3>
                                            <p>
                                                Every picked quantity must be assigned to a package.
                                            </p>
                                        </div>
                                    </div>

                                    {packageLines.map((line, index) => (
                                        <div className="packing-assignment-card" key={`${line.pickingTaskLineId}-${index}`}>
                                            <div className="packing-assignment-title">
                                                <div>
                                                    <strong>{line.itemCode}</strong>
                                                    <small>{line.itemName}</small>
                                                </div>

                                                <button
                                                    type="button"
                                                    className="packing-remove-btn"
                                                    onClick={() => removePackageLine(index)}
                                                >
                                                    Remove
                                                </button>
                                            </div>

                                            <div className="packing-assignment-grid">
                                                <div>
                                                    <label>Batch / Lot</label>
                                                    <strong>{line.batchCode || '—'}</strong>
                                                </div>

                                                <div>
                                                    <label>Bin</label>
                                                    <strong>{line.binCode || '—'}</strong>
                                                </div>

                                                <div>
                                                    <label>Picked Quantity</label>
                                                    <strong>{formatQuantity(line.quantityPicked)}</strong>
                                                </div>

                                                <div>
                                                    <label>Package Number</label>
                                                    <input
                                                        value={line.packageNumber}
                                                        onChange={e =>
                                                            updatePackageLine(index, 'packageNumber', e.target.value)
                                                        }
                                                    />
                                                </div>

                                                <div>
                                                    <label>Quantity to Pack</label>
                                                    <input
                                                        type="number"
                                                        min="0"
                                                        step="any"
                                                        value={line.quantityToPack}
                                                        onChange={e =>
                                                            updatePackageLine(index, 'quantityToPack', e.target.value)
                                                        }
                                                    />
                                                </div>
                                            </div>

                                            <button
                                                type="button"
                                                className="packing-split-btn"
                                                onClick={() => addPackageLine(index)}
                                            >
                                                + Split into another package
                                            </button>
                                        </div>
                                    ))}

                                    <div className="packing-form-group">
                                        <label>Remarks</label>
                                        <textarea
                                            value={packageRemarks}
                                            onChange={e => setPackageRemarks(e.target.value)}
                                            maxLength={500}
                                            placeholder="Optional packing remarks..."
                                        />
                                    </div>
                                </>
                            )}

                        </div>

                        <div className="packing-modal-footer">
                            <button
                                className="packing-secondary-btn"
                                onClick={() => setShowCreateModal(false)}
                                disabled={processing}
                            >
                                Cancel
                            </button>

                            <button
                                className="packing-primary-btn"
                                onClick={createPackingTask}
                                disabled={processing || !selectedPickingTask}
                            >
                                {processing ? 'Creating...' : 'Create Packing Task'}
                            </button>
                        </div>

                    </div>
                </div>
            )}

            {/* PACKING TASK DETAILS */}

            {selectedTask && (
                <div
                    className="packing-modal-overlay"
                    onMouseDown={e => {
                        if (e.target === e.currentTarget) closeTask()
                    }}
                >
                    <div className="packing-modal">

                        <div className="packing-modal-header">
                            <div>
                                <h2>Packing Task Details</h2>
                                <p>{getValue(selectedTask, 'PackingTaskNumber')}</p>
                            </div>

                            <button
                                className="packing-close-btn"
                                onClick={closeTask}
                                disabled={processing}
                            >
                                ×
                            </button>
                        </div>

                        <div className="packing-modal-body">

                            {error && (
                                <div className="packing-alert packing-alert-error">
                                    {error}
                                    <button onClick={() => setError('')}>×</button>
                                </div>
                            )}

                            {success && (
                                <div className="packing-alert packing-alert-success">
                                    {success}
                                    <button onClick={() => setSuccess('')}>×</button>
                                </div>
                            )}

                            {detailsLoading ? (
                                <div className="packing-empty">
                                    Loading packing details...
                                </div>
                            ) : (
                                <>
                                    <div className="packing-selected-info">
                                        <div>
                                            <span>Picking Task</span>
                                            <strong>
                                                {getValue(selectedTask, 'PickingTaskNumber')}
                                            </strong>
                                        </div>

                                        <div>
                                            <span>Sales Order</span>
                                            <strong>
                                                {getValue(selectedTask, 'SalesOrderNumber')}
                                            </strong>
                                        </div>

                                        <div>
                                            <span>Created Date</span>
                                            <strong>
                                                {formatDate(getValue(selectedTask, 'CreatedAt'))}
                                            </strong>
                                        </div>

                                        <div>
                                            <span>Status</span>
                                            <strong>
                                                <span className={`packing-status ${statusClass(taskStatus)}`}>
                                                    {taskStatus}
                                                </span>
                                            </strong>
                                        </div>
                                    </div>

                                    <div className="packing-progress-section">
                                        <div className="packing-progress-label">
                                            <strong>Packing Progress</strong>
                                            <span>{packingProgress.toFixed(1)}%</span>
                                        </div>

                                        <div className="packing-progress-track">
                                            <div
                                                className="packing-progress-fill"
                                                style={{ width: `${packingProgress}%` }}
                                            />
                                        </div>

                                        <small>
                                            {formatQuantity(totalPacked)} packed out of {formatQuantity(totalToPack)}
                                        </small>
                                    </div>

                                    <div className="packing-section-heading">
                                        <div>
                                            <h3>Package Lines</h3>
                                            <p>
                                                Confirm the quantity packed for each package.
                                            </p>
                                        </div>
                                    </div>

                                    <div className="packing-table-container">
                                        <table className="packing-table">
                                            <thead>
                                                <tr>
                                                    <th>Package</th>
                                                    <th>Item</th>
                                                    <th>Batch / Lot</th>
                                                    <th>Bin</th>
                                                    <th>To Pack</th>
                                                    <th>Packed</th>
                                                    <th>Remaining</th>
                                                    <th>Confirm</th>
                                                </tr>
                                            </thead>

                                            <tbody>
                                                {taskLines.length === 0 ? (
                                                    <tr>
                                                        <td colSpan="8" className="packing-empty">
                                                            No package lines found.
                                                        </td>
                                                    </tr>
                                                ) : taskLines.map(line => {
                                                    const lineId = getValue(line, 'PackingTaskLineId')
                                                    const remaining = Number(
                                                        getValue(line, 'RemainingQuantity') || 0
                                                    )

                                                    const isPacked =
                                                        String(getValue(line, 'Status')).toUpperCase() === 'PACKED' ||
                                                        remaining <= 0

                                                    return (
                                                        <tr key={lineId}>
                                                            <td>
                                                                <strong>{getValue(line, 'PackageNumber')}</strong>
                                                            </td>

                                                            <td>
                                                                <strong>{getValue(line, 'ItemCode')}</strong>
                                                                <small>{getValue(line, 'ItemName')}</small>
                                                            </td>

                                                            <td>{getValue(line, 'BatchCode')}</td>
                                                            <td>{getValue(line, 'BinCode')}</td>

                                                            <td>{formatQuantity(getValue(line, 'QuantityToPack'))}</td>
                                                            <td>{formatQuantity(getValue(line, 'QuantityPacked'))}</td>
                                                            <td>{formatQuantity(remaining)}</td>

                                                            <td>
                                                                {canPack && !isPacked ? (
                                                                    <div className="packing-confirm-cell">
                                                                        <input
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

                                                                        <button
                                                                            className="packing-confirm-btn"
                                                                            disabled={processing}
                                                                            onClick={() => confirmPackedQuantity(line)}
                                                                        >
                                                                            Confirm
                                                                        </button>
                                                                    </div>
                                                                ) : (
                                                                    <span className={`packing-status ${isPacked ? 'packing-status-completed' : 'packing-status-default'}`}>
                                                                        {isPacked ? 'Packed' : getValue(line, 'Status')}
                                                                    </span>
                                                                )}
                                                            </td>
                                                        </tr>
                                                    )
                                                })}
                                            </tbody>
                                        </table>
                                    </div>
                                </>
                            )}

                        </div>

                        <div className="packing-modal-footer">
                            {canStart && (
                                <button
                                    className="packing-primary-btn"
                                    onClick={startPacking}
                                    disabled={processing || detailsLoading}
                                >
                                    {processing ? 'Starting...' : 'Start Packing'}
                                </button>
                            )}

                            <button
                                className="packing-secondary-btn"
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

export default PackingPage

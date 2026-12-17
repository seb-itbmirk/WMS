
import { useCallback, useEffect, useMemo, useState } from 'react'
import api from '../../../services/api'
import './dispatches.css'

const formatDate = (value) => {
    if (!value) return '—'

    return new Date(value).toLocaleString()
}

const formatStatus = (status) =>
    (status || 'UNKNOWN').replaceAll('_', ' ')

const statusClass = (status) =>
    `dispatch-status status-${(status || '').toLowerCase().replaceAll('_', '-')}`

const statusTransitions = {
    READY: ['DISPATCHED', 'CANCELLED'],
    DISPATCHED: ['IN_TRANSIT', 'DELIVERED'],
    IN_TRANSIT: ['DELIVERED'],
    DELIVERED: [],
    CANCELLED: []
}

function Dispatches() {
    const [dispatches, setDispatches] = useState([])
    const [packingTasks, setPackingTasks] = useState([])

    const [loading, setLoading] = useState(true)
    const [saving, setSaving] = useState(false)
    const [error, setError] = useState('')
    const [success, setSuccess] = useState('')

    const [search, setSearch] = useState('')
    const [statusFilter, setStatusFilter] = useState('ALL')

    const [showCreateModal, setShowCreateModal] = useState(false)
    const [selectedDispatch, setSelectedDispatch] = useState(null)

    const [form, setForm] = useState({
        packingTaskId: '',
        carrierName: '',
        trackingNumber: '',
        vehicleNumber: '',
        driverName: '',
        driverContactNumber: '',
        remarks: ''
    })

    const loadData = useCallback(async () => {
        setLoading(true)
        setError('')

        try {
            const [dispatchResponse, packingResponse] = await Promise.all([
                api.get('/dispatches'),
                api.get('/packing-tasks')
            ])

            setDispatches(Array.isArray(dispatchResponse.data)
                ? dispatchResponse.data
                : [])

            setPackingTasks(Array.isArray(packingResponse.data)
                ? packingResponse.data
                : [])
        } catch (err) {
            console.error('Error loading dispatches:', err)
            setError(
                err.response?.data?.message ||
                'Unable to load dispatch records.'
            )
        } finally {
            setLoading(false)
        }
    }, [])

    useEffect(() => {
        loadData()
    }, [loadData])

    const availablePackingTasks = useMemo(() => {
        const dispatchedPackingIds = new Set(
            dispatches.map(x => Number(x.packingTaskId))
        )

        return packingTasks.filter(task =>
            task.status?.toUpperCase() === 'COMPLETED' &&
            !dispatchedPackingIds.has(Number(task.packingTaskId))
        )
    }, [packingTasks, dispatches])

    const filteredDispatches = useMemo(() => {
        return dispatches.filter(dispatch => {
            const matchesSearch = [
                dispatch.dispatchNumber,
                dispatch.packingTaskNumber,
                dispatch.pickingTaskNumber,
                dispatch.salesOrderNumber,
                dispatch.carrierName,
                dispatch.trackingNumber,
                dispatch.driverName
            ].some(value =>
                String(value || '')
                    .toLowerCase()
                    .includes(search.toLowerCase())
            )

            const matchesStatus =
                statusFilter === 'ALL' ||
                dispatch.status?.toUpperCase() === statusFilter

            return matchesSearch && matchesStatus
        })
    }, [dispatches, search, statusFilter])

    const summary = useMemo(() => ({
        total: dispatches.length,
        ready: dispatches.filter(x => x.status === 'READY').length,
        inTransit: dispatches.filter(x =>
            ['DISPATCHED', 'IN_TRANSIT'].includes(x.status)
        ).length,
        delivered: dispatches.filter(x => x.status === 'DELIVERED').length
    }), [dispatches])

    const updateForm = (field, value) => {
        setForm(previous => ({
            ...previous,
            [field]: value
        }))
    }

    const openCreateModal = () => {
        setError('')
        setSuccess('')

        setForm({
            packingTaskId: '',
            carrierName: '',
            trackingNumber: '',
            vehicleNumber: '',
            driverName: '',
            driverContactNumber: '',
            remarks: ''
        })

        setShowCreateModal(true)
    }

    const createDispatch = async (event) => {
        event.preventDefault()

        if (!form.packingTaskId) {
            setError('Please select a completed packing task.')
            return
        }

        setSaving(true)
        setError('')
        setSuccess('')

        try {
            const payload = {
                carrierName: form.carrierName.trim() || null,
                trackingNumber: form.trackingNumber.trim() || null,
                vehicleNumber: form.vehicleNumber.trim() || null,
                driverName: form.driverName.trim() || null,
                driverContactNumber: form.driverContactNumber.trim() || null,
                remarks: form.remarks.trim() || null
            }

            await api.post(
                `/dispatches/packing-tasks/${form.packingTaskId}`,
                payload
            )

            setShowCreateModal(false)
            setSuccess('Dispatch record created successfully.')

            await loadData()
        } catch (err) {
            setError(
                err.response?.data?.message ||
                'Unable to create dispatch record.'
            )
        } finally {
            setSaving(false)
        }
    }

    const updateStatus = async (dispatch, newStatus) => {
        const confirmed = window.confirm(
            `Change ${dispatch.dispatchNumber} status to ${formatStatus(newStatus)}?`
        )

        if (!confirmed) return

        setSaving(true)
        setError('')
        setSuccess('')

        try {
            await api.put(`/dispatches/${dispatch.dispatchId}/status`, {
                status: newStatus,
                trackingNumber: dispatch.trackingNumber || null,
                remarks: null
            })

            setSuccess(
                `${dispatch.dispatchNumber} updated to ${formatStatus(newStatus)}.`
            )

            if (selectedDispatch?.dispatchId === dispatch.dispatchId) {
                setSelectedDispatch(null)
            }

            await loadData()
        } catch (err) {
            setError(
                err.response?.data?.message ||
                'Unable to update dispatch status.'
            )
        } finally {
            setSaving(false)
        }
    }

    const openDetails = async (dispatch) => {
        try {
            const response = await api.get(
                `/dispatches/${dispatch.dispatchId}`
            )

            setSelectedDispatch(response.data)
        } catch (err) {
            setError(
                err.response?.data?.message ||
                'Unable to load dispatch details.'
            )
        }
    }

    return (
        <div className="dispatches-page">

            {/* PAGE HEADER */}
            <div className="dispatches-header">
                <div>
                    <h1>Dispatch Management</h1>
                    <p>
                        Manage outbound shipments, carriers, vehicles and
                        delivery dispatch records.
                    </p>
                </div>

                <button
                    className="dispatch-primary-button"
                    onClick={openCreateModal}
                    disabled={availablePackingTasks.length === 0}
                >
                    + Create Dispatch
                </button>
            </div>

            {/* ALERTS */}
            {error && (
                <div className="dispatch-alert error">
                    {error}
                    <button onClick={() => setError('')}>×</button>
                </div>
            )}

            {success && (
                <div className="dispatch-alert success">
                    {success}
                    <button onClick={() => setSuccess('')}>×</button>
                </div>
            )}

            {/* SUMMARY */}
            <div className="dispatch-summary-grid">
                <div className="dispatch-summary-card">
                    <span>Total Dispatches</span>
                    <strong>{summary.total}</strong>
                </div>

                <div className="dispatch-summary-card">
                    <span>Ready for Dispatch</span>
                    <strong>{summary.ready}</strong>
                </div>

                <div className="dispatch-summary-card">
                    <span>In Transit</span>
                    <strong>{summary.inTransit}</strong>
                </div>

                <div className="dispatch-summary-card">
                    <span>Delivered</span>
                    <strong>{summary.delivered}</strong>
                </div>
            </div>

            {/* DISPATCH TABLE */}
            <div className="dispatches-panel">
                <div className="dispatches-panel-header">
                    <div>
                        <h2>Dispatch Records</h2>
                        <p>View and manage all warehouse dispatches.</p>
                    </div>

                    <button
                        className="dispatch-secondary-button"
                        onClick={loadData}
                        disabled={loading}
                    >
                        ↻ Refresh
                    </button>
                </div>

                <div className="dispatch-toolbar">
                    <input
                        type="text"
                        placeholder="Search dispatch, order, carrier or tracking number..."
                        value={search}
                        onChange={e => setSearch(e.target.value)}
                    />

                    <select
                        value={statusFilter}
                        onChange={e => setStatusFilter(e.target.value)}
                    >
                        <option value="ALL">All Statuses</option>
                        <option value="READY">Ready</option>
                        <option value="DISPATCHED">Dispatched</option>
                        <option value="IN_TRANSIT">In Transit</option>
                        <option value="DELIVERED">Delivered</option>
                        <option value="CANCELLED">Cancelled</option>
                    </select>
                </div>

                <div className="dispatch-table-wrapper">
                    <table className="dispatch-table">
                        <thead>
                            <tr>
                                <th>Dispatch No.</th>
                                <th>Sales Order</th>
                                <th>Packing Task</th>
                                <th>Carrier</th>
                                <th>Tracking Number</th>
                                <th>Driver</th>
                                <th>Status</th>
                                <th>Created At</th>
                                <th>Actions</th>
                            </tr>
                        </thead>

                        <tbody>
                            {loading ? (
                                <tr>
                                    <td colSpan="9" className="dispatch-empty">
                                        Loading dispatch records...
                                    </td>
                                </tr>
                            ) : filteredDispatches.length === 0 ? (
                                <tr>
                                    <td colSpan="9" className="dispatch-empty">
                                        No dispatch records found.
                                    </td>
                                </tr>
                            ) : (
                                filteredDispatches.map(dispatch => (
                                    <tr key={dispatch.dispatchId}>
                                        <td>
                                            <strong>{dispatch.dispatchNumber}</strong>
                                        </td>

                                        <td>{dispatch.salesOrderNumber}</td>
                                        <td>{dispatch.packingTaskNumber}</td>
                                        <td>{dispatch.carrierName || '—'}</td>
                                        <td>{dispatch.trackingNumber || '—'}</td>
                                        <td>{dispatch.driverName || '—'}</td>

                                        <td>
                                            <span className={statusClass(dispatch.status)}>
                                                {formatStatus(dispatch.status)}
                                            </span>
                                        </td>

                                        <td>{formatDate(dispatch.createdAt)}</td>

                                        <td>
                                            <div className="dispatch-actions">
                                                <button
                                                    className="dispatch-view-button"
                                                    onClick={() => openDetails(dispatch)}
                                                >
                                                    View
                                                </button>

                                                {statusTransitions[dispatch.status]?.length > 0 && (
                                                    <select
                                                        className="dispatch-status-select"
                                                        value=""
                                                        disabled={saving}
                                                        onChange={e => {
                                                            if (e.target.value) {
                                                                updateStatus(
                                                                    dispatch,
                                                                    e.target.value
                                                                )
                                                            }
                                                        }}
                                                    >
                                                        <option value="">Update</option>

                                                        {statusTransitions[dispatch.status].map(status => (
                                                            <option key={status} value={status}>
                                                                {formatStatus(status)}
                                                            </option>
                                                        ))}
                                                    </select>
                                                )}
                                            </div>
                                        </td>
                                    </tr>
                                ))
                            )}
                        </tbody>
                    </table>
                </div>

                <div className="dispatch-table-footer">
                    Showing {filteredDispatches.length} of {dispatches.length} dispatch records
                </div>
            </div>

            {/* CREATE DISPATCH MODAL */}
            {showCreateModal && (
                <div
                    className="dispatch-modal-overlay"
                    onMouseDown={e => {
                        if (e.target === e.currentTarget && !saving) {
                            setShowCreateModal(false)
                        }
                    }}
                >
                    <div className="dispatch-modal">
                        <div className="dispatch-modal-header">
                            <div>
                                <h2>Create Dispatch</h2>
                                <p>Create a dispatch from a completed packing task.</p>
                            </div>

                            <button
                                type="button"
                                className="dispatch-modal-close"
                                onClick={() => setShowCreateModal(false)}
                                disabled={saving}
                            >
                                ×
                            </button>
                        </div>

                        <form onSubmit={createDispatch}>
                            <div className="dispatch-modal-body">

                                <div className="dispatch-form-section">
                                    <h3>Packing Information</h3>

                                    <div className="dispatch-field">
                                        <label>
                                            Completed Packing Task <span>*</span>
                                        </label>

                                        <select
                                            required
                                            value={form.packingTaskId}
                                            onChange={e =>
                                                updateForm('packingTaskId', e.target.value)
                                            }
                                        >
                                            <option value="">Select packing task</option>

                                            {availablePackingTasks.map(task => (
                                                <option
                                                    key={task.packingTaskId}
                                                    value={task.packingTaskId}
                                                >
                                                    {task.packingTaskNumber} — {task.salesOrderNumber}
                                                </option>
                                            ))}
                                        </select>

                                        {availablePackingTasks.length === 0 && (
                                            <small>
                                                No completed packing tasks are available for dispatch.
                                            </small>
                                        )}
                                    </div>
                                </div>

                                <div className="dispatch-form-section">
                                    <h3>Carrier Information</h3>

                                    <div className="dispatch-form-grid">
                                        <div className="dispatch-field">
                                            <label>Carrier Name</label>
                                            <input
                                                maxLength="150"
                                                value={form.carrierName}
                                                onChange={e => updateForm('carrierName', e.target.value)}
                                                placeholder="Enter carrier name"
                                            />
                                        </div>

                                        <div className="dispatch-field">
                                            <label>Tracking Number</label>
                                            <input
                                                maxLength="100"
                                                value={form.trackingNumber}
                                                onChange={e => updateForm('trackingNumber', e.target.value)}
                                                placeholder="Enter tracking number"
                                            />
                                        </div>
                                    </div>
                                </div>

                                <div className="dispatch-form-section">
                                    <h3>Vehicle and Driver Information</h3>

                                    <div className="dispatch-form-grid">
                                        <div className="dispatch-field">
                                            <label>Vehicle Number</label>
                                            <input
                                                maxLength="50"
                                                value={form.vehicleNumber}
                                                onChange={e => updateForm('vehicleNumber', e.target.value)}
                                                placeholder="Enter vehicle plate number"
                                            />
                                        </div>

                                        <div className="dispatch-field">
                                            <label>Driver Name</label>
                                            <input
                                                maxLength="150"
                                                value={form.driverName}
                                                onChange={e => updateForm('driverName', e.target.value)}
                                                placeholder="Enter driver name"
                                            />
                                        </div>

                                        <div className="dispatch-field full-width">
                                            <label>Driver Contact Number</label>
                                            <input
                                                maxLength="50"
                                                value={form.driverContactNumber}
                                                onChange={e => updateForm('driverContactNumber', e.target.value)}
                                                placeholder="Enter driver contact number"
                                            />
                                        </div>
                                    </div>
                                </div>

                                <div className="dispatch-form-section">
                                    <h3>Additional Information</h3>

                                    <div className="dispatch-field">
                                        <label>Remarks</label>
                                        <textarea
                                            maxLength="1000"
                                            rows="3"
                                            value={form.remarks}
                                            onChange={e => updateForm('remarks', e.target.value)}
                                            placeholder="Enter dispatch remarks..."
                                        />
                                    </div>
                                </div>

                            </div>

                            <div className="dispatch-modal-footer">
                                <button
                                    type="button"
                                    className="dispatch-secondary-button"
                                    onClick={() => setShowCreateModal(false)}
                                    disabled={saving}
                                >
                                    Cancel
                                </button>

                                <button
                                    type="submit"
                                    className="dispatch-primary-button"
                                    disabled={saving || availablePackingTasks.length === 0}
                                >
                                    {saving ? 'Creating...' : 'Create Dispatch'}
                                </button>
                            </div>
                        </form>
                    </div>
                </div>
            )}

            {/* DISPATCH DETAILS MODAL */}
            {selectedDispatch && (
                <div className="dispatch-modal-overlay">
                    <div className="dispatch-detail-modal">
                        <div className="dispatch-modal-header">
                            <div>
                                <h2>{selectedDispatch.dispatchNumber}</h2>
                                <p>Dispatch record details</p>
                            </div>

                            <button
                                className="dispatch-modal-close"
                                onClick={() => setSelectedDispatch(null)}
                            >
                                ×
                            </button>
                        </div>

                        <div className="dispatch-detail-body">

                            <div className="dispatch-detail-status">
                                <span className={statusClass(selectedDispatch.status)}>
                                    {formatStatus(selectedDispatch.status)}
                                </span>
                            </div>

                            <div className="dispatch-detail-grid">
                                <div>
                                    <label>Sales Order</label>
                                    <strong>{selectedDispatch.salesOrderNumber}</strong>
                                </div>

                                <div>
                                    <label>Packing Task</label>
                                    <strong>{selectedDispatch.packingTaskNumber}</strong>
                                </div>

                                <div>
                                    <label>Picking Task</label>
                                    <strong>{selectedDispatch.pickingTaskNumber}</strong>
                                </div>

                                <div>
                                    <label>Carrier</label>
                                    <strong>{selectedDispatch.carrierName || '—'}</strong>
                                </div>

                                <div>
                                    <label>Tracking Number</label>
                                    <strong>{selectedDispatch.trackingNumber || '—'}</strong>
                                </div>

                                <div>
                                    <label>Vehicle Number</label>
                                    <strong>{selectedDispatch.vehicleNumber || '—'}</strong>
                                </div>

                                <div>
                                    <label>Driver</label>
                                    <strong>{selectedDispatch.driverName || '—'}</strong>
                                </div>

                                <div>
                                    <label>Driver Contact</label>
                                    <strong>{selectedDispatch.driverContactNumber || '—'}</strong>
                                </div>

                                <div>
                                    <label>Dispatched By</label>
                                    <strong>{selectedDispatch.dispatchedByName || '—'}</strong>
                                </div>

                                <div>
                                    <label>Created At</label>
                                    <strong>{formatDate(selectedDispatch.createdAt)}</strong>
                                </div>

                                <div>
                                    <label>Dispatched At</label>
                                    <strong>{formatDate(selectedDispatch.dispatchedAt)}</strong>
                                </div>

                                <div>
                                    <label>Delivered At</label>
                                    <strong>{formatDate(selectedDispatch.deliveredAt)}</strong>
                                </div>
                            </div>

                            <div className="dispatch-detail-remarks">
                                <label>Remarks</label>
                                <p>{selectedDispatch.remarks || 'No remarks provided.'}</p>
                            </div>

                            {statusTransitions[selectedDispatch.status]?.length > 0 && (
                                <div className="dispatch-detail-actions">
                                    <label>Update Dispatch Status</label>

                                    <div>
                                        {statusTransitions[selectedDispatch.status].map(status => (
                                            <button
                                                key={status}
                                                className={
                                                    status === 'CANCELLED'
                                                        ? 'dispatch-danger-button'
                                                        : 'dispatch-primary-button'
                                                }
                                                disabled={saving}
                                                onClick={() => updateStatus(selectedDispatch, status)}
                                            >
                                                {formatStatus(status)}
                                            </button>
                                        ))}
                                    </div>
                                </div>
                            )}
                        </div>

                        <div className="dispatch-modal-footer">
                            <button
                                className="dispatch-secondary-button"
                                onClick={() => setSelectedDispatch(null)}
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

export default Dispatches

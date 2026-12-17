
import { useCallback, useEffect, useMemo, useState } from 'react'
import api from '../../../services/api'
import './deliverytracking.css'

const STATUS_OPTIONS = [
    'IN_TRANSIT',
    'OUT_FOR_DELIVERY',
    'DELIVERED',
    'DELIVERY_FAILED'
]

const STATUS_TRANSITIONS = {
    DISPATCHED: ['IN_TRANSIT'],
    IN_TRANSIT: ['OUT_FOR_DELIVERY', 'DELIVERED', 'DELIVERY_FAILED'],
    OUT_FOR_DELIVERY: ['DELIVERED', 'DELIVERY_FAILED'],
    DELIVERY_FAILED: ['IN_TRANSIT', 'OUT_FOR_DELIVERY']
}

const formatStatus = (status = '') =>
    status.replaceAll('_', ' ').toLowerCase().replace(/\b\w/g, char => char.toUpperCase())

const formatDate = value => {
    if (!value) return '—'

    const date = new Date(value)

    return Number.isNaN(date.getTime())
        ? '—'
        : date.toLocaleString()
}

const getErrorMessage = error =>
    error.response?.data?.message ||
    error.response?.data?.title ||
    error.message ||
    'Something went wrong.'

function DeliveryTracking() {
    const [dispatches, setDispatches] = useState([])
    const [selectedDispatch, setSelectedDispatch] = useState(null)
    const [events, setEvents] = useState([])
    const [loading, setLoading] = useState(true)
    const [eventsLoading, setEventsLoading] = useState(false)
    const [saving, setSaving] = useState(false)
    const [error, setError] = useState('')
    const [search, setSearch] = useState('')
    const [statusFilter, setStatusFilter] = useState('ALL')
    const [showEventModal, setShowEventModal] = useState(false)

    const [form, setForm] = useState({
        status: '',
        location: '',
        description: '',
        eventAt: ''
    })

    const loadDispatches = useCallback(async () => {
        try {
            setLoading(true)
            setError('')

            const response = await api.get('/dispatches')

            const data = Array.isArray(response.data)
                ? response.data
                : []

            setDispatches(data)
        } catch (err) {
            setError(getErrorMessage(err))
        } finally {
            setLoading(false)
        }
    }, [])

    const loadEvents = useCallback(async dispatchId => {
        try {
            setEventsLoading(true)

            const response = await api.get(
                `/delivery-tracking/dispatch/${dispatchId}`
            )

            setEvents(Array.isArray(response.data) ? response.data : [])
        } catch (err) {
            setEvents([])
            setError(getErrorMessage(err))
        } finally {
            setEventsLoading(false)
        }
    }, [])

    useEffect(() => {
        loadDispatches()
    }, [loadDispatches])

    const filteredDispatches = useMemo(() => {
        const keyword = search.trim().toLowerCase()

        return dispatches.filter(dispatch => {
            const matchesSearch =
                !keyword ||
                [
                    dispatch.dispatchNumber,
                    dispatch.packingTaskNumber,
                    dispatch.pickingTaskNumber,
                    dispatch.salesOrderNumber,
                    dispatch.carrierName,
                    dispatch.trackingNumber,
                    dispatch.driverName
                ].some(value =>
                    String(value || '').toLowerCase().includes(keyword)
                )

            const matchesStatus =
                statusFilter === 'ALL' ||
                dispatch.status === statusFilter

            return matchesSearch && matchesStatus
        })
    }, [dispatches, search, statusFilter])

    const summary = useMemo(() => ({
        total: dispatches.length,
        dispatched: dispatches.filter(x => x.status === 'DISPATCHED').length,
        inTransit: dispatches.filter(x =>
            ['IN_TRANSIT', 'OUT_FOR_DELIVERY'].includes(x.status)
        ).length,
        delivered: dispatches.filter(x => x.status === 'DELIVERED').length,
        failed: dispatches.filter(x => x.status === 'DELIVERY_FAILED').length
    }), [dispatches])

    const openTracking = async dispatch => {
        setSelectedDispatch(dispatch)
        setEvents([])
        setError('')
        await loadEvents(dispatch.dispatchId)
    }

    const openEventModal = () => {
        if (!selectedDispatch) return

        const allowedStatuses =
            STATUS_TRANSITIONS[selectedDispatch.status] || []

        if (allowedStatuses.length === 0) {
            setError('No further tracking status updates are available.')
            return
        }

        setForm({
            status: allowedStatuses[0],
            location: '',
            description: '',
            eventAt: ''
        })

        setError('')
        setShowEventModal(true)
    }

    const handleCreateEvent = async event => {
        event.preventDefault()

        if (!selectedDispatch || !form.status) return

        try {
            setSaving(true)
            setError('')

            const payload = {
                status: form.status,
                location: form.location.trim() || null,
                description: form.description.trim() || null,
                eventAt: form.eventAt
                    ? new Date(form.eventAt).toISOString()
                    : null
            }

            await api.post(
                `/delivery-tracking/dispatch/${selectedDispatch.dispatchId}`,
                payload
            )

            setShowEventModal(false)

            await Promise.all([
                loadDispatches(),
                loadEvents(selectedDispatch.dispatchId)
            ])

            setSelectedDispatch(current => current
                ? { ...current, status: form.status }
                : current
            )
        } catch (err) {
            setError(getErrorMessage(err))
        } finally {
            setSaving(false)
        }
    }

    const closeDetails = () => {
        setSelectedDispatch(null)
        setEvents([])
        setShowEventModal(false)
        setError('')
    }

    return (
        <div className="delivery-page">

            {/* HEADER */}
            <div className="delivery-header">
                <div>
                    <h1>Delivery Tracking</h1>
                    <p>Monitor shipment progress and record delivery updates.</p>
                </div>

                <button
                    type="button"
                    className="delivery-secondary-button"
                    onClick={loadDispatches}
                    disabled={loading}
                >
                    Refresh
                </button>
            </div>

            {/* SUMMARY */}
            <div className="delivery-summary-grid">
                <div className="delivery-summary-card">
                    <span className="delivery-summary-label">Total Shipments</span>
                    <strong className="delivery-summary-value">{summary.total}</strong>
                </div>

                <div className="delivery-summary-card">
                    <span className="delivery-summary-label">Dispatched</span>
                    <strong className="delivery-summary-value">{summary.dispatched}</strong>
                </div>

                <div className="delivery-summary-card">
                    <span className="delivery-summary-label">In Progress</span>
                    <strong className="delivery-summary-value">{summary.inTransit}</strong>
                </div>

                <div className="delivery-summary-card">
                    <span className="delivery-summary-label">Delivered</span>
                    <strong className="delivery-summary-value">{summary.delivered}</strong>
                </div>
            </div>

            {/* ERROR */}
            {error && (
                <div className="delivery-error">
                    {error}
                    <button
                        type="button"
                        onClick={() => setError('')}
                        aria-label="Dismiss error"
                    >
                        ×
                    </button>
                </div>
            )}

            {/* DISPATCH TABLE */}
            <div className="delivery-panel">
                <div className="delivery-panel-header">
                    <div>
                        <h2>Shipment Records</h2>
                        <p>Select a shipment to view its tracking history.</p>
                    </div>
                </div>

                <div className="delivery-filters">
                    <div className="delivery-search">
                        <input
                            type="text"
                            placeholder="Search dispatch, order, carrier or tracking number..."
                            value={search}
                            onChange={event => setSearch(event.target.value)}
                        />
                    </div>

                    <select
                        value={statusFilter}
                        onChange={event => setStatusFilter(event.target.value)}
                    >
                        <option value="ALL">All Statuses</option>
                        <option value="DISPATCHED">Dispatched</option>
                        <option value="IN_TRANSIT">In Transit</option>
                        <option value="OUT_FOR_DELIVERY">Out for Delivery</option>
                        <option value="DELIVERED">Delivered</option>
                        <option value="DELIVERY_FAILED">Delivery Failed</option>
                    </select>
                </div>

                {loading ? (
                    <div className="delivery-loading">
                        Loading shipment records...
                    </div>
                ) : (
                    <div className="delivery-table-wrapper">
                        <table className="delivery-table">
                            <thead>
                                <tr>
                                    <th>Dispatch No.</th>
                                    <th>Sales Order</th>
                                    <th>Carrier</th>
                                    <th>Tracking No.</th>
                                    <th>Driver</th>
                                    <th>Status</th>
                                    <th>Created</th>
                                    <th>Action</th>
                                </tr>
                            </thead>

                            <tbody>
                                {filteredDispatches.length === 0 ? (
                                    <tr>
                                        <td colSpan="8" className="delivery-empty">
                                            No shipment records found.
                                        </td>
                                    </tr>
                                ) : (
                                    filteredDispatches.map(dispatch => (
                                        <tr key={dispatch.dispatchId}>
                                            <td>
                                                <strong className="delivery-number">
                                                    {dispatch.dispatchNumber}
                                                </strong>
                                            </td>

                                            <td>{dispatch.salesOrderNumber || '—'}</td>
                                            <td>{dispatch.carrierName || '—'}</td>
                                            <td>{dispatch.trackingNumber || '—'}</td>
                                            <td>{dispatch.driverName || '—'}</td>

                                            <td>
                                                <span className={`delivery-status status-${(dispatch.status || '').toLowerCase().replaceAll('_', '-')}`}>
                                                    {formatStatus(dispatch.status)}
                                                </span>
                                            </td>

                                            <td>{formatDate(dispatch.createdAt)}</td>

                                            <td>
                                                <button
                                                    type="button"
                                                    className="delivery-action-button"
                                                    onClick={() => openTracking(dispatch)}
                                                >
                                                    View Tracking
                                                </button>
                                            </td>
                                        </tr>
                                    ))
                                )}
                            </tbody>
                        </table>
                    </div>
                )}
            </div>

            {/* TRACKING DETAILS MODAL */}
            {selectedDispatch && (
                <div
                    className="delivery-modal-overlay"
                    onMouseDown={event => {
                        if (event.target === event.currentTarget) closeDetails()
                    }}
                >
                    <div className="delivery-modal delivery-details-modal">
                        <div className="delivery-modal-header">
                            <div>
                                <h2>Shipment Tracking</h2>
                                <p>{selectedDispatch.dispatchNumber}</p>
                            </div>

                            <button
                                type="button"
                                className="delivery-modal-close"
                                onClick={closeDetails}
                                aria-label="Close"
                            >
                                ×
                            </button>
                        </div>

                        <div className="delivery-modal-body">
                            <div className="delivery-shipment-info">
                                <div>
                                    <span>Sales Order</span>
                                    <strong>{selectedDispatch.salesOrderNumber || '—'}</strong>
                                </div>

                                <div>
                                    <span>Carrier</span>
                                    <strong>{selectedDispatch.carrierName || '—'}</strong>
                                </div>

                                <div>
                                    <span>Tracking Number</span>
                                    <strong>{selectedDispatch.trackingNumber || '—'}</strong>
                                </div>

                                <div>
                                    <span>Vehicle</span>
                                    <strong>{selectedDispatch.vehicleNumber || '—'}</strong>
                                </div>

                                <div>
                                    <span>Driver</span>
                                    <strong>{selectedDispatch.driverName || '—'}</strong>
                                </div>

                                <div>
                                    <span>Driver Contact</span>
                                    <strong>{selectedDispatch.driverContactNumber || '—'}</strong>
                                </div>

                                <div>
                                    <span>Current Status</span>
                                    <strong>
                                        <span className={`delivery-status status-${(selectedDispatch.status || '').toLowerCase().replaceAll('_', '-')}`}>
                                            {formatStatus(selectedDispatch.status)}
                                        </span>
                                    </strong>
                                </div>
                            </div>

                            <div className="delivery-history-header">
                                <div>
                                    <h3>Tracking History</h3>
                                    <p>Shipment status updates and recorded locations.</p>
                                </div>

                                {(STATUS_TRANSITIONS[selectedDispatch.status] || []).length > 0 && (
                                    <button
                                        type="button"
                                        className="delivery-primary-button"
                                        onClick={openEventModal}
                                    >
                                        + Add Update
                                    </button>
                                )}
                            </div>

                            {eventsLoading ? (
                                <div className="delivery-loading">
                                    Loading tracking history...
                                </div>
                            ) : events.length === 0 ? (
                                <div className="delivery-empty-history">
                                    <strong>No tracking events yet</strong>
                                    <span>Tracking updates will appear here once recorded.</span>
                                </div>
                            ) : (
                                <div className="delivery-timeline">
                                    {events.map(item => (
                                        <div
                                            className="delivery-timeline-item"
                                            key={item.deliveryTrackingEventId}
                                        >
                                            <div className="delivery-timeline-marker" />

                                            <div className="delivery-timeline-content">
                                                <div className="delivery-timeline-top">
                                                    <strong>{formatStatus(item.status)}</strong>
                                                    <span>{formatDate(item.eventAt)}</span>
                                                </div>

                                                {item.location && (
                                                    <div className="delivery-event-location">
                                                        {item.location}
                                                    </div>
                                                )}

                                                {item.description && (
                                                    <p>{item.description}</p>
                                                )}

                                                <small>
                                                    Recorded by: {item.recordedByName || 'System'}
                                                </small>
                                            </div>
                                        </div>
                                    ))}
                                </div>
                            )}
                        </div>
                    </div>
                </div>
            )}

            {/* ADD TRACKING EVENT MODAL */}
            {showEventModal && selectedDispatch && (
                <div className="delivery-modal-overlay">
                    <div className="delivery-modal delivery-event-modal">
                        <form onSubmit={handleCreateEvent}>
                            <div className="delivery-modal-header">
                                <div>
                                    <h2>Add Tracking Update</h2>
                                    <p>{selectedDispatch.dispatchNumber}</p>
                                </div>

                                <button
                                    type="button"
                                    className="delivery-modal-close"
                                    onClick={() => setShowEventModal(false)}
                                    aria-label="Close"
                                >
                                    ×
                                </button>
                            </div>

                            <div className="delivery-modal-body">
                                <div className="delivery-form">
                                    <div className="delivery-form-group">
                                        <label>Status *</label>

                                        <select
                                            required
                                            value={form.status}
                                            onChange={event =>
                                                setForm({ ...form, status: event.target.value })
                                            }
                                        >
                                            {(STATUS_TRANSITIONS[selectedDispatch.status] || []).map(status => (
                                                <option key={status} value={status}>
                                                    {formatStatus(status)}
                                                </option>
                                            ))}
                                        </select>
                                    </div>

                                    <div className="delivery-form-group">
                                        <label>Current Location</label>

                                        <input
                                            type="text"
                                            maxLength={250}
                                            placeholder="Enter current shipment location"
                                            value={form.location}
                                            onChange={event =>
                                                setForm({ ...form, location: event.target.value })
                                            }
                                        />
                                    </div>

                                    <div className="delivery-form-group">
                                        <label>Event Date and Time</label>

                                        <input
                                            type="datetime-local"
                                            value={form.eventAt}
                                            onChange={event =>
                                                setForm({ ...form, eventAt: event.target.value })
                                            }
                                        />

                                        <small>
                                            Leave blank to use the current server time.
                                        </small>
                                    </div>

                                    <div className="delivery-form-group">
                                        <label>Description</label>

                                        <textarea
                                            rows="4"
                                            maxLength={1000}
                                            placeholder="Add shipment update details..."
                                            value={form.description}
                                            onChange={event =>
                                                setForm({ ...form, description: event.target.value })
                                            }
                                        />
                                    </div>
                                </div>
                            </div>

                            <div className="delivery-modal-footer">
                                <button
                                    type="button"
                                    className="delivery-secondary-button"
                                    onClick={() => setShowEventModal(false)}
                                    disabled={saving}
                                >
                                    Cancel
                                </button>

                                <button
                                    type="submit"
                                    className="delivery-primary-button"
                                    disabled={saving}
                                >
                                    {saving ? 'Saving...' : 'Save Tracking Update'}
                                </button>
                            </div>
                        </form>
                    </div>
                </div>
            )}
        </div>
    )
}

export default DeliveryTracking

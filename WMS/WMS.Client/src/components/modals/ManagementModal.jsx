
import { useState } from 'react'

function ManagementModal({
    showForm,
    formType,
    editingId,
    formData,
    saving,
    message,
    onClose,
    onInputChange,
    onSave,
    warehouseProcesses = [],
    processesLoading = false
}) {
    const [processSelectionError, setProcessSelectionError] = useState('')

    if (!showForm) return null

    const selectedProcessIds = formData.processIds || []

    const handleProcessChange = (processId, checked) => {
        const nextProcessIds = checked
            ? [...new Set([...selectedProcessIds, processId])]
            : selectedProcessIds.filter(id => id !== processId)

        onInputChange({
            target: {
                name: 'processIds',
                value: nextProcessIds
            }
        })

        setProcessSelectionError('')
    }

    const handleSelectAll = () => {
        onInputChange({
            target: {
                name: 'processIds',
                value: warehouseProcesses.map(process => process.processId)
            }
        })

        setProcessSelectionError('')
    }

    const handleClearAll = () => {
        onInputChange({
            target: {
                name: 'processIds',
                value: []
            }
        })

        setProcessSelectionError('')
    }

    const handleGroupChange = (processIds, checked) => {
        const nextProcessIds = checked
            ? [...new Set([...selectedProcessIds, ...processIds])]
            : selectedProcessIds.filter(id => !processIds.includes(id))

        onInputChange({
            target: {
                name: 'processIds',
                value: nextProcessIds
            }
        })

        setProcessSelectionError('')
    }

    const handleFormSubmit = event => {
        if (
            formType === 'warehouse' &&
            selectedProcessIds.length === 0
        ) {
            event.preventDefault()

            setProcessSelectionError(
                'Please select at least one warehouse operation.'
            )

            return
        }

        setProcessSelectionError('')
        onSave(event)
    }

    const processGroups = [
        {
            name: 'Inbound Operations',
            codes: ['RECEIVING', 'PUTAWAY', 'QUALITY_INSPECTION']
        },
        {
            name: 'Inventory Operations',
            codes: [
                'INVENTORY',
                'STOCK_COUNT',
                'STOCK_TRANSFER',
                'REPLENISHMENT'
            ]
        },
        {
            name: 'Production Operations',
            codes: ['PRODUCTION', 'MATERIAL_ISSUING']
        },
        {
            name: 'Outbound Operations',
            codes: ['PICKING', 'PACKING', 'SHIPPING']
        }
    ]

    return (
        <div className="modal-overlay">
            <div className="management-modal">
                <div className="modal-heading">
                    <div>
                        <span className="eyebrow">
                            {editingId ? 'UPDATE RECORD' : 'NEW RECORD'}
                        </span>

                        <h2>
                            {editingId ? 'Edit ' : 'Add '}
                            {formType === 'warehouse'
                                ? 'warehouse'
                                : 'item category'}
                        </h2>
                    </div>

                    <button
                        className="modal-close"
                        onClick={onClose}
                        type="button"
                    >
                        ×
                    </button>
                </div>

                <form onSubmit={handleFormSubmit}>
                    {formType === 'warehouse' ? (
                        <>
                            <label>Warehouse code</label>
                            <input
                                name="warehouseCode"
                                value={formData.warehouseCode || ''}
                                onChange={onInputChange}
                                required
                                maxLength={30}
                                placeholder="e.g. WH001"
                                disabled={!!editingId}
                            />

                            <label>Warehouse name</label>
                            <input
                                name="warehouseName"
                                value={formData.warehouseName || ''}
                                onChange={onInputChange}
                                required
                                maxLength={150}
                                placeholder="Enter warehouse name"
                            />

                            <label>City</label>
                            <input
                                name="city"
                                value={formData.city || ''}
                                onChange={onInputChange}
                                placeholder="Enter city"
                            />

                            <label>Address</label>
                            <textarea
                                name="address"
                                value={formData.address || ''}
                                onChange={onInputChange}
                                placeholder="Enter warehouse address"
                            />

                            <div className="warehouse-process-section">
                                <div className="warehouse-process-heading">
                                    <h3>Warehouse Operations</h3>
                                    <p>
                                        Select the operations that this
                                        warehouse is capable of performing.
                                        You can select multiple operations.
                                    </p>
                                </div>

                                {processesLoading ? (
                                    <p>Loading warehouse processes...</p>
                                ) : warehouseProcesses.length === 0 ? (
                                    <p className="form-error">
                                        No warehouse processes are available.
                                    </p>
                                ) : (
                                    <>
                                        <div className="warehouse-process-toolbar">
                                            <div className="warehouse-process-summary">
                                                <strong>
                                                    {selectedProcessIds.length}
                                                </strong>
                                                {' '}/{' '}
                                                {warehouseProcesses.length}
                                                {' '}operations selected
                                            </div>

                                            <div className="warehouse-process-actions">
                                                <button
                                                    type="button"
                                                    className="secondary-button"
                                                    onClick={handleSelectAll}
                                                >
                                                    Select All
                                                </button>

                                                <button
                                                    type="button"
                                                    className="secondary-button"
                                                    onClick={handleClearAll}
                                                >
                                                    Clear All
                                                </button>
                                            </div>
                                        </div>

                                        {processGroups.map(group => {
                                            const groupProcesses =
                                                warehouseProcesses.filter(
                                                    process =>
                                                        group.codes.includes(
                                                            process.processCode
                                                        )
                                                )

                                            if (groupProcesses.length === 0) {
                                                return null
                                            }

                                            const groupProcessIds =
                                                groupProcesses.map(
                                                    process => process.processId
                                                )

                                            const selectedInGroup =
                                                groupProcessIds.filter(
                                                    id =>
                                                        selectedProcessIds.includes(id)
                                                ).length

                                            const allGroupSelected =
                                                selectedInGroup ===
                                                groupProcessIds.length

                                            return (
                                                <div
                                                    className="warehouse-process-group"
                                                    key={group.name}
                                                >
                                                    <div className="warehouse-process-group-heading">
                                                        <div>
                                                            <h4>{group.name}</h4>

                                                            <small>
                                                                {selectedInGroup}
                                                                {' '}of{' '}
                                                                {groupProcesses.length}
                                                                {' '}selected
                                                            </small>
                                                        </div>

                                                        <button
                                                            type="button"
                                                            className="secondary-button"
                                                            onClick={() =>
                                                                handleGroupChange(
                                                                    groupProcessIds,
                                                                    !allGroupSelected
                                                                )
                                                            }
                                                        >
                                                            {allGroupSelected
                                                                ? 'Clear Group'
                                                                : 'Select Group'}
                                                        </button>
                                                    </div>

                                                    <div className="warehouse-process-options">
                                                        {groupProcesses.map(process => (
                                                            <label
                                                                className="warehouse-process-option"
                                                                key={process.processId}
                                                            >
                                                                <input
                                                                    type="checkbox"
                                                                    checked={selectedProcessIds.includes(
                                                                        process.processId
                                                                    )}
                                                                    onChange={event =>
                                                                        handleProcessChange(
                                                                            process.processId,
                                                                            event.target.checked
                                                                        )
                                                                    }
                                                                />

                                                                <span>
                                                                    <strong>
                                                                        {process.processName}
                                                                    </strong>

                                                                    {process.description && (
                                                                        <small>
                                                                            {process.description}
                                                                        </small>
                                                                    )}
                                                                </span>
                                                            </label>
                                                        ))}
                                                    </div>
                                                </div>
                                            )
                                        })}
                                    </>
                                )}

                                {processSelectionError && (
                                    <div className="form-error">
                                        {processSelectionError}
                                    </div>
                                )}
                            </div>
                        </>
                    ) : (
                        <>
                            <label>Category code</label>
                            <input
                                name="categoryCode"
                                value={formData.categoryCode || ''}
                                onChange={onInputChange}
                                required
                                maxLength={30}
                                placeholder="e.g. RAW"
                            />

                            <label>Category name</label>
                            <input
                                name="categoryName"
                                value={formData.categoryName || ''}
                                onChange={onInputChange}
                                required
                                maxLength={100}
                                placeholder="Enter category name"
                            />

                            <label>Description</label>
                            <textarea
                                name="description"
                                value={formData.description || ''}
                                onChange={onInputChange}
                                placeholder="Enter category description"
                            />
                        </>
                    )}

                    {message && (
                        <div className="form-error">
                            {message}
                        </div>
                    )}

                    <div className="modal-actions">
                        <button
                            type="button"
                            className="secondary-button"
                            onClick={onClose}
                        >
                            Cancel
                        </button>

                        <button
                            type="submit"
                            className="primary-button"
                            disabled={
                                saving ||
                                (formType === 'warehouse' &&
                                    processesLoading)
                            }
                        >
                            {saving ? 'Saving...' : 'Save record'}
                        </button>
                    </div>
                </form>
            </div>
        </div>
    )
}

export default ManagementModal

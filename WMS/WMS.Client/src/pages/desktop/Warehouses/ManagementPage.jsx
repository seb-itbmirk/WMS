
import { hasPermission } from '../../../utils/accessControl'

function ManagementPage({
    title,
    subtitle,
    records,
    type,
    loading,
    currentUser,
    onAdd,
    onEdit,
    onDeactivate
}) {
    const isWarehouse = type === 'warehouse'

    const permissions = isWarehouse
        ? {
            create: hasPermission(currentUser, 'warehouses.create'),
            update: hasPermission(currentUser, 'warehouses.update'),
            deactivate: hasPermission(currentUser, 'warehouses.deactivate')
        }
        : {
            create: hasPermission(currentUser, 'items.manage'),
            update: hasPermission(currentUser, 'items.manage'),
            deactivate: hasPermission(currentUser, 'items.manage')
        }

    const canShowActions =
        permissions.update || permissions.deactivate

    const getWarehouseProcesses = record => {
        return (record.warehouseProcessAssignments || [])
            .map(assignment => assignment.process)
            .filter(Boolean)
            .sort((a, b) =>
                (a.processName || '').localeCompare(b.processName || '')
            )
    }

    return (
        <section className="management-page">
            <div className="management-page-heading">
                <div>
                    <span className="eyebrow">MASTER DATA</span>
                    <h1>{title}</h1>
                    <p>{subtitle}</p>
                </div>

                {permissions.create && (
                    <button
                        className="primary-button"
                        onClick={onAdd}
                    >
                        + Add {isWarehouse ? 'warehouse' : 'category'}
                    </button>
                )}
            </div>

            <div className="management-summary">
                <div>
                    <span>TOTAL RECORDS</span>
                    <strong>{loading ? '—' : records.length}</strong>
                </div>

                <div>
                    <span>ACTIVE RECORDS</span>
                    <strong>
                        {loading
                            ? '—'
                            : records.filter(r => r.isActive).length}
                    </strong>
                </div>
            </div>

            <div className="panel management-table-panel">
                {loading ? (
                    <div className="empty-content">
                        Loading records...
                    </div>
                ) : records.length === 0 ? (
                    <div className="empty-content">
                        <strong>No records found</strong>
                        <p>
                            {permissions.create
                                ? 'Click the Add button to create your first record.'
                                : 'There are currently no records available.'}
                        </p>
                    </div>
                ) : (
                    <div className="table-scroll">
                        <table className="management-table">
                            <thead>
                                <tr>
                                    <th>CODE</th>
                                    <th>NAME</th>

                                    {isWarehouse && <th>CITY</th>}

                                    {isWarehouse && (
                                        <th>ALLOWED PROCESSES</th>
                                    )}

                                    {!isWarehouse && (
                                        <th>DESCRIPTION</th>
                                    )}

                                    <th>STATUS</th>

                                    {canShowActions && <th>ACTIONS</th>}
                                </tr>
                            </thead>

                            <tbody>
                                {records.map(record => {
                                    const processes = isWarehouse
                                        ? getWarehouseProcesses(record)
                                        : []

                                    return (
                                        <tr
                                            key={
                                                isWarehouse
                                                    ? record.warehouseId
                                                    : record.categoryId
                                            }
                                        >
                                            <td>
                                                {isWarehouse
                                                    ? record.warehouseCode
                                                    : record.categoryCode}
                                            </td>

                                            <td>
                                                {isWarehouse
                                                    ? record.warehouseName
                                                    : record.categoryName}
                                            </td>

                                            <td>
                                                {isWarehouse
                                                    ? record.city || '—'
                                                    : record.description || '—'}
                                            </td>

                                            {isWarehouse && (
                                                <td>
                                                    {processes.length > 0 ? (
                                                        <div className="warehouse-process-list">
                                                            {processes.map(process => (
                                                                <span
                                                                    className="warehouse-process-badge"
                                                                    key={process.processId}
                                                                    title={
                                                                        process.description ||
                                                                        process.processName
                                                                    }
                                                                >
                                                                    {process.processName}
                                                                </span>
                                                            ))}
                                                        </div>
                                                    ) : (
                                                        <span className="warehouse-no-processes">
                                                            No processes assigned
                                                        </span>
                                                    )}
                                                </td>
                                            )}

                                            <td>
                                                <span
                                                    className={
                                                        record.isActive
                                                            ? 'status-active'
                                                            : 'status-inactive'
                                                    }
                                                >
                                                    {record.isActive
                                                        ? 'Active'
                                                        : 'Inactive'}
                                                </span>
                                            </td>

                                            {canShowActions && (
                                                <td>
                                                    <div className="table-actions">
                                                        {permissions.update && (
                                                            <button
                                                                className="edit-button"
                                                                onClick={() =>
                                                                    onEdit(record)
                                                                }
                                                            >
                                                                Edit
                                                            </button>
                                                        )}

                                                        {permissions.deactivate &&
                                                            record.isActive && (
                                                                <button
                                                                    className="deactivate-button"
                                                                    onClick={() =>
                                                                        onDeactivate(
                                                                            isWarehouse
                                                                                ? record.warehouseId
                                                                                : record.categoryId
                                                                        )
                                                                    }
                                                                >
                                                                    Deactivate
                                                                </button>
                                                            )}
                                                    </div>
                                                </td>
                                            )}
                                        </tr>
                                    )
                                })}
                            </tbody>
                        </table>
                    </div>
                )}
            </div>
        </section>
    )
}

export default ManagementPage

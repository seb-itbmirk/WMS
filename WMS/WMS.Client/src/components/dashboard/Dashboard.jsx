
import './dashboard.css'

function getUserRoles(currentUser) {
    const rawRoles =
        currentUser?.roles ??
        currentUser?.Roles ??
        currentUser?.role ??
        currentUser?.Role ??
        currentUser?.roleName ??
        currentUser?.RoleName ??
        []

    const roles = Array.isArray(rawRoles)
        ? rawRoles
        : [rawRoles]

    return roles.map(role => {
        const roleName = typeof role === 'string'
            ? role
            : (
                role?.roleName ??
                role?.RoleName ??
                role?.name ??
                role?.Name ??
                ''
            )

        return roleName.trim().toLowerCase()
    })
}

function getDashboardProfile(currentUser, warehouses = []) {
    const roles = getUserRoles(currentUser)

    const isSuperAdmin = roles.includes('super admin')

    const assignedWarehouse = isSuperAdmin
        ? null
        : warehouses[0] ?? null

    const dashboardTitle = isSuperAdmin
        ? 'CORE WMS'
        : assignedWarehouse?.warehouseName || 'Warehouse Operations'

    if (isSuperAdmin) {
        return {
            title: dashboardTitle,
            eyebrow: 'SYSTEM OVERVIEW',
            description: 'Monitor all warehouse facilities, inventory, and manufacturing operations across the entire system.',
            showProduction: true,
            showFacilities: true,
            warehouseName: null
        }
    }

    if (roles.includes('system admin')) {
        return {
            title: dashboardTitle,
            eyebrow: 'ADMINISTRATION OVERVIEW',
            description: 'Monitor organization facilities and warehouse operations.',
            showProduction: true,
            showFacilities: true,
            warehouseName: assignedWarehouse?.warehouseName ?? null
        }
    }

    if (roles.includes('warehouse manager')) {
        return {
            title: dashboardTitle,
            eyebrow: 'WAREHOUSE MANAGEMENT',
            description: 'Manage and monitor your assigned warehouse, including inventory and manufacturing operations.',
            showProduction: true,
            showFacilities: true,
            warehouseName: assignedWarehouse?.warehouseName ?? null
        }
    }

    if (roles.includes('warehouse supervisor')) {
        return {
            title: dashboardTitle,
            eyebrow: 'OPERATIONS OVERVIEW',
            description: 'Monitor daily warehouse operations and activities.',
            showProduction: true,
            showFacilities: true,
            warehouseName: assignedWarehouse?.warehouseName ?? null
        }
    }

    if (roles.includes('inventory controller')) {
        return {
            title: dashboardTitle,
            eyebrow: 'INVENTORY OVERVIEW',
            description: 'Manage and monitor inventory activities at your assigned warehouse.',
            showProduction: false,
            showFacilities: true,
            warehouseName: assignedWarehouse?.warehouseName ?? null
        }
    }

    if (roles.includes('quality inspector')) {
        return {
            title: dashboardTitle,
            eyebrow: 'QUALITY OVERVIEW',
            description: 'Monitor quality inspection activities at your assigned warehouse.',
            showProduction: false,
            showFacilities: true,
            warehouseName: assignedWarehouse?.warehouseName ?? null
        }
    }

    if (roles.includes('auditor')) {
        return {
            title: dashboardTitle,
            eyebrow: 'AUDIT OVERVIEW',
            description: 'Review warehouse information and operational records.',
            showProduction: true,
            showFacilities: true,
            warehouseName: assignedWarehouse?.warehouseName ?? null
        }
    }

    return {
        title: dashboardTitle,
        eyebrow: 'WAREHOUSE OPERATIONS',
        description: 'Monitor your assigned warehouse and available operational modules.',
        showProduction: true,
        showFacilities: true,
        warehouseName: assignedWarehouse?.warehouseName ?? null
    }
}

function formatNumber(value) {
    return Number(value ?? 0).toLocaleString()
}

function formatDate(value) {
    if (!value) return '—'

    const date = new Date(value)

    if (Number.isNaN(date.getTime())) return '—'

    return date.toLocaleDateString('en-PH', {
        year: 'numeric',
        month: 'short',
        day: 'numeric'
    })
}

function Dashboard({
    currentUser,
    warehouses = [],
    activeWarehouses,
    activeCategories,
    loading,
    apiError,
    productionDashboard,
    productionLoading,
    productionError,
    setPage,
    dashboardSummary = null,
    dashboardLoading = false,
    dashboardError = '',
    refreshDashboard
}) {
    const profile = getDashboardProfile(currentUser, warehouses)

    const productionStatuses = [
        {
            label: 'Draft',
            value: productionDashboard?.draftOrders ?? 0,
            className: 'status-draft'
        },
        {
            label: 'Released',
            value: productionDashboard?.releasedOrders ?? 0,
            className: 'status-released'
        },
        {
            label: 'In Progress',
            value: productionDashboard?.inProgressOrders ?? 0,
            className: 'status-progress'
        },
        {
            label: 'Completed',
            value: productionDashboard?.completedOrders ?? 0,
            className: 'status-completed'
        },
        {
            label: 'Cancelled',
            value: productionDashboard?.cancelledOrders ?? 0,
            className: 'status-cancelled'
        }
    ]

    const totalProductionOrders = productionStatuses.reduce(
        (total, status) => total + Number(status.value ?? 0),
        0
    )

    const highestStatusValue = Math.max(
        1,
        ...productionStatuses.map(status => Number(status.value ?? 0))
    )

    const inventory = dashboardSummary?.inventory ?? {}
    const alerts = dashboardSummary?.alerts ?? {}
    const utilization = dashboardSummary?.warehouseUtilization ?? {}
    const workload = dashboardSummary?.workload ?? {}
    const recentTransactions = dashboardSummary?.recentTransactions ?? []

    const today = new Date().toLocaleDateString('en-PH', {
        weekday: 'long',
        day: 'numeric',
        month: 'long',
        year: 'numeric'
    })

    return (
        <div className="dashboard-page">

            {/* DASHBOARD INTRO */}
            <section className="dashboard-welcome">
                <div>
                    <span className="eyebrow">
                        {profile.eyebrow}
                    </span>

                    <h1>
                        Welcome back, {currentUser?.fullName ||
                            currentUser?.FullName ||
                            currentUser?.username ||
                            'User'}
                    </h1>

                    <p>{profile.description}</p>

                    {profile.warehouseName && (
                        <div className="assigned-warehouse">
                            <span>▤</span>
                            <div>
                                <small>CURRENT FACILITY</small>
                                <strong>{profile.warehouseName}</strong>
                            </div>
                        </div>
                    )}
                </div>

                <div className="dashboard-date">
                    <span>TODAY</span>
                    <strong>{today}</strong>
                </div>
            </section>

            {/* KPI SUMMARY */}
            <section className="section-block">
                <div className="section-title">
                    <div>
                        <span className="eyebrow">AT A GLANCE</span>
                        <h2>Operational Summary</h2>
                    </div>
                </div>

                <div className="dashboard-kpi-grid">

                    {profile.showFacilities && (
                        <div
                            className="dashboard-kpi-card"
                            onClick={() => setPage('Warehouses')}
                        >
                            <div className="dashboard-kpi-icon blue">
                                ▤
                            </div>

                            <div>
                                <span>Active Warehouses</span>
                                <strong>
                                    {loading ? '—' : formatNumber(activeWarehouses)}
                                </strong>
                                <small>Accessible facilities</small>
                            </div>
                        </div>
                    )}

                    <div className="dashboard-kpi-card">
                        <div className="dashboard-kpi-icon green">
                            ◫
                        </div>

                        <div>
                            <span>Item Categories</span>
                            <strong>
                                {loading ? '—' : formatNumber(activeCategories)}
                            </strong>
                            <small>Active material groups</small>
                        </div>
                    </div>

                    <div className="dashboard-kpi-card">
                        <div className="dashboard-kpi-icon blue">
                            ▦
                        </div>

                        <div>
                            <span>Quantity on Hand</span>
                            <strong>
                                {dashboardLoading
                                    ? '—'
                                    : formatNumber(inventory.totalQuantityOnHand)}
                            </strong>
                            <small>
                                {dashboardLoading
                                    ? 'Loading inventory...'
                                    : `${formatNumber(inventory.stockedSkus)} stocked SKUs`}
                            </small>
                        </div>
                    </div>

                    {profile.showProduction && (
                        <div
                            className="dashboard-kpi-card"
                            onClick={() => setPage('Production Orders')}
                        >
                            <div className="dashboard-kpi-icon orange">
                                ⚙
                            </div>

                            <div>
                                <span>Production Orders</span>
                                <strong>
                                    {productionLoading
                                        ? '—'
                                        : productionError
                                            ? '!'
                                            : formatNumber(totalProductionOrders)}
                                </strong>
                                <small>Registered production orders</small>
                            </div>
                        </div>
                    )}

                    {profile.showProduction && (
                        <div className="dashboard-kpi-card">
                            <div className="dashboard-kpi-icon purple">
                                ✓
                            </div>

                            <div>
                                <span>Completed Orders</span>
                                <strong>
                                    {productionLoading
                                        ? '—'
                                        : formatNumber(
                                            productionDashboard?.completedOrders
                                        )}
                                </strong>
                                <small>Successfully completed</small>
                            </div>
                        </div>
                    )}
                </div>
            </section>

            {/* INVENTORY AND WAREHOUSE OVERVIEW */}
            <section className="section-block">
                <div className="section-title">
                    <div>
                        <span className="eyebrow">INVENTORY CONTROL</span>
                        <h2>Inventory and Warehouse Overview</h2>
                    </div>

                    <button
                        className="text-button"
                        onClick={() => refreshDashboard?.()}
                        disabled={dashboardLoading}
                    >
                        {dashboardLoading ? 'Refreshing...' : 'Refresh data ↻'}
                    </button>
                </div>

                {dashboardLoading ? (
                    <div className="dashboard-chart-panel">
                        Loading inventory dashboard...
                    </div>
                ) : dashboardError ? (
                    <div className="dashboard-chart-panel">
                        Unable to retrieve inventory dashboard data: {dashboardError}
                    </div>
                ) : !dashboardSummary ? (
                    <div className="dashboard-chart-panel">
                        Inventory dashboard data is not available.
                    </div>
                ) : (
                    <>
                        {/* INVENTORY METRICS */}
                        <div className="dashboard-kpi-grid">
                            <div className="dashboard-kpi-card">
                                <div className="dashboard-kpi-icon blue">
                                    ▦
                                </div>

                                <div>
                                    <span>Active Items</span>
                                    <strong>
                                        {formatNumber(inventory.activeItems)}
                                    </strong>
                                    <small>Active item master records</small>
                                </div>
                            </div>

                            <div className="dashboard-kpi-card">
                                <div className="dashboard-kpi-icon green">
                                    ✓
                                </div>

                                <div>
                                    <span>Available Quantity</span>
                                    <strong>
                                        {formatNumber(inventory.totalAvailableQuantity)}
                                    </strong>
                                    <small>On-hand less reserved quantity</small>
                                </div>
                            </div>

                            <div className="dashboard-kpi-card">
                                <div className="dashboard-kpi-icon orange">
                                    ◷
                                </div>

                                <div>
                                    <span>Reserved Quantity</span>
                                    <strong>
                                        {formatNumber(inventory.totalQuantityReserved)}
                                    </strong>
                                    <small>Quantity reserved for operations</small>
                                </div>
                            </div>

                            <div className="dashboard-kpi-card">
                                <div className="dashboard-kpi-icon purple">
                                    ▤
                                </div>

                                <div>
                                    <span>Bin Utilization</span>
                                    <strong>
                                        {Number(
                                            utilization.utilizationPercentage ?? 0
                                        ).toFixed(1)}%
                                    </strong>
                                    <small>
                                        {formatNumber(utilization.occupiedBins)}
                                        {' / '}
                                        {formatNumber(utilization.totalBins)}
                                        {' '}occupied bins
                                    </small>
                                </div>
                            </div>
                        </div>

                        {/* ALERTS AND WORKLOAD */}
                        <div className="dashboard-chart-grid">

                            <div className="dashboard-chart-panel">
                                <div className="dashboard-panel-heading">
                                    <div>
                                        <h3>Inventory Alerts</h3>
                                        <p>Items and lots requiring attention</p>
                                    </div>
                                </div>

                                <div className="production-bar-chart">
                                    <div className="production-bar-row">
                                        <div className="production-bar-label">
                                            <span>Low-stock items</span>
                                        </div>
                                        <strong>
                                            {formatNumber(alerts.lowStockItems)}
                                        </strong>
                                    </div>

                                    <div className="production-bar-row">
                                        <div className="production-bar-label">
                                            <span>Expired lots</span>
                                        </div>
                                        <strong>
                                            {formatNumber(alerts.expiredLots)}
                                        </strong>
                                    </div>

                                    <div className="production-bar-row">
                                        <div className="production-bar-label">
                                            <span>Expiring within 30 days</span>
                                        </div>
                                        <strong>
                                            {formatNumber(alerts.expiringLotsWithin30Days)}
                                        </strong>
                                    </div>
                                </div>

                                <button
                                    className="text-button"
                                    onClick={() => setPage('Inventory')}
                                >
                                    View inventory →
                                </button>
                            </div>

                            <div className="dashboard-chart-panel">
                                <div className="dashboard-panel-heading">
                                    <div>
                                        <h3>Operational Workload</h3>
                                        <p>Current pending warehouse activities</p>
                                    </div>
                                </div>

                                <div className="production-bar-chart">
                                    <div className="production-bar-row">
                                        <div className="production-bar-label">
                                            <span>Open goods receipts</span>
                                        </div>
                                        <strong>
                                            {formatNumber(workload.openReceipts)}
                                        </strong>
                                    </div>

                                    <div className="production-bar-row">
                                        <div className="production-bar-label">
                                            <span>Pending putaway tasks</span>
                                        </div>
                                        <strong>
                                            {formatNumber(workload.pendingPutawayTasks)}
                                        </strong>
                                    </div>

                                    <div className="production-bar-row">
                                        <div className="production-bar-label">
                                            <span>Pending replenishment</span>
                                        </div>
                                        <strong>
                                            {formatNumber(workload.pendingReplenishmentTasks)}
                                        </strong>
                                    </div>

                                    <div className="production-bar-row">
                                        <div className="production-bar-label">
                                            <span>Active production orders</span>
                                        </div>
                                        <strong>
                                            {formatNumber(workload.activeProductionOrders)}
                                        </strong>
                                    </div>
                                </div>
                            </div>
                        </div>
                             </>
                        )}
                    </section>

                        {/* RECENT INVENTORY TRANSACTIONS */}
                        <div className="dashboard-chart-panel dashboard-transactions-panel">
                            <div className="dashboard-panel-heading">
                                <div>
                                    <h3>Recent Inventory Transactions</h3>
                                    <p>Latest recorded inventory activities</p>
                                </div>

                                <button
                                    className="text-button"
                                    onClick={() => setPage('Inventory Transactions')}
                                >
                                    View transactions →
                                </button>
                            </div>

                            {recentTransactions.length === 0 ? (
                                <div className="empty-content">
                                    No recent inventory transactions found.
                                </div>
                            ) : (
                                <div className="dashboard-table-wrapper">
                                    <table className="dashboard-transactions-table">
                                        <thead>
                                            <tr>
                                                <th>Transaction Number</th>
                                                <th>Type</th>
                                                <th>Status</th>
                                                <th className="text-right">Quantity</th>
                                                <th>Date</th>
                                            </tr>
                                        </thead>

                                        <tbody>
                                            {recentTransactions.slice(0, 5).map(transaction => (
                                                <tr key={transaction.transactionId}>
                                                    <td>
                                                        <strong className="transaction-number">
                                                            {transaction.transactionNumber || '—'}
                                                        </strong>
                                                    </td>

                                                    <td>
                                                        {transaction.transactionType || '—'}
                                                    </td>

                                                    <td>
                                                        <span className={`transaction-status ${
                                                            String(transaction.status || 'unknown')
                                                                .toLowerCase()
                                                                .replace(/\s+/g, '-')
                                                        }`}>
                                                            {transaction.status || 'Unknown'}
                                                        </span>
                                                    </td>

                                                    <td className="text-right">
                                                        <strong>
                                                            {formatNumber(transaction.totalQuantity)}
                                                        </strong>
                                                    </td>

                                                    <td>
                                                        {formatDate(transaction.transactionDate)}
                                                    </td>
                                                </tr>
                                            ))}
                                        </tbody>
                                    </table>
                                </div>
                            )}
                        </div>


            {/* PRODUCTION ANALYTICS */}
            {profile.showProduction && (
                <section className="section-block">
                    <div className="section-title">
                        <div>
                            <span className="eyebrow">PERFORMANCE ANALYTICS</span>
                            <h2>Production Analytics</h2>
                        </div>

                        <button
                            className="text-button"
                            onClick={() => setPage('Production Orders')}
                        >
                            View production orders →
                        </button>
                    </div>

                    {productionLoading ? (
                        <div className="dashboard-chart-panel">
                            Loading production analytics...
                        </div>
                    ) : productionError ? (
                        <div className="dashboard-chart-panel">
                            Unable to retrieve production statistics.
                        </div>
                    ) : (
                        <div className="dashboard-chart-grid">

                            {/* PRODUCTION BAR CHART */}
                            <div className="dashboard-chart-panel">
                                <div className="dashboard-panel-heading">
                                    <div>
                                        <h3>Orders by Status</h3>
                                        <p>Production order distribution</p>
                                    </div>

                                    <span className="chart-total">
                                        {formatNumber(totalProductionOrders)} Total
                                    </span>
                                </div>

                                <div className="production-bar-chart">
                                    {productionStatuses.map(status => {
                                        const percentage =
                                            (Number(status.value) / highestStatusValue) * 100

                                        return (
                                            <div
                                                className="production-bar-row"
                                                key={status.label}
                                            >
                                                <div className="production-bar-label">
                                                    <span className={`status-dot ${status.className}`} />
                                                    <span>{status.label}</span>
                                                </div>

                                                <div className="production-bar-track">
                                                    <div
                                                        className={`production-bar-fill ${status.className}`}
                                                        style={{
                                                            width: `${percentage}%`
                                                        }}
                                                    />
                                                </div>

                                                <strong>
                                                    {formatNumber(status.value)}
                                                </strong>
                                            </div>
                                        )
                                    })}
                                </div>
                            </div>

                            {/* PRODUCTION DISTRIBUTION */}
                            <div className="dashboard-chart-panel">
                                <div className="dashboard-panel-heading">
                                    <div>
                                        <h3>Production Distribution</h3>
                                        <p>Share of orders by status</p>
                                    </div>
                                </div>

                                <div className="production-distribution">
                                    <div className="production-distribution-bars">
                                        {productionStatuses.map(status => (
                                            <div
                                                className="distribution-item"
                                                key={status.label}
                                            >
                                                <div className="distribution-label">
                                                    <span>
                                                        <i className={`status-dot ${status.className}`} />
                                                        {status.label}
                                                    </span>

                                                    <strong>
                                                        {totalProductionOrders > 0
                                                            ? `${(
                                                                status.value /
                                                                totalProductionOrders *
                                                                100
                                                            ).toFixed(1)}%`
                                                            : '0%'}
                                                    </strong>
                                                </div>

                                                <div className="distribution-track">
                                                    <div
                                                        className={`distribution-fill ${status.className}`}
                                                        style={{
                                                            width: totalProductionOrders > 0
                                                                ? `${status.value /
                                                                    totalProductionOrders *
                                                                    100}%`
                                                                : '0%'
                                                        }}
                                                    />
                                                </div>
                                            </div>
                                        ))}
                                    </div>

                                    <div className="production-total">
                                        <strong>
                                            {formatNumber(totalProductionOrders)}
                                        </strong>
                                        <span>Total Orders</span>
                                    </div>
                                </div>
                            </div>
                        </div>
                    )}
                </section>
            )}

            {/* PRODUCTION STATUS OVERVIEW */}
            {profile.showProduction && (
                <section className="section-block">
                    <div className="section-title">
                        <div>
                            <span className="eyebrow">ORDER MONITORING</span>
                            <h2>Production Status Overview</h2>
                        </div>

                        <button
                            className="text-button"
                            onClick={() => setPage('Production Orders')}
                        >
                            Manage orders →
                        </button>
                    </div>

                    {productionLoading ? (
                        <div className="dashboard-status-grid">
                            Loading production status...
                        </div>
                    ) : productionError ? (
                        <div className="dashboard-status-grid">
                            Unable to retrieve production status.
                        </div>
                    ) : (
                        <div className="dashboard-status-grid">
                            {productionStatuses.map(status => (
                                <div
                                    className="dashboard-status-card"
                                    key={status.label}
                                >
                                    <div>
                                        <span className={`status-dot ${status.className}`} />
                                        <span>{status.label}</span>
                                    </div>

                                    <strong>
                                        {formatNumber(status.value)}
                                    </strong>

                                    <small>
                                        {totalProductionOrders > 0
                                            ? `${(
                                                status.value /
                                                totalProductionOrders *
                                                100
                                            ).toFixed(1)}% of orders`
                                            : '0% of orders'}
                                    </small>
                                </div>
                            ))}
                        </div>
                    )}
                </section>
            )}

            {/* WAREHOUSE DIRECTORY */}
            {profile.showFacilities && (
                <section className="section-block">
                    <div className="section-title">
                        <div>
                            <span className="eyebrow">FACILITY MANAGEMENT</span>
                            <h2>Warehouse Overview</h2>
                        </div>

                        <button
                            className="text-button"
                            onClick={() => setPage('Warehouses')}
                        >
                            View warehouses →
                        </button>
                    </div>

                    {loading ? (
                        <div className="dashboard-chart-panel">
                            Loading warehouse information...
                        </div>
                    ) : apiError ? (
                        <div className="dashboard-chart-panel">
                            Unable to retrieve warehouse information.
                        </div>
                    ) : warehouses.length === 0 ? (
                        <div className="dashboard-chart-panel">
                            No accessible warehouses found.
                        </div>
                    ) : (
                        <div className="dashboard-warehouse-grid">
                            {warehouses.slice(0, 4).map(warehouse => (
                                <div
                                    className="dashboard-warehouse-card"
                                    key={warehouse.warehouseId}
                                >
                                    <div className="dashboard-kpi-icon blue">
                                        ▤
                                    </div>

                                    <div>
                                        <strong>
                                            {warehouse.warehouseName}
                                        </strong>
                                        <span>
                                            {warehouse.warehouseCode}
                                        </span>
                                        <small>
                                            {warehouse.city || 'Location not specified'}
                                        </small>
                                    </div>

                                    <span className={
                                        warehouse.isActive
                                            ? 'status-active'
                                            : 'status-inactive'
                                    }>
                                        {warehouse.isActive ? 'Active' : 'Inactive'}
                                    </span>
                                </div>
                            ))}
                        </div>
                    )}
                </section>
            )}
        </div>
    )
}

export default Dashboard

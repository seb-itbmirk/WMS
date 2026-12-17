
import navigation from '../layout/navigation'
import { canAccessPage } from '../../utils/accessControl'
import './mobile.css'

function MobileDashboard({
    currentUser,
    warehouses = [],
    setPage,
    onLogout
}) {
    const visibleGroups = navigation
        .filter(group => group.heading !== 'DASHBOARD')
        .map(group => ({
            ...group,
            links: group.links.filter(link => {
                const pageName =
                    link.name === 'Dispatch' ? 'Dispatches' : link.name

                return canAccessPage(pageName, currentUser)
            })
        }))
        .filter(group => group.links.length > 0)

    const assignedWarehouseNames = warehouses
        .map(warehouse => warehouse.warehouseName)
        .filter(Boolean)

    const warehouseName =
        assignedWarehouseNames.length === 1
            ? assignedWarehouseNames[0]
            : assignedWarehouseNames.length > 1
                ? `${assignedWarehouseNames.length} Assigned Warehouses`
                : 'No warehouse assigned'

    const firstName =
        currentUser?.fullName?.split(' ')[0] ||
        currentUser?.username ||
        'Employee'

    const shortcuts = [
        { name: 'Goods Receipts', icon: '📦' },
        { name: 'Putaway Tasks', icon: '⇅' },
        { name: 'Quality Inspections', icon: '✓' },
        { name: 'Stock Counts', icon: '☰' },
        { name: 'Picking', icon: '⇧' },
        { name: 'Packing', icon: '▣' }
    ].filter(item => canAccessPage(item.name, currentUser))

    return (
        <div className="mobile-dashboard">
            <header className="mobile-dashboard-header">
                <div>
                    <span className="mobile-eyebrow">
                        CORE WMS
                    </span>

                    <h1>Hello, {firstName}!</h1>

                    <p>Welcome to your warehouse workspace.</p>
                </div>

                <button
                    type="button"
                    className="mobile-logout-button"
                    onClick={onLogout}
                >
                    Sign out
                </button>
            </header>

            <section className="mobile-warehouse-card">
                <div className="mobile-warehouse-icon">
                    ▤
                </div>

                <div>
                    <span>CURRENT WAREHOUSE</span>
                    <strong>{warehouseName}</strong>
                </div>
            </section>

            {shortcuts.length > 0 && (
                <section className="mobile-section">
                    <div className="mobile-section-heading">
                        <div>
                            <span className="mobile-eyebrow">
                                QUICK ACCESS
                            </span>
                            <h2>Frequently used</h2>
                        </div>
                    </div>

                    <div className="mobile-shortcut-grid">
                        {shortcuts.map(item => (
                            <button
                                type="button"
                                key={item.name}
                                className="mobile-shortcut-card"
                                onClick={() => setPage(item.name)}
                            >
                                <span className="mobile-shortcut-icon">
                                    {item.icon}
                                </span>

                                <strong>{item.name}</strong>
                                <span>Open module →</span>
                            </button>
                        ))}
                    </div>
                </section>
            )}

            <section className="mobile-section">
                <div className="mobile-section-heading">
                    <div>
                        <span className="mobile-eyebrow">
                            YOUR ACCESS
                        </span>
                        <h2>Available modules</h2>
                    </div>
                </div>

                {visibleGroups.length === 0 ? (
                    <div className="mobile-empty-state">
                        No modules are currently assigned to your account.
                    </div>
                ) : (
                    <div className="mobile-operation-groups">
                        {visibleGroups.map(group => (
                            <div
                                className="mobile-operation-group"
                                key={group.heading}
                            >
                                <h3>{group.heading}</h3>

                                <div className="mobile-operation-list">
                                    {group.links.map(link => {
                                        const pageName =
                                            link.name === 'Dispatch'
                                                ? 'Dispatches'
                                                : link.name

                                        return (
                                            <button
                                                type="button"
                                                key={link.name}
                                                onClick={() => setPage(pageName)}
                                            >
                                                <span>{link.icon}</span>
                                                <strong>{link.name}</strong>
                                                <span className="mobile-operation-arrow">
                                                    →
                                                </span>
                                            </button>
                                        )
                                    })}
                                </div>
                            </div>
                        ))}
                    </div>
                )}
            </section>

            <footer className="mobile-dashboard-footer">
                <span>CORE WMS</span>
                <span>Warehouse Management System</span>
            </footer>
        </div>
    )
}

export default MobileDashboard

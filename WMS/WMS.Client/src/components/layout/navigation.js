
const navigation = [
    {
        heading: 'DASHBOARD',
        links: [
            { name: 'Dashboard', icon: '◈' }
        ]
    },
    {
        heading: 'MASTER DATA',
        links: [
            { name: 'Warehouses', icon: '▤' },
            { name: 'Storage Locations', icon: '▦' },
            { name: 'Items & Materials', icon: '□' },
            { name: 'Item Categories', icon: '⌘' },
            { name: 'Units of Measure', icon: '⚖' },
            { name: 'Customers', icon: '👥' },
            { name: 'Supplier Management', icon: '▣' },
            { name: 'Quality Parameters', icon: '✓' }
        ]
    },
    {
        heading: 'INBOUND',
        links: [
            { name: 'Purchase Orders', icon: '№' },
            { name: 'Goods Receipts', icon: '📦' },
            { name: 'Quality Inspections', icon: '☑' },
            { name: 'Putaway Tasks', icon: '⇅' }
        ]
    },
    {
        heading: 'PRODUCTION',
        links: [
            { name: 'Bill of Materials', icon: '◫' },
            { name: 'Production Orders', icon: '⚙' },
            { name: 'Production Reports', icon: '▤' }
        ]
    },
    {
        heading: 'TRANSFERS',
        links: [
            { name: 'Stock Transfers', icon: '⇄' }
        ]
    },
    {
        heading: 'OUTBOUND',
        links: [
            { name: 'Sales Orders', icon: '🛒' },
            { name: 'Order Allocation', icon: '▦' },
            { name: 'Picking', icon: '⇧' },
            { name: 'Packing', icon: '📦' },
            { name: 'Dispatch', icon: '🚚' },
            { name: 'Delivery Tracking', icon: '📍' }
        ]
    },
    {
        heading: 'INVENTORY',
        links: [
            { name: 'Stock Overview', icon: '▧' },
            { name: 'Stock Adjustments', icon: '🔧' },
            { name: 'Stock Counts', icon: '☰' },
            { name: 'Replenishment', icon: '↻' }
        ]
    },
    {
        heading: 'REPORTS',
        links: [
            { name: 'Reports & Analytics', icon: '▥' }
        ]
    },
    {
        heading: 'ADMINISTRATION',
        links: [
            { name: 'User Management', icon: '♙' },
            { name: 'User List', icon: '☷' }
        ]
    }
]

export default navigation

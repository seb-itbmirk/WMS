
const pageProcessAccess = {
    'Goods Receipts': ['RECEIVING'],
    'Putaway Tasks': ['PUTAWAY'],
    'Quality Inspections': ['QUALITY'],
    'Production Orders': ['PRODUCTION'],
    'Production Reports': ['PRODUCTION'],
    'Bill of Materials': ['PRODUCTION'],
    'Stock Transfers': ['TRANSFER'],
    'Picking': ['PICKING'],
    'Packing': ['PACKING'],
    'Dispatches': ['DISPATCH'],
    'Delivery Tracking': ['DISPATCH'],
    'Stock Counts': ['INVENTORY'],
    'Stock Adjustments': ['INVENTORY'],
    'Stock Overview': ['INVENTORY'],
    'Replenishment': ['REPLENISHMENT']
}

export function getEnabledWarehouseProcessCodes(warehouses) {
    const processCodes = new Set()

    for (const warehouse of warehouses || []) {
        if (!warehouse.isActive) continue

        for (const assignment of warehouse.warehouseProcessAssignments || []) {
            const process = assignment.process

            if (process?.processCode) {
                processCodes.add(
                    process.processCode.trim().toUpperCase()
                )
            }
        }
    }

    return processCodes
}

export function canAccessWarehouseProcess(page, processCodes) {
    const requiredProcesses = pageProcessAccess[page]

    // Pages without a warehouse process requirement remain unaffected.
    if (!requiredProcesses) return true

    return requiredProcesses.some(code => processCodes.has(code))
}

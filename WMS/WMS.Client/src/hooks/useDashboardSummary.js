
import { useCallback, useEffect, useState } from 'react'
import api from '../services/api'

function useDashboardSummary(warehouseId = null) {
    const [dashboardSummary, setDashboardSummary] = useState(null)
    const [dashboardLoading, setDashboardLoading] = useState(true)
    const [dashboardError, setDashboardError] = useState('')

    const loadDashboardSummary = useCallback(async () => {
        setDashboardLoading(true)
        setDashboardError('')

        try {
            const params = warehouseId
                ? { warehouseId }
                : {}

            const response = await api.get('/dashboard/summary', {
                params
            })

            setDashboardSummary(response.data)
        } catch (error) {
            console.error('Error loading dashboard summary:', error)

            setDashboardError(
                error.response?.data?.message ||
                error.message ||
                'Failed to load dashboard summary.'
            )

            setDashboardSummary(null)
        } finally {
            setDashboardLoading(false)
        }
    }, [warehouseId])

    useEffect(() => {
        loadDashboardSummary()
    }, [loadDashboardSummary])

    return {
        dashboardSummary,
        dashboardLoading,
        dashboardError,
        loadDashboardSummary
    }
}

export default useDashboardSummary

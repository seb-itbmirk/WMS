
import { useCallback, useEffect, useState } from 'react'
import api from '../services/api'

function useInventoryAlerts() {
    const [expiryAlerts, setExpiryAlerts] = useState([])
    const [lowStockAlerts, setLowStockAlerts] = useState([])

    const [expirySummary, setExpirySummary] = useState({
        totalExpired: 0,
        totalExpiringSoon: 0
    })

    const [lowStockSummary, setLowStockSummary] = useState({
        totalItems: 0
    })

    const [loading, setLoading] = useState(true)
    const [error, setError] = useState('')

    const refreshAlerts = useCallback(async () => {
        setLoading(true)
        setError('')

        try {
            const [expiryResponse, lowStockResponse] =
                await Promise.all([
                    api.get('/inventory-alerts/expiry', {
                        params: { daysAhead: 30 }
                    }),
                    api.get('/inventory-alerts/low-stock')
                ])

            setExpiryAlerts(expiryResponse.data.alerts ?? [])
            setLowStockAlerts(lowStockResponse.data.alerts ?? [])

            setExpirySummary({
                totalExpired:
                    expiryResponse.data.totalExpired ?? 0,
                totalExpiringSoon:
                    expiryResponse.data.totalExpiringSoon ?? 0
            })

            setLowStockSummary({
                totalItems:
                    lowStockResponse.data.totalItems ?? 0
            })
        } catch (err) {
            console.error('Failed to load inventory alerts:', err)

            setError(
                err.response?.data?.message ||
                err.message ||
                'Failed to load inventory alerts.'
            )
        } finally {
            setLoading(false)
        }
    }, [])

    useEffect(() => {
        refreshAlerts()
    }, [refreshAlerts])

    return {
        expiryAlerts,
        lowStockAlerts,
        expirySummary,
        lowStockSummary,
        loading,
        error,
        refreshAlerts
    }
}

export default useInventoryAlerts


import { useState } from 'react'
import Sidebar from './Sidebar'
import TopHeader from './TopHeader'

function MainLayout({
    page,
    setPage,
    apiError,
    loading,
    currentUser,
    warehouses,
    onLogout,
    children
}) {
    const [isSidebarOpen, setIsSidebarOpen] = useState(false)

    const handlePageChange = (nextPage) => {
        setPage(nextPage)
        setIsSidebarOpen(false)
    }

    return (
        <div className={`layout ${isSidebarOpen ? 'mobile-sidebar-open' : ''}`}>
            <div
                className={`sidebar-backdrop ${isSidebarOpen ? 'visible' : ''}`}
                onClick={() => setIsSidebarOpen(false)}
                aria-hidden="true"
            />

            <div className="sidebar-hover-zone">
                <Sidebar
                    page={page}
                    setPage={handlePageChange}
                    apiError={apiError}
                    loading={loading}
                    currentUser={currentUser}
                    warehouses={warehouses}
                />
            </div>

            <main className="main-area">
                <TopHeader
                    page={page}
                    currentUser={currentUser}
                    onLogout={onLogout}
                    onMenuClick={() => setIsSidebarOpen(prev => !prev)}
                />

                <div className="page-content">
                    {apiError && (
                        <div className="error-banner">
                            Unable to retrieve data.
                            Check your backend API connection.
                        </div>
                    )}

                    {children}
                </div>
            </main>
        </div>
    )
}

export default MainLayout

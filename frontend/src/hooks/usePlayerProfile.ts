import { useCallback, useEffect, useRef, useState } from "react"
import { useLocation, useNavigate } from "react-router-dom"
import { ApiError, fetchAnalytics } from "../services/api"
import type { AnalyticsResponse } from "../types/analytics"

const STATIC_PATHS = new Set([
    "/faqs",
    "/privacy",
    "/update-npsso"
])

export function usePlayerProfile() {
    const navigate = useNavigate()
    const { pathname } = useLocation()

    const [isSearching, setIsSearching] = useState(false)
    const [searchError, setSearchError] = useState("")
    const [analytics, setAnalytics] = useState<AnalyticsResponse | null>(null)
    const [activeTab, setActiveTab] = useState("")

    const searchedUsername = useRef<string | null>(null)

    const isStaticPage = STATIC_PATHS.has(pathname.toLowerCase())
    const routeUsername = isStaticPage
        ? null
        : pathname.match(/^\/([^/]+)\/?$/)?.[1] ?? null
    const isResultsPage = Boolean(routeUsername)

    const handleUsernameInput = () => setSearchError("")

    const handleSubmitSearch = (username: string) => {
        if (!username) return

        setSearchError("")
        setAnalytics(null)
        setActiveTab("")
        navigate(`/${encodeURIComponent(username)}`)
    }

    const handleSearch = useCallback(async (searchUsername: string) => {
        if (!searchUsername) return

        setSearchError("")
        setAnalytics(null)
        setIsSearching(true)

        try {
            const data = await fetchAnalytics(searchUsername)

            setAnalytics(data)
            setActiveTab("map")
        } catch (error) {
            setSearchError(
                error instanceof ApiError
                    ? error.message
                    : "Unable to connect to the server"
            )
        } finally {
            setIsSearching(false)
        }
    }, [])

    // Fetch analytics when entering a player profile.
    useEffect(() => {
        if (!routeUsername) return

        if (searchedUsername.current === routeUsername) return

        searchedUsername.current = routeUsername
        void handleSearch(routeUsername)
    }, [routeUsername, handleSearch])

    // Replace the requested username with the canonical PSN username.
    // Updating the ref prevents the canonical route from triggering another request.
    useEffect(() => {
        if (
            routeUsername &&
            analytics?.username &&
            routeUsername !== analytics.username
        ) {
            searchedUsername.current = analytics.username

            navigate(`/${encodeURIComponent(analytics.username)}`, {
                replace: true
            })
        }
    }, [analytics, routeUsername, navigate])

    // Return Home after a failed profile lookup.
    useEffect(() => {
        if (searchError && isResultsPage) {
            searchedUsername.current = null
            navigate("/", { replace: true })
        }
    }, [searchError, isResultsPage, navigate])

    // Reset route tracking when returning Home so revisiting the same profile
    // performs a fresh lookup.
    useEffect(() => {
        if (pathname === "/") {
            searchedUsername.current = null
        }
    }, [pathname])

    const handleTabChange = (tab: string) => {
        if (!tab || !analytics?.username) return

        setActiveTab(tab)

        const target = `/${encodeURIComponent(analytics.username)}`

        if (pathname !== target) {
            navigate(target)
        }

        window.scrollTo(0, 0)
    }

    return {
        pathname,
        isStaticPage,
        analytics,
        isSearching,
        searchError,
        activeTab,
        handleUsernameInput,
        handleSubmitSearch,
        handleTabChange
    }
}

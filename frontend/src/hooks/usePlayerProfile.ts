import { useCallback, useEffect, useRef, useState } from "react"
import { useLocation, useNavigate } from "react-router-dom"
import { ApiError, fetchAnalytics, fetchEraSummaryJob } from "../services/api"
import type { AnalyticsResponse, EraSummaryJobResponse } from "../types/analytics"

const STATIC_PATHS = new Set([
    "/faqs",
    "/privacy",
    "/update-npsso"
])

const PROFILE_TABS = new Set([
    "map",
    "hall-of-fame",
    "tier-list"
])

const SUMMARY_UNAVAILABLE_MESSAGE = "A summary couldn't be generated for this era."

function getEraKey(start: string): string {
    return start.slice(0, 7)
}

function prepareAnalyticsForSummaryGeneration(
    analytics: AnalyticsResponse
): AnalyticsResponse {
    if (!analytics.map?.summaryJobId) return analytics

    return {
        ...analytics,
        map: {
            ...analytics.map,
            eras: analytics.map.eras.map((era) => ({
                ...era,
                label: "",
                summary: "",
                components: era.components.map((component) =>
                    component.type === "summary"
                        ? {
                            ...component,
                            title: "",
                            summary: "",
                            isGenerating: true,
                        }
                        : component
                ),
            })),
        },
    }
}

function applyEraSummaryJob(
    analytics: AnalyticsResponse,
    job: EraSummaryJobResponse
): AnalyticsResponse {
    if (!analytics.map) return analytics

    const updatesByStart = new Map(
        (job.results ?? []).map((result) => [getEraKey(result.start), result])
    )

    return {
        ...analytics,
        map: {
            ...analytics.map,
            summaryJobId: undefined,
            eras: analytics.map.eras.map((era) => {
                const update = updatesByStart.get(getEraKey(era.start))
                const summary = update?.summary ?? SUMMARY_UNAVAILABLE_MESSAGE

                return {
                    ...era,
                    label: update?.label ?? era.label,
                    summary,
                    components: era.components.map((component) =>
                        component.type === "summary"
                            ? {
                                ...component,
                                title: update?.label ?? "Summary unavailable",
                                summary,
                                isGenerating: false,
                            }
                            : component
                    ),
                }
            }),
        },
    }
}

export function usePlayerProfile() {
    const navigate = useNavigate()
    const { pathname } = useLocation()

    const [isSearching, setIsSearching] = useState(false)
    const [searchError, setSearchError] = useState("")
    const [analytics, setAnalytics] = useState<AnalyticsResponse | null>(null)
    const [analyticsLoadId, setAnalyticsLoadId] = useState(0)

    const searchedUsername = useRef<string | null>(null)
    const searchRequestId = useRef(0)

    const normalizedPathname = pathname.toLowerCase().replace(/\/+$/, "") || "/"
    const isStaticPage = STATIC_PATHS.has(normalizedPathname)

    // The URL determines which profile and feature are currently active.
    const profileMatch = isStaticPage
        ? null
        : pathname.match(
            /^\/([^/]+)(?:\/(map|hall-of-fame|tier-list))?\/?$/i
        )

    const routeUsername = profileMatch?.[1] ?? null
    const activeTab = profileMatch?.[2]?.toLowerCase() ?? (
        routeUsername ? "map" : ""
    )
    const isResultsPage = Boolean(routeUsername)

    const handleUsernameInput = () => setSearchError("")

    const handleClearProfile = useCallback(() => {
        searchRequestId.current++
        setAnalytics(null)
        setIsSearching(false)
        searchedUsername.current = null
    }, [])

    const handleSubmitSearch = (username: string) => {
        if (!username) return

        setSearchError("")
        setAnalytics(null)
        searchedUsername.current = null
        searchRequestId.current++
        navigate(`/${encodeURIComponent(username)}`)
    }

    const handleSearch = useCallback(async (searchUsername: string) => {
        if (!searchUsername) return

        const requestId = ++searchRequestId.current

        setSearchError("")
        setAnalytics(null)
        setIsSearching(true)

        try {
            const data = await fetchAnalytics(searchUsername)

            // Ignore a response from an older profile request.
            if (requestId !== searchRequestId.current) return

            const preparedData = prepareAnalyticsForSummaryGeneration(data)
            setAnalytics(preparedData)
            setAnalyticsLoadId((current) => current + 1)
        } catch (error) {
            if (requestId !== searchRequestId.current) return

            setSearchError(
                error instanceof ApiError
                    ? error.message
                    : "Unable to connect to the server"
            )
        } finally {
            if (requestId === searchRequestId.current)
                setIsSearching(false)
        }
    }, [])

    // Fetch analytics when entering a player feature page.
    useEffect(() => {
        if (!routeUsername) {
            searchRequestId.current++
            return
        }

        if (searchedUsername.current === routeUsername) return

        searchedUsername.current = routeUsername
        void handleSearch(routeUsername)
    }, [routeUsername, handleSearch])

    // Fetch generated era text independently of the initial analytics request.
    // Development responses omit summaryJobId, so they never start a poll.
    useEffect(() => {
        const jobId = analytics?.map?.summaryJobId
        if (!jobId) return

        let cancelled = false
        let timeoutId: number | undefined
        let failedRequests = 0

        const schedulePoll = (delay: number) => {
            timeoutId = window.setTimeout(() => {
                void poll()
            }, delay)
        }

        const finishWithResults = (job: EraSummaryJobResponse) => {
            setAnalytics((current) => {
                if (current?.map?.summaryJobId !== jobId) return current
                return applyEraSummaryJob(current, job)
            })
        }

        const poll = async () => {
            try {
                const job = await fetchEraSummaryJob(jobId)
                if (cancelled) return

                failedRequests = 0

                if (job.status === "pending" || job.status === "processing") {
                    schedulePoll(1000)
                    return
                }

                if (job.status === "completed" || job.status === "failed") {
                    finishWithResults(job)
                }
            } catch (error) {
                if (cancelled) return

                // A missing/expired job cannot recover. Retry transient network
                // and server errors briefly before showing an unavailable message.
                if (error instanceof ApiError && error.status === 404) {
                    finishWithResults({ status: "failed", results: null })
                    return
                }

                failedRequests++
                if (failedRequests <= 5) {
                    schedulePoll(Math.min(1000 * 2 ** failedRequests, 10000))
                } else {
                    finishWithResults({ status: "failed", results: null })
                }
            }
        }

        void poll()

        return () => {
            cancelled = true
            if (timeoutId !== undefined)
                window.clearTimeout(timeoutId)
        }
    }, [analytics?.map?.summaryJobId])

    // Replace the requested username with the canonical PSN username,
    // preserving whichever feature page was requested.
    useEffect(() => {
        if (
            routeUsername &&
            analytics?.username &&
            routeUsername !== analytics.username
        ) {
            searchedUsername.current = analytics.username

            navigate(
                `/${encodeURIComponent(analytics.username)}/${activeTab}`,
                { replace: true }
            )
        }
    }, [analytics, routeUsername, activeTab, navigate])

    // Return Home after a failed profile lookup.
    useEffect(() => {
        if (searchError && isResultsPage) {
            searchedUsername.current = null
            navigate("/", { replace: true })
        }
    }, [searchError, isResultsPage, navigate])

    // Browser back/forward navigation can reach Home without going through
    // the logo link. Clear the profile in the popstate event handler rather
    // than synchronously in an effect; informational pages retain analytics.
    useEffect(() => {
        const handlePopState = () => {
            const nextPathname =
                window.location.pathname.toLowerCase().replace(/\/+$/, "") || "/"

            if (nextPathname === "/") {
                handleClearProfile()
            }
        }

        window.addEventListener("popstate", handlePopState)
        return () => window.removeEventListener("popstate", handlePopState)
    }, [handleClearProfile])

    const handleTabChange = (tab: string) => {
        const selectedTab = tab.toLowerCase()

        if (
            !PROFILE_TABS.has(selectedTab) ||
            !analytics?.username
        ) {
            return
        }

        const target = `/${encodeURIComponent(analytics.username)}/${selectedTab}`

        if (pathname !== target) {
            navigate(target)
        }

        window.scrollTo(0, 0)
    }

    return {
        pathname,
        isStaticPage,
        isResultsPage,
        analytics: isResultsPage || isStaticPage ? analytics : null,
        analyticsLoadId,
        isSearching,
        searchError,
        activeTab,
        handleUsernameInput,
        handleClearProfile,
        handleSubmitSearch,
        handleTabChange
    }
}
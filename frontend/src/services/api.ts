import type { AnalyticsResponse, EraSummaryJobResponse } from "../types/analytics"

const API_BASE_URL = (
    import.meta.env.VITE_API_BASE_URL || "http://localhost:5199/api"
).replace(/\/+$/, "")

export class ApiError extends Error {
    public readonly status: number

    constructor(message: string, status: number) {
        super(message)
        this.name = "ApiError"
        this.status = status
    }
}

async function createApiError(
    response: Response,
    fallbackMessage: string
): Promise<ApiError> {
    let message = fallbackMessage

    try {
        const data: unknown = await response.json()

        if (
            typeof data === "object" &&
            data !== null &&
            "message" in data &&
            typeof data.message === "string" &&
            data.message.trim()
        ) {
            message = data.message
        }
    } catch {
        // Keep the fallback message when the response has no JSON body.
    }

    return new ApiError(message, response.status)
}

export async function fetchAnalytics(username: string): Promise<AnalyticsResponse> {
    const response = await fetch(
        `${API_BASE_URL}/${encodeURIComponent(username)}/analytics`
    )

    if (!response.ok) {
        const fallbackMessage = response.status === 500
            ? "The server encountered an unknown error"
            : `Request failed (${response.status})`

        throw await createApiError(response, fallbackMessage)
    }

    return await response.json() as AnalyticsResponse
}

export async function fetchEraSummaryJob(jobId: string): Promise<EraSummaryJobResponse> {
    const response = await fetch(
        `${API_BASE_URL}/summary-jobs/${encodeURIComponent(jobId)}`
    )

    if (!response.ok) {
        const fallbackMessage = response.status === 404
            ? "The summary-generation job could not be found."
            : `Summary status request failed (${response.status})`

        throw await createApiError(response, fallbackMessage)
    }

    return await response.json() as EraSummaryJobResponse
}

export async function updateNpsso(npsso: string): Promise<void> {
    const response = await fetch(`${API_BASE_URL}/update-npsso`, {
        method: "POST",
        headers: {
            "Content-Type": "application/json"
        },
        body: JSON.stringify({ npsso })
    })

    if (!response.ok) {
        throw await createApiError(response, "Failed to update NPSSO.")
    }
}

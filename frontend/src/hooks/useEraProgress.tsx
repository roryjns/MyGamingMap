import { useCallback, useEffect, useState } from "react"

const STORAGE_KEY = "era-completion"

function loadCompleted(): Set<string> {
    try {
        const raw = localStorage.getItem(STORAGE_KEY)
        return raw ? new Set(JSON.parse(raw) as string[]) : new Set()
    } catch {
        return new Set()
    }
}

export function useEraProgress(eraStarts: string[]) {
    const [completed, setCompleted] = useState<Set<string>>(loadCompleted)

    useEffect(() => {
        try {
            localStorage.setItem(STORAGE_KEY, JSON.stringify([...completed]))
        } catch { /* ignore */ }
    }, [completed])

    const isCompleted = useCallback(
        (start: string) => completed.has(start),
        [completed]
    )

    const markComplete = useCallback((start: string) => {
        setCompleted(prev => {
            if (prev.has(start)) return prev
            const next = new Set(prev)
            next.add(start)
            return next
        })
    }, [])

    const completeAll = useCallback(() => {
        setCompleted(new Set(eraStarts))
    }, [eraStarts])

    const reset = useCallback(() => {
        setCompleted(new Set())
        try {
            localStorage.removeItem(STORAGE_KEY)
        } catch { /* ignore */ }
    }, [])

    const isUnlocked = useCallback((start: string, index: number) => {
        if (index === 0) return true
        if (completed.has(start)) return true
        const previous = eraStarts[index - 1]
        return previous ? completed.has(previous) : false
    }, [completed, eraStarts])

    return { completed, isCompleted, markComplete, completeAll, reset, isUnlocked }
}

import { useCallback, useEffect, useState } from "react"

const STORAGE_KEY = "component-progress"

type ComponentProgressData = {
    completed: string[]
    data: Record<string, unknown>
}

function loadProgress(): ComponentProgressData {
    try {
        const raw = localStorage.getItem(STORAGE_KEY)

        if (!raw) return { completed: [], data: {} }

        return JSON.parse(raw) as ComponentProgressData
    } catch {
        return { completed: [], data: {} }
    }
}

export function useComponentProgress() {
    const [progress, setProgress] = useState<ComponentProgressData>(loadProgress)

    useEffect(() => {
        try {
            localStorage.setItem(STORAGE_KEY, JSON.stringify(progress))
        } catch { /* ignore */ }
    }, [progress])

    const getKey = useCallback(
        (eraStart: string, index: number) => `${eraStart}-${index}`,
        []
    )

    const isCompleted = useCallback(
        (eraStart: string, index: number) =>
            progress.completed.includes(getKey(eraStart, index)),
        [progress.completed, getKey]
    )

    const markComplete = useCallback((eraStart: string, index: number) => {
        const key = getKey(eraStart, index)

        setProgress(prev => {
            if (prev.completed.includes(key)) return prev

            return {
                ...prev,
                completed: [...prev.completed, key]
            }
        })
    }, [getKey])

    const getData = useCallback(
        <T,>(eraStart: string, index: number): T | undefined =>
            progress.data[getKey(eraStart, index)] as T | undefined,
        [progress.data, getKey]
    )

    const saveData = useCallback((eraStart: string, index: number, value: unknown) => {
        const key = getKey(eraStart, index)

        setProgress(prev => ({
            ...prev,
            data: {
                ...prev.data,
                [key]: value
            }
        }))
    }, [getKey])

    const isUnlocked = useCallback((eraStart: string, index: number) => {
        if (index === 0) return true

        const key = getKey(eraStart, index)
        const previousKey = getKey(eraStart, index - 1)

        return progress.completed.includes(key) ||
            progress.completed.includes(previousKey)
    }, [progress.completed, getKey])

    const reset = useCallback(() => {
        setProgress({
            completed: [],
            data: {}
        })

        try {
            localStorage.removeItem(STORAGE_KEY)
        } catch { /* ignore */ }
    }, [])

    return {
        completed: progress.completed,
        isCompleted,
        markComplete,
        isUnlocked,
        getData,
        saveData,
        reset,
    }
}

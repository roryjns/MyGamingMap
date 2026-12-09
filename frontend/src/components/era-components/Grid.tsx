import { Box, Button, SimpleGrid } from "@chakra-ui/react"
import { useEffect, useRef, useState } from "react"
import { GridCard } from "../ui/GridCard"
import type { GridEntry } from "../../types/analytics"
import type { Stat } from "../ui/GameCard"

export type GridProps = {
    entries: GridEntry[]
    isActive?: boolean
    isCompleted?: boolean
    onComplete?: () => void
    color?: string
}

const PAGE_SIZE = 48
const EMPTY_DEALT = new Set<number>()

type GridState = {
    entries: GridEntry[]
    visibleCount: number
    dealt: Set<number>
}

export function Grid({
    entries,
    isActive = true,
    isCompleted = false,
    onComplete,
    color = "brand.yellow"
}: GridProps) {
    const [gridState, setGridState] = useState<GridState>(() => ({
        entries,
        visibleCount: PAGE_SIZE,
        dealt: new Set(),
    }))

    const hasCurrentEntries = gridState.entries === entries
    const visibleCount = hasCurrentEntries ? gridState.visibleCount : PAGE_SIZE
    const dealt = hasCurrentEntries ? gridState.dealt : EMPTY_DEALT

    const previousActive = useRef(false)

    // Complete the component when it becomes active.
    useEffect(() => {
        if (isActive && !isCompleted && entries?.length) {
            onComplete?.()
        }
    }, [isActive, isCompleted, entries?.length, onComplete])

    // Reset the first page animation every time the component becomes active.
    // New entries are already treated as a fresh list by the derived state above.
    useEffect(() => {
        const becameActive = isActive && !previousActive.current
        previousActive.current = isActive

        if (becameActive) {
            setGridState(prev => ({
                ...prev,
                visibleCount: PAGE_SIZE,
                dealt: new Set(),
            }))
        }
    }, [isActive])

    // Animate cards that haven't been dealt yet.
    useEffect(() => {
        if (!isActive) return

        const target = Math.min(visibleCount, entries.length)

        const toDeal = Array.from(
            { length: target },
            (_, index) => index
        ).filter(index => !dealt.has(index))

        if (toDeal.length === 0) return

        const timers = toDeal.map((index, order) =>
            setTimeout(() => {
                setGridState(prev => {
                    const current = prev.entries === entries
                        ? prev
                        : { entries, visibleCount: PAGE_SIZE, dealt: EMPTY_DEALT }
                    if (current.dealt.has(index)) return current

                    const next = new Set(current.dealt)
                    next.add(index)
                    return { ...current, dealt: next }
                })
            }, order * 10)
        )

        return () => timers.forEach(clearTimeout)
    }, [isActive, entries, visibleCount, dealt])

    if (!entries || entries.length === 0) {
        return <Box color="gray.500">No games to display.</Box>
    }

    const visibleEntries = entries.slice(0, visibleCount)
    const hasMore = visibleCount < entries.length

    return (
        <Box w="100%">
            <SimpleGrid
                columns={{ base: 2, lg: 4, xl: 6 }}
                gap={3}
                w="100%"
                css={{
                    "@media (min-width: 125em)": {
                        gridTemplateColumns: "repeat(8, minmax(0, 1fr))",
                    },
                }}
            >
                {visibleEntries.map((game, index) => {
                    const isDealt = dealt.has(index)
                    const legacyGame = game as GridEntry & {
                        Stat?: GridEntry["stat"]
                        stats?: GridEntry["stat"][] | null
                        Stats?: GridEntry["stat"][] | null
                    }
                    const rawStat = (game.stat ?? legacyGame.Stat ?? legacyGame.stats?.[0] ?? legacyGame.Stats?.[0]) as
                        | (Stat & { Label?: string | null; Value?: number; Unit?: string })
                        | null
                        | undefined
                    const stat = rawStat
                        ? {
                            label: rawStat.label ?? rawStat.Label ?? null,
                            value: rawStat.value ?? rawStat.Value ?? 0,
                            unit: rawStat.unit ?? rawStat.Unit ?? "",
                        }
                        : null

                    return (
                        <Box
                            key={game.label + index}
                            opacity={isDealt ? 1 : 0}
                            transform={isDealt ? "translateY(0)" : "translateY(20px)"}
                            transition="opacity 0.3s ease-out, transform 0.3s ease-out"
                        >
                            <GridCard
                                label={game.label}
                                imageUrl={game.imageUrl}
                                platform={game.platform}
                                stat={stat}
                                imageLoading={index < 16 ? "eager" : "lazy"}
                                imageFetchPriority={index < 8 ? "high" : "auto"}
                                platinumEarned={game.platinumEarned}
                                hundredPercentEarned={game.hundredPercentEarned}
                                color={color}
                            />
                        </Box>
                    )
                })}
            </SimpleGrid>

            {hasMore && (
                <Box display="flex" justifyContent="center" mt={8}>
                    <Button
                        variant="outline"
                        onClick={() =>
                            setGridState(prev => {
                                const current = prev.entries === entries
                                    ? prev
                                    : { entries, visibleCount: PAGE_SIZE, dealt: EMPTY_DEALT }
                                return {
                                    ...current,
                                    visibleCount: Math.min(
                                        current.visibleCount + PAGE_SIZE,
                                        entries.length
                                    ),
                                }
                            })
                        }
                        borderRadius="full"
                        borderWidth="2px"
                        borderColor="fg.muted"
                        fontSize="md"
                        _hover={{ _dark: { bg: "brand.dark_blue" } }}
                    >
                        Load more
                    </Button>
                </Box>
            )}
        </Box>
    )
}
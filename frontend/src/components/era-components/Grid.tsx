import { Box, Button, SimpleGrid } from "@chakra-ui/react"
import { useEffect, useRef, useState } from "react"
import { GridCard } from "../ui/GridCard"
import type { Stat } from "../ui/GameCard"

export type GridEntry = {
    label: string
    imageUrl?: string | null
    platform?: string | null
    stat?: Stat | null
    platinumEarned: boolean
    hundredPercentEarned: boolean
}

export type GridProps = {
    entries: GridEntry[]
    isActive?: boolean
    isCompleted?: boolean
    onComplete?: () => void
    color?: string
}

const PAGE_SIZE = 48

export function Grid({
    entries,
    isActive = true,
    isCompleted = false,
    onComplete,
    color = "brand.yellow"
}: GridProps) {
    const [visibleCount, setVisibleCount] = useState(PAGE_SIZE)
    const [dealt, setDealt] = useState<Set<number>>(new Set())

    const previousActive = useRef(false)

    // Complete the component when it becomes active.
    useEffect(() => {
        if (isActive && !isCompleted && entries?.length) {
            onComplete?.()
        }
    }, [isActive, isCompleted, entries?.length, onComplete])

    // Reset the first page animation every time the component becomes active.
    useEffect(() => {
        const becameActive = isActive && !previousActive.current
        previousActive.current = isActive

        if (becameActive) {
            setVisibleCount(PAGE_SIZE)
            setDealt(new Set())
        }
    }, [isActive])

    // Reset when the list itself changes.
    useEffect(() => {
        setVisibleCount(PAGE_SIZE)
        setDealt(new Set())
    }, [entries])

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
                setDealt(prev => {
                    if (prev.has(index)) return prev

                    const next = new Set(prev)
                    next.add(index)
                    return next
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
                                stat={game.stat}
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
                            setVisibleCount(c => Math.min(c + PAGE_SIZE, entries.length))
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
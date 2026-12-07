import { Flex, Text } from "@chakra-ui/react"
import { useEffect, useState } from "react"
import { GameCard, type Stat } from "../ui/GameCard"

type CalloutEntry = {
    label: string
    imageUrl?: string | null
    stats: Stat[]
    platforms?: string[]
}

export function Callout({ entries, isActive, isCompleted, onComplete, color = "brand.yellow" }: {
    entries: CalloutEntry[]
    isActive: boolean
    isCompleted: boolean
    onComplete: () => void
    color?: string
}) {
    const [dealtCount, setDealtCount] = useState(0)
    const [revealedCards, setRevealedCards] = useState<Set<number>>(new Set())

    const displayedDealtCount = isCompleted ? entries.length : dealtCount
    const displayedRevealedCards = isCompleted
        ? new Set(entries.map((_, index) => index))
        : revealedCards

    useEffect(() => {
        if (isCompleted) return

        if (!isActive) {
            setDealtCount(0)
            setRevealedCards(new Set())
            return
        }

        const initialDelay = 150
        const subsequentDelay = 400

        const timers = entries.map((_, index) =>
            setTimeout(
                () => setDealtCount(prev => Math.min(prev + 1, entries.length)),
                initialDelay + index * subsequentDelay
            )
        )

        return () => timers.forEach(clearTimeout)
    }, [isActive, isCompleted, entries.length])

    if (!entries || entries.length === 0) return <Text color="gray.500">No stats to display.</Text>

    return (
        <Flex gap={5} justify="center" flexWrap="wrap" mt={3} minH={{ base: "19rem", md: "0rem" }}>
            {entries.map((entry, index) => {
                const isDealt = index < displayedDealtCount
                const isRevealed = displayedRevealedCards.has(index)

                return (
                    <GameCard
                        key={index}
                        label={entry.label}
                        imageUrl={entry.imageUrl}
                        stats={entry.stats}
                        platforms={entry.platforms}
                        color={color}
                        isDealt={isDealt}
                        isRevealed={isRevealed}
                        isActive={isActive}
                        canReveal={isDealt && !isRevealed && !isCompleted}
                        onClick={() => {
                            if (!isDealt || isRevealed || isCompleted) return

                            const next = new Set(revealedCards)
                            next.add(index)
                            setRevealedCards(next)

                            if (next.size === entries.length) {
                                onComplete()
                            }
                        }}
                    />
                )
            })}
        </Flex>
    )
}
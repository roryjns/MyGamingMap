import { Flex, Text } from "@chakra-ui/react"
import { useState, useEffect } from "react"
import { GameCard } from "../ui/GameCard"
import type { CountdownEntry } from "../../types/analytics"

// Add isActive to the props
export function Countdown({ entries, isActive, isCompleted, onComplete, color = "brand.yellow" }:
    { entries: CountdownEntry[]; isActive: boolean, isCompleted: boolean, onComplete: () => void, color?: string }) {

    const [dealtCount, setDealtCount] = useState(0)
    const [revealedCount, setRevealedCount] = useState(0)

    const entryCount = entries.length
    const displayedDealtCount = isCompleted ? entryCount : dealtCount
    const displayedRevealedCount = isCompleted ? entryCount : revealedCount
 
    useEffect(() => {
        if (isCompleted || !isActive) return

        const initialDelay = 150
        const subsequentDelay = 200

        const timers = Array.from({ length: entryCount }, (_, index) =>
            setTimeout(() => {
                setDealtCount(prev => Math.min(prev + 1, entryCount))
            }, initialDelay + index * subsequentDelay)
        )

        return () => timers.forEach(clearTimeout)
    }, [isActive, isCompleted, entryCount])

    if (!entries || entries.length === 0) return <Text color="gray.500">No games to display.</Text>

    return (
        <Flex
            gap={3}
            w="100%"
            justify="center"
            alignItems="flex-end"
            flexWrap="wrap"
            color={color}
        >
            {entries.map((entry, index) => {
                const isDealt = index < displayedDealtCount
                const isRevealed = index < displayedRevealedCount
                const isNext = index === displayedRevealedCount

                return (
                    <GameCard
                        key={`${entry.rank}-${index}`}
                        rank={entry.rank}
                        label={entry.label}
                        imageUrl={entry.imageUrl}
                        stats={entry.stats}
                        platforms={entry.platforms}
                        isTop={entry.rank === 1}
                        className="game-card"
                        color={color}
                        isDealt={isDealt}
                        isRevealed={isRevealed}
                        isActive={isActive}
                        canReveal={isNext && !isCompleted}
                        onClick={() => {
                            if (!isNext || isCompleted) return

                            const nextCount = revealedCount + 1
                            setRevealedCount(nextCount)

                            // Completing the final reveal completes the component.
                            if (nextCount === entries.length) {
                                onComplete()
                            }
                        }}
                    />
                )
            })}
        </Flex>
    )
}
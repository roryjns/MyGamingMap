import { Flex, Text } from "@chakra-ui/react"
import { useState, useEffect } from "react"
import { GameCard, type Stat } from "../ui/GameCard"

type CountdownEntry = {
    rank: number
    label: string
    imageUrl?: string | null
    share?: number
    stats: Stat[]
    platforms?: string[]
}

// Add isActive to the props
export function Countdown({ entries, isActive, color = "brand.yellow" }:
    { entries: CountdownEntry[]; isActive: boolean, color?: string }) {

    const [dealtCount, setDealtCount] = useState(0)
    const [revealedCount, setRevealedCount] = useState(0)

    useEffect(() => {
        // Reset when hidden
        if (!isActive) {
            setDealtCount(0)
            setRevealedCount(0)
            return
        }

        // Deal them one by one when the slide becomes active
        const initialDelay = 150
        const subsequentDelay = 200

        const timers = entries.map((_, index) => {
            const delay = initialDelay + (index * subsequentDelay)
            return setTimeout(() => setDealtCount(prev => prev + 1), delay)
        })

        return () => timers.forEach(clearTimeout)
    }, [isActive, entries]) // <-- Added isActive to dependencies

    if (!entries || entries.length === 0) return <Text color="gray.500">No games to display.</Text>

    return (
        <Flex
            gap={3}
            w="100%"
            justifyContent="center"
            alignItems="flex-end"
            flexWrap="wrap"
            color={color}
        >
            {entries.map((entry, index) => {
                const isDealt = index < dealtCount
                const isRevealed = index < revealedCount
                const isNext = index === revealedCount

                return (
                    <GameCard
                        key={`${entry.rank}-${index}`}
                        rank={entry.rank}
                        label={entry.label}
                        imageUrl={entry.imageUrl}
                        stats={entry.stats}
                        platforms={entry.platforms}
                        share={entry.share}
                        isTop={entry.rank === 1}
                        className="game-card"
                        color={color}
                        isDealt={isDealt}
                        isRevealed={isRevealed}
                        isActive={isActive}
                        canReveal={isNext}
                        onClick={() => {
                            if (isNext) {
                                setRevealedCount(prev => prev + 1)
                            }
                        }}
                    />
                )
            })}
        </Flex>
    )
}
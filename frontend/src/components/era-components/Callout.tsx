import { Flex, Text } from "@chakra-ui/react"
import { useEffect, useState } from "react"
import { GameCard, type Stat } from "../ui/GameCard"

type CalloutEntry = {
    label: string
    imageUrl?: string | null
    stats: Stat[]
    platforms?: string[]
}

export function Callout({ entries, isActive, color = "brand.yellow" }: {
    entries: CalloutEntry[]
    isActive: boolean
    color?: string
}) {
    const [dealtCount, setDealtCount] = useState(0)

    useEffect(() => {
        if (!isActive) {
            setDealtCount(0)
            return
        }

        const initialDelay = 150
        const subsequentDelay = 400

        const timers = entries.map((_, index) => {
            const delay = index === 0 ? initialDelay : initialDelay + (index * subsequentDelay)
            return setTimeout(() => setDealtCount(prev => prev + 1), delay)
        })

        return () => timers.forEach(clearTimeout)
    }, [isActive, entries])

    if (!entries || entries.length === 0) return <Text color="gray.500">No stats to display.</Text>

    return (
        <Flex gap={5} justify="center" flexWrap="wrap" mt={3}>
            {entries.map((entry, index) => (
                <GameCard
                    key={index}
                    label={entry.label}
                    imageUrl={entry.imageUrl}
                    stats={entry.stats}
                    platforms={entry.platforms}
                    color={color}
                    isDealt={index < dealtCount}
                    isActive={isActive}
                    canReveal={index < dealtCount}
                />
            ))}
        </Flex>
    )
}
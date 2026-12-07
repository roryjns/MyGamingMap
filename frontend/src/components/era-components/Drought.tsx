import { Box, Flex, Text, useBreakpointValue } from "@chakra-ui/react"
import { useEffect, useState } from "react"
import { GameCard, type Stat } from "../ui/GameCard"

type DroughtEntry = {
    label: string
    imageUrl?: string | null
    stats: Stat[]
    platforms?: string[]
}

type DroughtProps = {
    entries: DroughtEntry[]
    durationLabel: string
    isActive: boolean
    isCompleted: boolean
    onComplete: () => void
    color?: string
}

export function Drought({
    entries,
    durationLabel,
    isActive,
    isCompleted,
    onComplete,
    color = "brand.yellow"
}: DroughtProps) {
    const isMobile = useBreakpointValue({ base: true, md: false }) ?? false
    const [revealedCount, setRevealedCount] = useState(0)

    const displayedRevealedCount = isCompleted ? 2 : revealedCount

    useEffect(() => {
        if (!isActive && !isCompleted) {
            setRevealedCount(0)
        }
    }, [isActive, isCompleted])

    if (!entries || entries.length < 2) {
        return <Text color="gray.500">Not enough data to display.</Text>
    }

    const [before, after] = entries

    const lineProgress = displayedRevealedCount >= 1 ? 1 : 0
    const captionVisible = displayedRevealedCount >= 2

    const caption = (
        <Box
            textAlign="center"
            style={{
                opacity: captionVisible ? 1 : 0,
                transform: captionVisible ? "translateY(0)" : "translateY(6px)",
                transition: "opacity 0.5s ease-out, transform 0.5s ease-out",
            }}
        >
            <Text fontSize="lg" fontWeight="semibold" color="currentColor">
                {durationLabel}
            </Text>
            <Text fontSize="md" color="fg.muted" mt={1}>
                without starting a new game
            </Text>
        </Box>
    )

    const beforeCard = (
        <GameCard
            label={before.label}
            imageUrl={before.imageUrl}
            stats={before.stats}
            platforms={before.platforms}
            color={color}
            isDealt={isActive}
            isActive={isActive}
            isRevealed={displayedRevealedCount >= 1}
            canReveal={displayedRevealedCount === 0 && !isCompleted}
            onClick={() => {
                if (displayedRevealedCount === 0) setRevealedCount(1)
            }}
        />
    )

    const afterCard = (
        <GameCard
            label={after.label}
            imageUrl={after.imageUrl}
            stats={after.stats}
            platforms={after.platforms}
            color={color}
            isDealt={isActive}
            isActive={isActive}
            isRevealed={displayedRevealedCount >= 2}
            canReveal={displayedRevealedCount === 1 && !isCompleted}
            onClick={() => {
                if (displayedRevealedCount === 1) {
                    setRevealedCount(2)
                    onComplete()
                }
            }}
        />
    )

    if (isMobile) {
        return (
            <Flex direction="column" align="center" w="100%" gap={4} color={color}>
                <Box flexShrink={0}>{beforeCard}</Box>

                {/* Vertical line: top → bottom */}
                <Box
                    position="relative"
                    w="2px"
                    h="48px"
                    bg="whiteAlpha.300"
                    borderRadius="full"
                    overflow="hidden"
                >
                    <Box
                        position="absolute"
                        left={0}
                        top={0}
                        w="100%"
                        h={`${lineProgress * 100}%`}
                        bg="currentColor"
                        borderRadius="full"
                        transition="height 0.7s cubic-bezier(0.4, 0, 0.2, 1)"
                    />
                </Box>

                <Box flexShrink={0}>{afterCard}</Box>

                {caption}
            </Flex>
        )
    }

    return (
        <Flex direction="column" align="center" w="100%" gap={6} color={color}>
            <Flex align="center" justify="center" gap={0} w="100%" maxW="520px">
                <Box flexShrink={0}>{beforeCard}</Box>

                <Flex
                    direction="column"
                    align="center"
                    justify="center"
                    flex="1"
                    mx={4}
                    minW={0}
                    gap={2}
                    style={{
                        opacity: isActive ? 1 : 0,
                        transition: "opacity 0.5s ease-out",
                    }}
                >
                    {caption}
                    <Box
                        position="relative"
                        w="100%"
                        h="2px"
                        bg="whiteAlpha.300"
                        borderRadius="full"
                        overflow="hidden"
                    >
                        <Box
                            position="absolute"
                            left={0}
                            top={0}
                            h="100%"
                            w={`${lineProgress * 100}%`}
                            bg="currentColor"
                            borderRadius="full"
                            transition="width 0.7s cubic-bezier(0.4, 0, 0.2, 1)"
                        />
                    </Box>
                </Flex>

                <Box flexShrink={0}>{afterCard}</Box>
            </Flex>
        </Flex>
    )
}
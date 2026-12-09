import { Box, Flex, SimpleGrid, Text, Image, useBreakpointValue } from "@chakra-ui/react"
import { useEffect, useState } from "react"
import type { TimelineEntry } from "../../types/analytics"

type TimelineProps = {
    entries: TimelineEntry[]
    isActive: boolean
    isCompleted: boolean
    onComplete: () => void
    color?: string
}

const getIgdbImageUrl = (coverId: string) =>
    `https://images.igdb.com/igdb/image/upload/t_720p/${coverId}.jpg`

const formatMonth = (month: string) => {
    const [year, m] = month.split("-")
    const date = new Date(Number(year), Number(m) - 1, 1)
    return date.toLocaleDateString(undefined, { month: "short", year: "numeric" })
}

export function Timeline({
    entries,
    isActive,
    isCompleted,
    onComplete,
    color = "brand.yellow"
}: TimelineProps) {
    const isMobile = useBreakpointValue({ base: true, md: false }) ?? false
    const columnsFor = (count: number) => Math.min(3, Math.max(1, count))
    const months = entries
    const [hasDealt, setHasDealt] = useState(false)

    useEffect(() => {
        if (isActive && !isCompleted && months.length > 0) {
            onComplete()
        }
    }, [isActive, isCompleted, months.length, onComplete])

    // Reset while hidden and replay the staggered entrance on every activation.
    // Scheduling the state update on the next frame also avoids a synchronous
    // state update inside the effect.
    useEffect(() => {
        const frame = window.requestAnimationFrame(() => {
            setHasDealt(isActive)
        })

        return () => window.cancelAnimationFrame(frame)
    }, [isActive])

    useEffect(() => {
        if (!isActive) return

        const timeout = window.setTimeout(() => setHasDealt(true), 100)
        return () => window.clearTimeout(timeout)
    }, [isActive])

    if (months.length === 0) {
        return <Text color="gray.500">No timeline data to display.</Text>
    }

    const monthItems = months.map((month, index) => {
        const games = month.gamesStarted
        const cols = columnsFor(games.length)

        return (
            <Flex
                key={month.month}
                direction={isMobile ? "row" : "column"}
                align="center"
                gap={isMobile ? 5 : 2}
                minW={isMobile ? 0 : "120px"}
                flexShrink={0}
                opacity={hasDealt ? 1 : 0}
                transform={hasDealt ? "scale(1)" : "scale(0.96)"}
                transition="opacity 0.4s ease-out, transform 0.4s ease-out"
                style={{ transitionDelay: hasDealt ? `${index * 50}ms` : "0ms" }}
            >
                {/* Notch + month label */}
                <Flex
                    direction={isMobile ? "row" : "column"}
                    align="center"
                    gap={isMobile ? 2 : 1}
                    minW={isMobile ? "64px" : undefined}
                >
                    <Box
                        w={isMobile ? "10px" : "4px"}
                        h={isMobile ? "2px" : "10px"}
                        bg="currentColor"
                        borderRadius="full"
                        zIndex={1}
                    />
                    <Text color="fg.muted" fontSize="md" fontWeight="semibold" whiteSpace="nowrap">
                        {formatMonth(month.month)}
                    </Text>
                </Flex>

                {/* Mosaic */}
                {games.length > 0 && (
                    <SimpleGrid
                        columns={isMobile ? 3 : cols}
                        gap={2}
                        flex={isMobile ? "1" : undefined}
                        w="100%"
                        maxW={isMobile ? undefined : "120px"}
                    >
                        {games.map((game, i) => (
                            <Box
                                key={`${game.name}-${i}`}
                                borderRadius="sm"
                                overflow="hidden"
                                bg="black"
                                aspectRatio={3 / 4}
                                title={game.name}
                                transition="transform 0.25s ease, box-shadow 0.25s ease"
                                _hover={hasDealt ? {
                                    transform: "translateY(-5px)",
                                    boxShadow: "md",
                                    zIndex: 2,
                                } : undefined}
                            >
                                {game.imageUrl ? (
                                    <Image
                                        src={game.imageUrl.startsWith("https")
                                            ? game.imageUrl
                                            : getIgdbImageUrl(game.imageUrl)}
                                        alt={game.name}
                                        w="100%"
                                        h="100%"
                                        objectFit="cover"
                                        loading="lazy"
                                    />
                                ) : (
                                    <Flex w="100%" h="100%" align="center" justify="center" px={1}>
                                        <Text fontSize="2xs" color="whiteAlpha.600" textAlign="center" lineClamp={2}>
                                            {game.name}
                                        </Text>
                                    </Flex>
                                )}
                            </Box>
                        ))}
                    </SimpleGrid>
                )}
            </Flex>
        )
    })

    if (!isMobile) {
        // Landscape: row, space-between, line behind the notches.
        return (
            <Box w="100%" color={color} py={5} overflow="clip">
                <Box position="relative" w="100%" px={8}>
                    <Box
                        position="absolute"
                        left={8}
                        right={8}
                        top="4px"
                        h="2px"
                        bg="fg.subtle"
                        borderRadius="full"
                        zIndex={0}
                    />
                    <Flex direction="row" justify="space-between" w="100%">
                        {monthItems}
                    </Flex>
                </Box>
            </Box>
        )
    }

    // Portrait: column, space-between, vertical line to the left of the notches.
    return (
        <Box position="relative" w="100%" pt={2} overflow="clip">
            <Box
                position="absolute"
                top={0}
                bottom={0}
                left="4px"
                w="2px"
                bg="fg.subtle"
                borderRadius="full"
                zIndex={0}
            />
            <Flex direction="column" justify="space-between" w="100%" gap={10}>
                {monthItems}
            </Flex>
        </Box>
    )
}

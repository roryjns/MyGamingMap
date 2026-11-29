import { Box, Flex, SimpleGrid, Text, Image } from "@chakra-ui/react"
import { useEffect, useState } from "react"
import { FaCircleCheck, FaCircleXmark } from "react-icons/fa6"

type QuizOption = {
    label: string
    imageUrl?: string | null
}

type QuizProps = {
    question: string
    options: QuizOption[]
    correctIndex: number
    explanation?: string
    isActive: boolean
    color?: string
}

const getIgdbImageUrl = (coverId: string) =>
    `https://images.igdb.com/igdb/image/upload/t_720p/${coverId}.jpg`

export function Quiz({ options, correctIndex, explanation, isActive, color = "brand.yellow" }: QuizProps) {
    const [selectedIndex, setSelectedIndex] = useState<number | null>(null)
    const [dealtCount, setDealtCount] = useState(0)

    useEffect(() => {
        if (!isActive) {
            setSelectedIndex(null)
            setDealtCount(0)
            return
        }

        const initialDelay = 150
        const subsequentDelay = 400   // faster than the callout's 400 — 4 options, not 4 cards

        const timers = options.map((_, index) => {
            const delay = index === 0 ? initialDelay : initialDelay + (index * subsequentDelay)
            return setTimeout(() => setDealtCount(prev => prev + 1), delay)
        })

        return () => timers.forEach(clearTimeout)
    }, [isActive, options])

    if (!options || options.length === 0) {
        return <Text color="gray.500">No quiz available.</Text>
    }

    const hasAnswered = selectedIndex !== null
    const isCorrect = hasAnswered && selectedIndex === correctIndex

    const stateFor = (index: number) => {
        if (!hasAnswered) return "idle" as const
        if (index === correctIndex) return "correct" as const
        if (index === selectedIndex) return "wrong" as const
        return "dimmed" as const
    }

    return (
        <Flex direction="column" align="center" w="100%" color={color}>
            <SimpleGrid columns={{ base: 2, md: 4 }} gap={4} w="100%" maxW="690px">
                {options.map((option, index) => {
                    const isDealt = index < dealtCount
                    const state = stateFor(index)
                    const borderColor =
                        state === "correct" ? "brand.green"
                            : state === "wrong" ? "brand.red"
                                : "transparent"
                    const glow =
                        state === "correct" ? "0 0 16px 2px var(--chakra-colors-brand-green)"
                            : state === "wrong" ? "0 0 16px 2px var(--chakra-colors-brand-red)"
                                : undefined

                    return (
                        <Box
                            key={`${option.label}-${index}`}
                            as="button"
                            onClick={() => { if (isDealt && !hasAnswered) setSelectedIndex(index) }}
                            style={{ all: "unset" }}
                            title={option.label}
                            pointerEvents={isDealt ? "auto" : "none"}
                        >
                            <Box
                                position="relative"
                                w="100%"
                                aspectRatio={3 / 4}
                                borderRadius="xl"
                                overflow="hidden"
                                borderWidth="3px"
                                borderColor={borderColor}
                                boxShadow={glow}
                                bg="#0b163d"
                                cursor={hasAnswered || !isDealt ? "default" : "pointer"}

                                opacity={isDealt ? (state === "dimmed" ? 0.35 : 1) : 0}
                                transform={isDealt ? "translateY(0)" : "translateY(30px)"}
                                transition="opacity 0.25s ease-out, transform 0.25s ease-out, border-color 0.25s ease, box-shadow 0.25s ease"
                                _hover={isDealt && !hasAnswered ? { transform: "translateY(-2px)" } : undefined}
                            >
                                {option.imageUrl ? (
                                    <Image
                                        src={option.imageUrl.startsWith("https")
                                            ? option.imageUrl
                                            : getIgdbImageUrl(option.imageUrl)}
                                        alt={option.label}
                                        w="100%"
                                        h="100%"
                                        objectFit="cover"
                                    />
                                ) : (
                                    <Flex w="100%" h="100%" align="center" justify="center" px={2}>
                                        <Text fontSize="sm" color="whiteAlpha.700" textAlign="center" lineClamp={3}>
                                            {option.label}
                                        </Text>
                                    </Flex>
                                )}
                            </Box>
                        </Box>
                    )
                })}
            </SimpleGrid>

            {/* Feedback */}
            <Box
                style={{
                    opacity: hasAnswered ? 1 : 0,
                    transform: hasAnswered ? "translateY(0)" : "translateY(6px)",
                    transition: "opacity 0.4s ease-out, transform 0.4s ease-out",
                }}
            >
                {hasAnswered && (
                    <Flex direction="column" align="center" mt={5} color={isCorrect ? "brand.green" : "brand.red"}>
                        <Flex align="center" gap={2}>
                            {isCorrect ? <FaCircleCheck size={18} /> : <FaCircleXmark size={18} />}
                            <Text fontSize="lg" fontWeight="bold">
                                {isCorrect
                                    ? "Correct!"
                                    : options[correctIndex]?.label
                                        ? `Incorrect! The answer was ${options[correctIndex].label}.`
                                        : "Incorrect!"}
                            </Text>
                        </Flex>
                        {explanation && (
                            <Text fontSize="lg" fontWeight="medium" textAlign="center" color="fg.muted">
                                {explanation}
                            </Text>
                        )}
                    </Flex>
                )}
            </Box>
        </Flex>
    )
}

import { Box, Flex, SimpleGrid, Text, Image, Button } from "@chakra-ui/react"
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
    isCompleted: boolean
    onComplete: () => void
    savedSelectedIndex?: number
    onSaveAnswer: (index: number) => void
    color?: string
}

const getIgdbImageUrl = (coverId: string) =>
    `https://images.igdb.com/igdb/image/upload/t_720p/${coverId}.jpg`

export function Quiz({
    options,
    correctIndex,
    explanation,
    isActive,
    isCompleted,
    onComplete,
    savedSelectedIndex,
    onSaveAnswer,
    color = "brand.yellow",
}: QuizProps) {
    const [selectedIndex, setSelectedIndex] = useState<number | null>(
        savedSelectedIndex ?? null
    )

    const [dealtCount, setDealtCount] = useState(
        isCompleted ? options.length : 0
    )

    useEffect(() => {
        if (isCompleted) {
            setDealtCount(options.length)
            return
        }

        if (!isActive) {
            setDealtCount(0)
            return
        }

        const initialDelay = 150
        const subsequentDelay = 400

        const timers = options.map((_, index) => {
            const delay = initialDelay + index * subsequentDelay

            return setTimeout(() => {
                setDealtCount(prev => prev + 1)
            }, delay)
        })

        return () => timers.forEach(clearTimeout)
    }, [isActive, isCompleted, options])

    if (!options || options.length === 0) {
        return <Text color="gray.500">No quiz available.</Text>
    }

    const hasAnswered = selectedIndex !== null || isCompleted
    const isCorrect = selectedIndex === correctIndex

    const stateFor = (index: number) => {
        if (!hasAnswered) return "idle" as const
        if (index === correctIndex) return "correct" as const
        if (index === selectedIndex) return "wrong" as const
        return "dimmed" as const
    }

    const handleAnswer = (index: number) => {
        if (!isActive || !isDealt(index) || hasAnswered) return

        setSelectedIndex(index)
        onSaveAnswer(index)
        onComplete()
    }

    function isDealt(index: number) {
        return index < dealtCount
    }

    return (
        <Flex direction="column" align="center" w="100%" color={color}>
            <SimpleGrid columns={{ base: 2, md: 4 }} gap={4} w="100%" maxW="690px">
                {options.map((option, index) => {
                    const dealt = isDealt(index)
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
                        <Button
                            key={`${option.label}-${index}`}
                            type="button"
                            variant="ghost"
                            w="100%"
                            h="auto"
                            minW="0"
                            p={0}
                            display="block"
                            whiteSpace="normal"
                            textAlign="initial"
                            aria-label={option.label}
                            aria-pressed={selectedIndex === index}
                            disabled={!isActive || !dealt || hasAnswered}
                            onClick={() => handleAnswer(index)}
                            title={option.label}
                            _focusVisible={{
                                outline: "3px solid",
                                outlineColor: "blue.300",
                                outlineOffset: "4px",
                                borderRadius: "xl",
                            }}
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
                                cursor={hasAnswered || !dealt ? "default" : "pointer"}
                                opacity={dealt ? (state === "dimmed" ? 0.35 : 1) : 0}
                                transform={dealt ? "translateY(0)" : "translateY(30px)"}
                                transition="opacity 0.25s ease-out, transform 0.25s ease-out, border-color 0.25s ease, box-shadow 0.25s ease"
                                _hover={dealt && !hasAnswered ? { transform: "translateY(-2px)" } : undefined}
                            >
                                {option.imageUrl ? (
                                    <Image
                                        src={option.imageUrl.startsWith("https")
                                            ? option.imageUrl
                                            : getIgdbImageUrl(option.imageUrl)}
                                        alt=""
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
                        </Button>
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
                    <Flex
                        direction="column"
                        align="center"
                        mt={5}
                        color={isCorrect ? "brand.green" : "brand.red"}
                    >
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

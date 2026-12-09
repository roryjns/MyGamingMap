import { Box, Button, Flex, Spinner, Text } from "@chakra-ui/react"
import { useEffect, useState } from "react"

type SummaryProps = {
    summary: string
    isGenerating?: boolean
    isActive: boolean
    isCompleted: boolean
    onComplete: () => void
    onBack?: () => void
}

export function Summary({
    summary,
    isGenerating = false,
    isActive,
    isCompleted,
    onComplete,
    onBack,
}: SummaryProps) {
    const [typingState, setTypingState] = useState(() => ({
        summary,
        count: isCompleted ? summary.length : 0,
        forceTyping: false,
    }))

    // A newly generated summary must animate even when Skip Reveal marked its
    // component as completed while the summary was still being generated.
    const isNewSummary = typingState.summary !== summary
    const shouldAnimate = !isCompleted || isNewSummary || typingState.forceTyping
    const typedCount = isNewSummary ? 0 : typingState.count

    useEffect(() => {
        if (isGenerating || !isActive || !shouldAnimate) return

        const text = summary ?? ""
        let index = 0

        const timer = setInterval(() => {
            index += 1
            const isFinished = index >= text.length
            setTypingState({
                summary: text,
                count: Math.min(index, text.length),
                forceTyping: !isFinished,
            })

            if (isFinished) {
                clearInterval(timer)
                onComplete()
            }
        }, 15)

        return () => clearInterval(timer)
    }, [isActive, isCompleted, isGenerating, summary, shouldAnimate, onComplete])

    const displayedTypedCount = isGenerating
        ? 0
        : isCompleted && !shouldAnimate
          ? summary.length
          : typedCount
    const typed = (summary ?? "").slice(0, displayedTypedCount)
    const isTyping = !isGenerating && shouldAnimate && displayedTypedCount < summary.length

    return (
        <Flex direction="column" align="center" gap={6} maxW="800px" minH={{ base: "21.4rem", md: "0rem" }}
            style={{
                opacity: isActive ? 1 : 0,
                transition: "opacity 0.5s ease-out",
            }}>
            {isGenerating ? (
                <Flex
                    direction="column"
                    align="center"
                    justify="center"
                    gap={4}
                    minH={{ base: "21.4rem", md: "16rem" }}
                    w="full"
                >
                    <Spinner size="lg" color="fg.default" animationDuration="0.5s" />
                    <Text color="fg.muted" textAlign="center" className="shimmer-text" fontSize="md">
                        Generating summary...
                    </Text>
                </Flex>
            ) : (
                <>
                    <Text
                        color="fg.muted"
                        fontSize="lg"
                        lineHeight="1.7"
                        textAlign="center"
                        whiteSpace="pre-wrap"
                    >
                        {typed || (!summary ? "A summary isn't available for this era." : "")}
                        {isTyping && (
                            <Box
                                as="span"
                                display="inline-block"
                                w="2px"
                                h="1em"
                                ml="1px"
                                bg="currentColor"
                                verticalAlign="text-bottom"
                                animation="blink 1s step-end infinite"
                                css={{
                                    "@keyframes blink": {
                                        "0%, 100%": { opacity: 1 },
                                        "50%": { opacity: 0 },
                                    },
                                }}
                            />
                        )}
                    </Text>

                    {onBack && typed && (
                        <Box
                            style={{
                                opacity: isTyping ? 0 : 1,
                                transform: isTyping ? "translateY(6px)" : "translateY(0)",
                                transition: "opacity 1s ease-out, transform 0.5s ease-out",
                                pointerEvents: isTyping ? "none" : "auto",
                            }}
                        >
                            <Button
                                variant="outline"
                                onClick={onBack}
                                borderRadius="full"
                                borderWidth="2px"
                                borderColor="fg.muted"
                                fontSize="md"
                                _hover={{ _dark: { bg: "brand.dark_blue" } }}
                            >
                                Continue
                            </Button>
                        </Box>
                    )}
                </>
            )}
        </Flex>
    )
}

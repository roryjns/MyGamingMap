
import { Box, Button, Flex, Text } from "@chakra-ui/react"
import { useEffect, useState } from "react"

type SummaryProps = {
    summary: string
    isActive: boolean
    isCompleted: boolean
    onComplete: () => void
    onBack?: () => void
}

export function Summary({
    summary,
    isActive,
    isCompleted,
    onComplete,
    onBack,
}: SummaryProps) {
    const [typedCount, setTypedCount] = useState(
        isCompleted ? summary.length : 0
    )

    useEffect(() => {
        if (!isActive) {
            setTypedCount(0)
            return
        }

        const text = summary ?? ""

        if (isCompleted) {
            setTypedCount(text.length)
            return
        }

        setTypedCount(0)

        let index = 0

        const timer = setInterval(() => {
            index += 1
            setTypedCount(index)

            if (index >= text.length) {
                clearInterval(timer)
                onComplete()
            }
        }, 15)

        return () => clearInterval(timer)
    }, [isActive, isCompleted, summary, onComplete])

    const typed = (summary ?? "").slice(0, typedCount)
    const isTyping = !isCompleted && typedCount < summary.length

    return (
        <Flex direction="column" align="center" gap={6} maxW="800px" minH={{ base: "21.4rem", md: "0rem" }}
            style={{
                opacity: isActive ? 1 : 0,
                transition: "opacity 0.5s ease-out",
            }}>
            <Text
                color="fg.muted"
                fontSize="lg"
                lineHeight="1.7"
                textAlign="center"
                whiteSpace="pre-wrap"

            >
                {typed}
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
        </Flex>
    )
}

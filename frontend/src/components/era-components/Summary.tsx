import { Box, Text } from "@chakra-ui/react"
import { useEffect, useState } from "react"

type SummaryProps = {
    summary: string
    isActive: boolean
    color?: string
}

export function Summary({ summary, isActive }: SummaryProps) {
    const [typedCount, setTypedCount] = useState(0)

    useEffect(() => {
        if (!isActive) {
            setTypedCount(0)
            return
        }

        // Reset to 0 before typing so re-entering replays the animation.
        setTypedCount(0)

        const text = summary ?? ""
        let index = 0

        const timer = setInterval(() => {
            index += 1
            setTypedCount(index)
            if (index >= text.length) clearInterval(timer)
        }, 20) // ~10ms per char = 100 chars/sec

        return () => clearInterval(timer)
    }, [isActive, summary])

    const typed = (summary ?? "").slice(0, typedCount)
    const isTyping = typedCount < (summary?.length ?? 0)

    return (
        <Box maxW="800px">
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
        </Box>
    )
}
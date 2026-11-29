import { Text, Box, Heading } from "@chakra-ui/react"

export function HallOfFame() {
    return (
        <Box>
            <Box mb="12" textAlign="center">
                <Heading className="page-title">Hall Of Fame</Heading>
                <Text className="page-subtitle">The games that define you.</Text>
            </Box>
        </Box>
    )
}
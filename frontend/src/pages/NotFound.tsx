
import { Box, Heading, Text, Button, Flex } from "@chakra-ui/react"
import { useNavigate } from "react-router-dom"

export default function NotFound() {
    const navigate = useNavigate()

    return (
        <Box
            flex="1"
            w="full"
            display="flex"
            alignItems="center"
            justifyContent="center"
            textAlign="center"
        >
            <Flex direction="column" align="center" gap="4">
                <Heading
                    className="page-title"
                    fontSize={{ base: "5xl", md: "7xl" }}
                >
                    404
                </Heading>

                <Heading size="xl">
                    Lost your way?
                </Heading>

                <Text color="fg.muted" maxW="400px">
                    Looks like this page doesn't exist.
                </Text>

                <Button
                    onClick={() => navigate("/")}
                    variant="outline"
                    borderRadius="full"
                    borderWidth="2px"
                    borderColor="fg.muted"
                    fontSize="md"
                    _hover={{
                        _dark: { bg: "brand.dark_blue" }
                    }}>
                    Back to MyGamingMap
                </Button>
            </Flex>
        </Box>
    )
}
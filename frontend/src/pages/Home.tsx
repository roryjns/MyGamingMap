
import { useState } from "react"
import type {
    ChangeEventHandler,
    FormEventHandler,
    ReactNode,
} from "react"
import {
    Field,
    Group,
    Input,
    Flex,
    IconButton,
    Text,
    Heading,
    Box,
    SimpleGrid,
    Link,
} from "@chakra-ui/react"
import { LuSearch } from "react-icons/lu"
import { InfoTip } from "../components/ui/toggle-tip"
import BrandLogo from "../components/ui/BrandLogo"

type HomeProps = {
    searchError: string
    onUsernameInput: () => void
    onSearch: (username: string) => void
}

function ScrollSection({
    children,
    separated = false,
    maxW = "1000px",
}: {
    children: ReactNode
    separated?: boolean
    maxW?: string
}) {
    return (
        <Box
            as="section"
            minH="100%"
            scrollSnapAlign="start"
            scrollSnapStop="always"
            display="flex"
            flexDirection="column"
            alignItems="center"
            px={{ base: 4, md: 8 }}
            py={{ base: 6, md: 10 }}
            borderTopWidth={separated ? "1px" : "0"}
            borderColor="border.subtle"
        >
            <Box
                w="100%"
                maxW={maxW}
                my="auto"
            >
                {children}
            </Box>
        </Box>
    )
}

function PreviewPlaceholder({ label }: { label: string }) {
    return (
        <Box
            w="100%"
            aspectRatio="16 / 9"
            bg="bg"
            borderRadius="xl"
            overflow="hidden"
            borderWidth="1px"
            borderColor="bg.muted"
            display="flex"
            alignItems="center"
            justifyContent="center"
        >
            <Text color="fg.muted" fontSize="md">
                {label} screenshot / GIF
            </Text>
        </Box>
    )
}

export default function Home({
    searchError,
    onUsernameInput,
    onSearch,
}: HomeProps) {
    const [username, setUsername] = useState("")

    const handleUsernameChange: ChangeEventHandler<HTMLInputElement> = (event) => {
        const sanitised = event.target.value
            .replace(/[^a-zA-Z0-9_-]/g, "")
            .slice(0, 16)

        setUsername(sanitised)
        onUsernameInput()
    }

    const handleSubmit: FormEventHandler<HTMLFormElement> = (event) => {
        event.preventDefault()
        onSearch(username)
    }

    return (
        <Flex
            flex="1"
            minH="0"
            w="100%"
            minW="0"
            direction="column"
        >
            {/* Vertically snapping page sections */}
            <Box
                flex="1"
                minH="0"
                w="100%"
                overflowY="auto"
                scrollSnapType="y mandatory"
                overscrollBehaviorY="contain"
                css={{
                    WebkitOverflowScrolling: "touch",
                }}
                aria-label="Homepage sections"
                tabIndex={0}
            >
                {/* SECTION 1: Introduction and search */}
                <ScrollSection>
                    <Box
                        textAlign="center"
                        w="90%"
                        maxW="800px"
                        mx="auto"
                    >
                        <BrandLogo as="h1" size="hero" />

                        <Text
                            className="page-subtitle"
                            fontSize={{ base: "md", md: "lg" }}
                            lineHeight="1.7"
                            mt={5}
                            px={{ base: 1, sm: 2 }}
                        >
                            Turn your gaming history into an interactive journey through the
                            games, eras and experiences that have shaped your time on PlayStation.
                        </Text>

                        {/* Search */}
                        <Box
                            w="100%"
                            mt={5}
                        >
                            <form onSubmit={handleSubmit} style={{ width: "100%" }}>
                                <Field.Root
                                    required
                                    w="100%"
                                    maxW="350px"
                                    mx="auto"
                                    invalid={!!searchError}
                                >
                                    <Group attached w="100%" bg="bg">
                                        <Input
                                            zIndex={1}
                                            fontSize="md"
                                            placeholder="Enter a PSN username"
                                            value={username}
                                            onChange={handleUsernameChange}
                                        />

                                        <IconButton
                                            variant="outline"
                                            aria-label="Search"
                                            type="submit"
                                            disabled={!username.trim()}
                                        >
                                            <LuSearch />
                                        </IconButton>
                                    </Group>

                                    <Field.HelperText
                                        textAlign="center"
                                        fontSize="sm"
                                        mt={2}
                                    >
                                        Account must have gaming history set to public.
                                        <InfoTip>
                                            <Text fontSize="sm" maxW="400px">
                                                If you are the account owner: <br />
                                                1. Go to Settings on your PlayStation. <br />
                                                2. Select Users and Accounts → Privacy. <br />
                                                3. Select "View and Customize Your Privacy Settings". <br />
                                                4. Set "Who can see your gaming history" to "Anyone".
                                            </Text>
                                        </InfoTip>
                                    </Field.HelperText>

                                    <Field.ErrorText textAlign="center" fontSize="sm">
                                        {searchError}
                                    </Field.ErrorText>
                                </Field.Root>
                            </form>
                        </Box>
                    </Box>
                </ScrollSection>

                {/* SECTION 2: IGDB integration */}
                <ScrollSection separated>
                    <Box
                        textAlign="center"
                        width="90%"
                        maxW="750px"
                        mx="auto"
                    >
                        <Heading
                            className="page-title"
                            fontSize={{ base: "2xl", md: "3xl" }}
                            lineHeight="1.25"
                            mx="auto"
                        >
                            Your{" "}
                            <Box as="span" color="brand.blue">
                                PlayStation
                            </Box>{" "}
                            data, enriched with{" "}
                            <Link
                                href="https://www.igdb.com/"
                                target="_blank"
                                rel="noopener noreferrer"
                                color="brand.purple"
                                textDecoration="none"
                                _hover={{ textDecoration: "underline" }}
                            >
                                IGDB
                            </Link>.
                        </Heading>

                        <Text
                            className="page-subtitle"
                            color="fg.muted"
                            fontSize={{ base: "md", md: "lg" }}
                            mt={3}
                            lineHeight="1.7"
                            mx="auto"
                        >
                            Your PlayStation history provides the foundation.
                            IGDB adds artwork and detailed game information,
                            turning your statistics into a richer picture
                            of your gaming history.
                        </Text>
                    </Box>

                    <SimpleGrid
                        columns={{ base: 1, md: 3 }}
                        gap={{ base: 5, md: 10 }}
                        mt={{ base: 7, md: 10 }}
                        maxW="950px"
                        width="90%"
                        mx="auto"
                    >
                        <Box textAlign="center">
                            <Heading size="lg">
                                Recognise every game
                            </Heading>

                            <Text
                                color="fg.muted"
                                fontSize="md"
                                mt={2}
                                lineHeight="1.7"
                            >
                                Cover artwork and detailed game information
                                bring your library to life.
                            </Text>
                        </Box>

                        <Box textAlign="center">
                            <Heading size="lg">
                                Discover connections
                            </Heading>

                            <Text
                                color="fg.muted"
                                fontSize="md"
                                mt={2}
                                lineHeight="1.7"
                            >
                                Explore your favourite developers, publishers,
                                franchises and genres.
                            </Text>
                        </Box>

                        <Box textAlign="center">
                            <Heading size="lg">
                                Put games in context
                            </Heading>

                            <Text
                                color="fg.muted"
                                fontSize="md"
                                mt={2}
                                lineHeight="1.7"
                            >
                                Explore release years and discover how
                                your gaming tastes have evolved.
                            </Text>
                        </Box>
                    </SimpleGrid>
                </ScrollSection>

                {/* SECTION 3: Gaming Map */}
                <ScrollSection separated maxW="1200px">
                    <Box
                        display="grid"
                        gridTemplateColumns={{
                            base: "1fr",
                            lg: "minmax(0, 0.85fr) minmax(0, 2fr)",
                        }}
                        gridTemplateAreas={{
                            base: '"copy" "preview"',
                            lg: '"copy preview"',
                        }}
                        alignItems="center"
                        gap={{ base: 5, lg: 12 }}
                    >
                        <Box gridArea="copy" textAlign={{ base: "center", lg: "left" }}>
                            <Heading
                                className="page-title"
                                fontSize={{ base: "2xl", md: "3xl" }}
                                lineHeight="1.25"
                            >
                                Your gaming journey.
                            </Heading>

                            <Text
                                color="fg.muted"
                                fontSize={{ base: "md", md: "lg" }}
                                lineHeight="1.7"
                                mt={4}
                            >
                                Explore your gaming eras, see how your habits changed
                                and discover the games that defined each period.
                            </Text>
                        </Box>

                        <Box gridArea="preview">
                            <PreviewPlaceholder label="Gaming Map" />
                        </Box>
                    </Box>
                </ScrollSection>

                {/* SECTION 4: Hall of Fame */}
                <ScrollSection separated maxW="1200px">
                    <Box
                        display="grid"
                        gridTemplateColumns={{
                            base: "1fr",
                            lg: "minmax(0, 2fr) minmax(0, 0.85fr)",
                        }}
                        gridTemplateAreas={{
                            base: '"copy" "preview"',
                            lg: '"preview copy"',
                        }}
                        alignItems="center"
                        gap={{ base: 5, lg: 12 }}
                    >
                        <Box gridArea="copy" textAlign={{ base: "center", lg: "left" }}>
                            <Heading
                                className="page-title"
                                fontSize={{ base: "2xl", md: "3xl" }}
                                lineHeight="1.25"
                            >
                                Your gaming legacy.
                            </Heading>

                            <Text
                                color="fg.muted"
                                fontSize={{ base: "md", md: "lg" }}
                                lineHeight="1.7"
                                mt={4}
                            >
                                Discover your biggest time investments, most-played games
                                and the developers, publishers and franchises behind them.
                            </Text>
                        </Box>

                        <Box gridArea="preview">
                            <PreviewPlaceholder label="Hall of Fame" />
                        </Box>
                    </Box>
                </ScrollSection>

                {/* SECTION 5: Tier List */}
                <ScrollSection separated maxW="1200px">
                    <Box
                        display="grid"
                        gridTemplateColumns={{
                            base: "1fr",
                            lg: "minmax(0, 0.85fr) minmax(0, 2fr)",
                        }}
                        gridTemplateAreas={{
                            base: '"copy" "preview"',
                            lg: '"copy preview"',
                        }}
                        alignItems="center"
                        gap={{ base: 5, lg: 12 }}
                    >
                        <Box gridArea="copy" textAlign={{ base: "center", lg: "left" }}>
                            <Heading
                                className="page-title"
                                fontSize={{ base: "2xl", md: "3xl" }}
                                lineHeight="1.25"
                            >
                                Your personal rankings.
                            </Heading>

                            <Text
                                color="fg.muted"
                                fontSize={{ base: "md", md: "lg" }}
                                lineHeight="1.7"
                                mt={4}
                            >
                                See how your games stack up against each other,
                                ranked into tiers based on the time you've spent playing them.
                            </Text>
                        </Box>

                        <Box gridArea="preview">
                            <PreviewPlaceholder label="Tier List" />
                        </Box>
                    </Box>
                </ScrollSection>
            </Box>
        </Flex>
    )
}
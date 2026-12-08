
import {
    Button, Flex, Heading, Text, Box, Carousel, IconButton, Spinner,
    useBreakpointValue,
} from "@chakra-ui/react"
import { lazy, Suspense, useEffect, useLayoutEffect, useRef, useState } from "react"
import type { Era, EraComponent } from "../../types/analytics"
import { LuArrowLeft, LuArrowRight } from "react-icons/lu"
import { Countdown } from "../era-components/Countdown"
import { Callout } from "../era-components/Callout"
import { Grid } from "../era-components/Grid"
import { Drought } from "../era-components/Drought"
import { Timeline } from "../era-components/Timeline"
import { Quiz } from "../era-components/Quiz"
import { Summary } from "../era-components/Summary"
import { useComponentProgress } from "../../hooks/useComponentProgress"

const LazyBarChart = lazy(() =>
    import("../era-components/BarChart").then(({ BarChart }) => ({
        default: BarChart,
    }))
)

const LazyDonutChart = lazy(() =>
    import("../era-components/DonutChart").then(({ DonutChart }) => ({
        default: DonutChart,
    }))
)

type EraViewProps = {
    era: Era
    eraIndex: number
    totalEras: number
    color?: string
    onBack: () => void
    onComplete?: () => void
    componentProgress: ReturnType<typeof useComponentProgress>
}

export function EraView({
    era,
    eraIndex,
    totalEras,
    color = "brand.yellow",
    onBack,
    onComplete,
    componentProgress,
}: EraViewProps) {
    const { isCompleted, markComplete, isUnlocked, getData, saveData } =
        componentProgress

    const isMobile = useBreakpointValue({ base: true, md: false })
    const itemGroupRef = useRef<HTMLDivElement>(null)

    const [currentComponentIndex, setCurrentComponentIndex] = useState(
        () => getData<number>(era.start, -1) ?? 0
    )
    const pendingComponentIndex = useRef<number | null>(null)
    const activationFrame = useRef<number | null>(null)
    const [isMounted, setIsMounted] = useState(false)
    const [showCarousel, setShowCarousel] = useState(false)
    const [contentHeight, setContentHeight] = useState<number>()

    const currentComponent = era.components[currentComponentIndex]
    const isOnSummary = currentComponent?.type === "summary"

    const unlockedComponents = era.components
        .map((component, index) => ({ component, index }))
        .filter(({ index }) => isUnlocked(era.start, index))

    const currentPage = unlockedComponents.findIndex(
        ({ index }) => index === currentComponentIndex
    )

    const canGoNext = currentPage < unlockedComponents.length - 1

    const handleBack = () => {
        if (isOnSummary) onComplete?.()
        onBack()
    }

    useEffect(() => {
        saveData(era.start, -1, currentComponentIndex)
    }, [era.start, currentComponentIndex, saveData])

    // Scroll to the top when opening an era.
    useEffect(() => {
        window.scrollTo({ top: 0, behavior: "smooth" })
    }, [])

    // Mount the carousel after the initial fade-in.
    useEffect(() => {
        let secondFrame: number | undefined

        const firstFrame = requestAnimationFrame(() => {
            setIsMounted(true)
            secondFrame = requestAnimationFrame(() => setShowCarousel(true))
        })

        return () => {
            cancelAnimationFrame(firstFrame)
            if (secondFrame !== undefined) cancelAnimationFrame(secondFrame)
        }
    }, [])

    // Measure only the active slide to animate the carousel height.
    useLayoutEffect(() => {
        if (!showCarousel) return

        const group = itemGroupRef.current
        const active = group?.querySelector<HTMLElement>(
            `[data-slide-content="${currentComponentIndex}"]`
        )

        if (!active) return

        const measure = () => {
            setContentHeight(active.getBoundingClientRect().height)
        }

        measure()

        const observer = new ResizeObserver(measure)
        observer.observe(active)

        return () => observer.disconnect()
    }, [showCarousel, currentComponentIndex])

    useEffect(() => {
        const group = itemGroupRef.current
        if (!group) return

        const handleScrollEnd = () => {
            const pending = pendingComponentIndex.current

            if (pending === null) return

            if (activationFrame.current !== null) {
                cancelAnimationFrame(activationFrame.current)
                activationFrame.current = null
            }

            pendingComponentIndex.current = null
            setCurrentComponentIndex(pending)
        }

        group.addEventListener("scrollend", handleScrollEnd)

        return () => {
            group.removeEventListener("scrollend", handleScrollEnd)

            if (activationFrame.current !== null) {
                cancelAnimationFrame(activationFrame.current)
                activationFrame.current = null
            }
        }
    }, [showCarousel])

    return (
        <Box
            display="flex"
            flexDirection="column"
            w="full"
            maxW="120rem"
            mx="auto"
            color={color}
            style={{
                opacity: isMounted ? 1 : 0,
                transition: "opacity 0.6s ease-out, transform 0.6s ease-out",
            }}
        >
            <EraHeader
                isMobile={isMobile}
                isMounted={isMounted}
                eraIndex={eraIndex}
                totalEras={totalEras}
                isOnSummary={isOnSummary}
                onBack={handleBack}
            />

            <Box minH="27rem" w="full">
                {era.components.length === 0 ? (
                    <Text textAlign="center" color="fg" fontSize="xl">
                        No components available for this era.
                    </Text>
                ) : showCarousel ? (
                    <Carousel.Root
                        slideCount={unlockedComponents.length}
                        w="full"
                        minW="0"
                        touchAction="pan-x pan-y"
                        onPageChange={({ page }) => {
                            const activeElement = document.activeElement as HTMLElement | null

                            const focusedItem = activeElement?.closest(
                                '[data-scope="carousel"][data-part="item"]'
                            )

                            if (focusedItem) {
                                const focusedIndex = Number(
                                    focusedItem.getAttribute("data-index")
                                )

                                if (focusedIndex !== page) {
                                    activeElement?.blur()
                                }
                            }

                            const selected = unlockedComponents[page]

                            if (!selected) return

                            pendingComponentIndex.current = selected.index

                            // Fallback for touch swipes, where scrollend can fire
                            // before Chakra's onPageChange callback.
                            if (activationFrame.current !== null) {
                                cancelAnimationFrame(activationFrame.current)
                            }

                            const group = itemGroupRef.current

                            if (!group) return

                            let previousScrollLeft = group.scrollLeft
                            let stableFrames = 0
                            let frames = 0

                            const checkScroll = () => {
                                frames++

                                const currentScrollLeft = group.scrollLeft

                                if (
                                    frames > 2 &&
                                    Math.abs(currentScrollLeft - previousScrollLeft) < 0.5
                                ) {
                                    stableFrames++
                                } else {
                                    stableFrames = 0
                                }

                                previousScrollLeft = currentScrollLeft

                                if (stableFrames >= 6) {
                                    const pending = pendingComponentIndex.current

                                    if (pending !== null) {
                                        pendingComponentIndex.current = null
                                        activationFrame.current = null
                                        setCurrentComponentIndex(pending)
                                    }

                                    return
                                }

                                activationFrame.current = requestAnimationFrame(checkScroll)
                            }

                            activationFrame.current = requestAnimationFrame(checkScroll)

                            window.scrollTo({ top: 0, behavior: "smooth" })
                        }}
                    >
                        <Box
                            w="full"
                            position="relative"
                            overflow="hidden"
                            style={{
                                height: contentHeight,
                                transition: "height 0.3s ease",
                            }}
                        >
                            <Carousel.ItemGroup
                                ref={itemGroupRef}
                                w="full"
                                style={{
                                    touchAction: "pan-x pan-y"
                                }}
                            >
                                {unlockedComponents.map(({ component, index }) => {
                                    const isActive = currentComponentIndex === index

                                    return (
                                        <Carousel.Item
                                            key={index}
                                            index={index}
                                            pointerEvents={isActive ? "auto" : "none"}
                                            minW={0}
                                            minH={0}
                                            alignSelf="flex-start"
                                        >
                                            <Box
                                                data-slide-content={index}
                                                inert={!isActive}
                                                aria-hidden={!isActive}
                                            >
                                                <Box textAlign="center">
                                                    <Heading color="fg" className="page-title">
                                                        {component.title || "Era Highlight"}
                                                    </Heading>
                                                    <Text className="page-subtitle">
                                                        {component.description || ""}
                                                    </Text>
                                                </Box>

                                                <Flex
                                                    justify="center"
                                                    w="full"
                                                    minW={0}
                                                    py={4}
                                                    minH={"20rem"}
                                                >
                                                    <ComponentRenderer
                                                        key={`${era.start}-${index}-${isActive ? "active" : "inactive"}`}
                                                        component={component}
                                                        isActive={isActive}
                                                        isCompleted={isCompleted(era.start, index)}
                                                        onComplete={() => markComplete(era.start, index)}
                                                        savedData={getData(era.start, index)}
                                                        onSaveData={(data) => saveData(era.start, index, data)}
                                                        color={color}
                                                        onBack={handleBack}
                                                    />
                                                </Flex>
                                            </Box>
                                        </Carousel.Item>
                                    )
                                })}
                            </Carousel.ItemGroup>
                        </Box>

                        <Carousel.Control justifyContent="center" gap={6}>
                            <Carousel.PrevTrigger asChild>
                                <IconButton size="sm" variant="outline" aria-label="Previous">
                                    <LuArrowLeft />
                                </IconButton>
                            </Carousel.PrevTrigger>

                            <Flex justify="center" gap={2}>
                                {era.components.map((_, index) => {
                                    const locked = index > 0 && !isUnlocked(era.start, index)

                                    return (
                                        <Carousel.Indicator
                                            key={index}
                                            index={index}
                                            disabled={locked}
                                            pointerEvents={locked ? "none" : "auto"}
                                            bg={locked ? "fg.subtle" : "fg"}
                                            _hover={{
                                                bg: !locked ? color : "fg",
                                            }}
                                            _current={{
                                                bg: color,
                                            }}
                                        />
                                    )
                                })}
                            </Flex>

                            <Carousel.NextTrigger asChild>
                                <IconButton
                                    size="sm"
                                    variant="outline"
                                    aria-label="Next"
                                    disabled={!canGoNext}
                                >
                                    <LuArrowRight />
                                </IconButton>
                            </Carousel.NextTrigger>
                        </Carousel.Control>
                    </Carousel.Root>
                ) : null}
            </Box>
        </Box >
    )
}

function EraHeader({
    isMobile,
    isMounted,
    eraIndex,
    totalEras,
    isOnSummary,
    onBack,
}: {
    isMobile: boolean | undefined
    isMounted: boolean
    eraIndex: number
    totalEras: number
    isOnSummary: boolean
    onBack: () => void
}) {
    const backButton = (
        <Button
            variant="outline"
            onClick={onBack}
            borderRadius="full"
            borderWidth="2px"
            borderColor="fg.muted"
            fontSize="md"
            visibility={isOnSummary ? "hidden" : "visible"}
            pointerEvents={isOnSummary ? "none" : "auto"}
            _hover={{ _dark: { bg: "brand.dark_blue" } }}
        >
            ‹ Back to Map
        </Button>
    )

    const eraIndicator = (
        <Flex align="center" justify="center" gap={4}>
            <Box
                w="60px"
                h="3px"
                bg="currentColor"
                borderRadius="full"
                style={{
                    transform: isMounted ? "scaleX(1)" : "scaleX(0.15)",
                    transformOrigin: "right center",
                    transition: "transform 1.5s cubic-bezier(0.2, 0.8, 0.2, 1)",
                }}
            />

            <Text color="fg" fontWeight="bold" whiteSpace="nowrap">
                Era {eraIndex + 1} of {totalEras}
            </Text>

            <Box
                w="60px"
                h="3px"
                bg="currentColor"
                borderRadius="full"
                style={{
                    transform: isMounted ? "scaleX(1)" : "scaleX(0.15)",
                    transformOrigin: "left center",
                    transition: "transform 1.5s cubic-bezier(0.2, 0.8, 0.2, 1)",
                }}
            />
        </Flex>
    )

    return isMobile ? (
        <Flex direction="column" align="flex-start" gap={4} w="full">
            {backButton}
            <Box w="full" mb={4}>
                {eraIndicator}
            </Box>
        </Flex>
    ) : (
        <Box
            display="grid"
            gridTemplateColumns="1fr auto 1fr"
            alignItems="center"
            w="full"
        >
            <Box>
                {backButton}
            </Box>

            {eraIndicator}

            <Box />
        </Box>
    )
}


function ChartLoadingFallback() {
    return (
        <Flex
            w="full"
            minH={{ base: "21.4rem", md: "18rem" }}
            align="center"
            justify="center"
        >
            <Spinner size="lg" />
        </Flex>
    )
}

function ComponentRenderer({
    component,
    isActive,
    isCompleted,
    onComplete,
    savedData,
    onSaveData,
    color,
    onBack,
}: {
    component: EraComponent
    isActive: boolean
    isCompleted: boolean
    onComplete: () => void
    savedData: unknown
    onSaveData: (data: unknown) => void
    color: string
    onBack: () => void
}) {
    const common = { isActive, isCompleted, onComplete, color }

    // Chart libraries are only needed while viewing a chart slide. Inactive
    // slides remain mounted by the carousel, so don't render their lazy charts.
    if (!isActive && (component.type === "bar" || component.type === "donut")) {
        return null
    }

    switch (component.type) {
        case "countdown":
            return <Countdown {...common} entries={component.entries} />

        case "callout":
            return <Callout {...common} entries={component.entries} />

        case "bar":
            return (
                <Suspense fallback={<ChartLoadingFallback />}>
                    <LazyBarChart {...common} entries={component.entries} />
                </Suspense>
            )

        case "donut":
            return (
                <Suspense fallback={<ChartLoadingFallback />}>
                    <LazyDonutChart
                        isActive={isActive}
                        isCompleted={isCompleted}
                        onComplete={onComplete}
                        entries={component.entries}
                    />
                </Suspense>
            )

        case "grid":
            return <Grid {...common} entries={component.entries} />

        case "drought":
            return (
                <Drought
                    {...common}
                    entries={component.entries}
                    durationLabel={component.durationLabel}
                />
            )

        case "timeline":
            return <Timeline {...common} entries={component.entries} />

        case "quiz":
            return (
                <Quiz
                    {...common}
                    question={component.title ?? ""}
                    options={component.options}
                    correctIndex={component.correctIndex}
                    explanation={component.explanation ?? undefined}
                    savedSelectedIndex={savedData as number | undefined}
                    onSaveAnswer={onSaveData}
                />
            )

        case "summary":
            return (
                <Summary
                    summary={component.summary}
                    isActive={isActive}
                    isCompleted={isCompleted}
                    onComplete={onComplete}
                    onBack={onBack}
                />
            )

        default:
            return <Text color="fg">Unsupported era component.</Text>
    }
}
import { Button, Flex, Heading, Text, Box, Carousel, IconButton, useBreakpointValue } from "@chakra-ui/react"
import { useEffect, useLayoutEffect, useRef, useState } from "react"
import type { Era, EraComponent } from "../Map";
import { LuArrowLeft, LuArrowRight } from "react-icons/lu";
import { Countdown } from "../era-components/Countdown"
import { Callout } from "../era-components/Callout";
import { BarChart } from "../era-components/BarChart"
import { DonutChart } from "../era-components/DonutChart";
import { Grid } from "../era-components/Grid";
import { Drought } from "../era-components/Drought";
import { Timeline } from "../era-components/Timeline";
import { Quiz } from "../era-components/Quiz";
import { Summary } from "../era-components/Summary";

export function EraView({
    era,
    eraIndex,
    totalEras,
    color = "brand.yellow",
    onBack
}: {
    era: Era;
    eraIndex: number;
    totalEras: number;
    color?: string;
    onBack: () => void
}) {
    const [currentComponentIndex, setCurrentComponentIndex] = useState(0)
    const isMobile = useBreakpointValue({ base: true, md: false })

    const [isMounted, setIsMounted] = useState(false)
    const [showCarousel, setShowCarousel] = useState(false)

    // refs for height measurement
    const itemGroupRef = useRef<HTMLDivElement>(null)
    const [contentHeight, setContentHeight] = useState<number | undefined>(undefined)

    useEffect(() => {
        window.scrollTo({ top: 0, behavior: "instant" })
    }, [])

    useEffect(() => {
        let raf2 = 0
        const raf1 = requestAnimationFrame(() => {
            raf2 = requestAnimationFrame(() => {
                setIsMounted(true)
                // one more frame so the fade has actually painted before the
                // Carousel does its first measure
                requestAnimationFrame(() => setShowCarousel(true))
            })
        })
        return () => {
            cancelAnimationFrame(raf1)
            cancelAnimationFrame(raf2)
        }
    }, [])

    // Height = active item only. useLayoutEffect so the first paint is correct.
    useLayoutEffect(() => {
        if (!showCarousel) return
        const group = itemGroupRef.current
        if (!group) return

        const measure = () => {
            const active = group.querySelector<HTMLElement>(
                `[data-slide-content="${currentComponentIndex}"]`
            )

            if (active) setContentHeight(active.offsetHeight)
        }

        measure()

        const ro = new ResizeObserver(measure)
        group
            .querySelectorAll<HTMLElement>("[data-slide-content]")
            .forEach((el) => ro.observe(el))

        return () => ro.disconnect()
    }, [showCarousel, currentComponentIndex])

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
            <Box w="full">
                {isMobile ? (
                    // --- PORTRAIT LAYOUT ---
                    <Flex direction="column" align="flex-start" gap={4} w="100%">
                        {/* Back Button (Top Left) */}
                        <Button
                            variant="outline"
                            onClick={onBack}
                            borderRadius="full"
                            borderWidth="2px"
                            borderColor="fg.muted"
                            fontSize="md"
                            _hover={{ _dark: { bg: "brand.dark_blue" } }}
                        >
                            ‹ Back to Map
                        </Button>

                        {/* Era X of Y (Centered below button) */}
                        <Flex align="center" justify="center" gap={4} w="100%" mb={4}>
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
                            <Text color="fg" fontWeight="bold" whiteSpace="nowrap">Era {eraIndex + 1} of {totalEras}</Text>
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
                    </Flex>
                ) : (
                    // --- LANDSCAPE LAYOUT ---
                    <Box
                        display="grid"
                        gridTemplateColumns="1fr auto 1fr"
                        alignItems="center"
                        width="100%"
                    >
                        {/* Left Column: Back Button */}
                        <Box>
                            <Button
                                variant="outline"
                                onClick={onBack}
                                borderRadius="full"
                                borderWidth="2px"
                                borderColor="fg.muted"
                                fontSize="md"
                                _hover={{ _dark: { bg: "brand.dark_blue" } }}
                            >
                                ‹ Back to Map
                            </Button>
                        </Box>

                        {/* Center Column: Era X of Y */}
                        <Flex align="center" gap={4}>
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
                            <Text color="fg" fontWeight="bold" whiteSpace="nowrap">Era {eraIndex + 1} of {totalEras}</Text>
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

                        {/* Right Column: Empty (1fr) to balance the left column */}
                        <Box />
                    </Box>
                )}
            </Box>

            {/* Main Content Area */}
            {showCarousel ? (
                <Carousel.Root
                    slideCount={era.components.length}
                    onPageChange={(e) => {
                        setCurrentComponentIndex(e.page)
                        // Drop focus from any element in the now-hidden previous slide.
                        if (document.activeElement instanceof HTMLElement) {
                            document.activeElement.blur()
                        }
                        window.scrollTo({ top: 0, behavior: "smooth" })
                    }}
                    w="full"
                    minW="0"
                >
                    <Box ref={itemGroupRef} w="full"
                        position="relative"
                        overflow="hidden"
                        style={{
                            height: contentHeight,
                            transition: "height 0.3s ease",
                        }}>
                        <Carousel.ItemGroup w="full" position="absolute" top={0} left={0}>
                            {era.components.map((component, index) => {
                                const isActive = currentComponentIndex === index
                                return (
                                    <Carousel.Item
                                        key={index}
                                        index={index}
                                        pointerEvents={isActive ? "auto" : "none"}
                                        minW={0}
                                        minH={0}
                                        alignSelf="flex-start"        // ← don't stretch to the tallest sibling
                                    >
                                        <Box data-slide-content={index}>
                                            <Box mb="0" textAlign="center">
                                                <Heading color="fg" className="page-title">{component.title || "Era Highlight"}</Heading>
                                                <Text className="page-subtitle">{component.description || ""}</Text>
                                            </Box>
                                            <Flex justifyContent="center" w="100%" minW="0" overflow="hidden" py={4} minH="20rem">
                                                <ComponentRenderer component={component} isActive={isActive} color={color} />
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

                        <Carousel.Indicators />

                        <Carousel.NextTrigger asChild>
                            <IconButton size="sm" variant="outline" aria-label="Next">
                                <LuArrowRight />
                            </IconButton>
                        </Carousel.NextTrigger>
                    </Carousel.Control>
                </Carousel.Root>
            ) : (
                <Box textAlign="center" mt={20}>
                    <Text color="fg.muted">No components to display for this era.</Text>
                </Box>
            )}
        </Box>
    )
}

function ComponentRenderer({ component, isActive, color }: { component: EraComponent; isActive: boolean, color: string }) {
    switch (component.type) {
        case "countdown":
            return <Countdown entries={component.entries} isActive={isActive} color={color} />
        case "callout":
            return <Callout entries={component.entries} isActive={isActive} color={color} />
        case "bar":
            return <BarChart entries={component.entries} isActive={isActive} color={color} />
        case "donut":
            return <DonutChart entries={component.entries} isActive={isActive} />
        case "grid":
            return <Grid entries={component.entries} isActive={isActive} color={color} />
        case "drought":
            return <Drought
                entries={component.entries}
                durationLabel={(component as any).durationLabel ?? ""}
                isActive={isActive}
                color={color}
            />
        case "timeline":
            return <Timeline entries={component.entries} isActive={isActive} color={color} />
        case "quiz":
            return (
                <Quiz
                    question={component.title}
                    options={(component as any).options ?? []}
                    correctIndex={(component as any).correctIndex ?? 0}
                    explanation={(component as any).explanation ?? undefined}
                    isActive={isActive}
                    color={color}
                />
            )
        case "summary":
            return (
                <Summary
                    summary={(component as any).summary ?? ""}
                    isActive={isActive}
                    color={color}
                />
            )
        default:
            return <Text color="fg">Unknown component type: {component.type}</Text>
    }
}
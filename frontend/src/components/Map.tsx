import { Box, Button, Heading, Text, useBreakpointValue } from "@chakra-ui/react"
import { useEffect, useLayoutEffect, useMemo, useRef, useState } from "react"
import { EraView } from "./ui/EraView"
import { useComponentProgress } from "../hooks/useComponentProgress"
import type { Era } from "../types/analytics"

type MapProps = {
    eras?: Era[]
    isCompleted: (start: string) => boolean
    markComplete: (start: string) => void
    completeAll: () => void
    isUnlocked: (start: string, index: number) => boolean
    componentProgress: ReturnType<typeof useComponentProgress>
}

type Node = {
    era: Era
    x: number
    y: number
    radius: number
    color: string
}

const VIEWBOX_WIDTH_LANDSCAPE = 2000
const VIEWBOX_WIDTH_PORTRAIT = 400
const SPACING = 250

const FLOAT_AMPLITUDE = 5
const FLOAT_SPEED = 0.6

const RANK_COLORS = [
    "brand.red",
    "brand.orange",
    "brand.yellow",
    "brand.purple",
    "pink.400",
    "brand.blue",
    "brand.green",
    "gray.400",
] as const

function buildMap(
    eras: Era[],
    isLandscape: boolean,
    isUnlocked: (start: string, index: number) => boolean
) {
    const unlockedEras = eras.filter((era, i) => isUnlocked(era.start, i))

    if (unlockedEras.length === 0) {
        return { nodes: [] as Node[], viewBoxWidth: 0, viewBoxHeight: 0 }
    }

    const sortedByMonths = [...eras].sort((a, b) => a.gamesPerMonth - b.gamesPerMonth)
    const rankByStart = new globalThis.Map<string, number>()
    sortedByMonths.forEach((era, i) => rankByStart.set(era.start, i))

    const total = unlockedEras.length
    const maxMonths = Math.max(...eras.map((era) => era.gamesPerMonth))

    const minRadius = 50
    const maxRadius = 80

    const viewBoxWidth = isLandscape ? VIEWBOX_WIDTH_LANDSCAPE : VIEWBOX_WIDTH_PORTRAIT
    const padding = isLandscape ? 100 : 250

    const viewBoxHeight = isLandscape
        ? 2 * (maxRadius * 2) + padding * 2
        : padding * 2 + SPACING * (total - 1)

    const chainWidth = SPACING * (total - 1)
    const chainStart = isLandscape ? (viewBoxWidth - chainWidth) / 2 : padding
    const secondaryCentre = isLandscape ? viewBoxHeight / 2 : viewBoxWidth / 2
    const amplitude = isLandscape ? viewBoxHeight * 0.2 : viewBoxWidth * 0.15

    const nodes: Node[] = unlockedEras.map((era, i) => {
        const originalIndex = eras.indexOf(era)
        const t = maxMonths > 0 ? era.gamesPerMonth / maxMonths : 0
        const radius = minRadius + (maxRadius - minRadius) * t

        const primaryPos = chainStart + i * SPACING
        const secondaryPos = secondaryCentre + Math.sin(originalIndex * 1.1) * amplitude

        const x = isLandscape ? primaryPos : secondaryPos
        const y = isLandscape ? secondaryPos : primaryPos

        const rank = rankByStart.get(era.start) ?? 0
        const color = RANK_COLORS[Math.min(rank, RANK_COLORS.length - 1)]

        return { era, x, y, radius, color }
    })

    return { nodes, viewBoxWidth, viewBoxHeight }
}

function buildEdgePath(
    a: { x: number; y: number; radius: number },
    b: { x: number; y: number; radius: number },
    index: number
): string {
    const dx = b.x - a.x
    const dy = b.y - a.y
    const mx = (a.x + b.x) / 2
    const my = (a.y + b.y) / 2

    const len = Math.hypot(dx, dy) || 1
    const nx = -dy / len
    const ny = dx / len

    const bow = 50
    const dir = index % 2 === 0 ? 1 : -1
    const cx = mx + nx * bow * dir
    const cy = my + ny * bow * dir

    const tStart = a.radius / len
    const tEnd = 1 - b.radius / len

    const sx = a.x + dx * tStart
    const sy = a.y + dy * tStart
    const ex = a.x + dx * tEnd
    const ey = a.y + dy * tEnd

    return `M ${sx} ${sy} Q ${cx} ${cy} ${ex} ${ey}`
}

function getFloatingOffset(index: number, time: number) {
    return {
        x: Math.sin(time * FLOAT_SPEED + index * 1.5) * FLOAT_AMPLITUDE,
        y: Math.cos(time * FLOAT_SPEED * 0.8 + index * 2.3) * FLOAT_AMPLITUDE,
    }
}

export function Map({
    eras = [],
    isCompleted,
    markComplete,
    completeAll,
    isUnlocked,
    componentProgress,
}: MapProps) {
    const {
        markComplete: markComponentComplete,
        saveData: saveComponentData,
    } = componentProgress
    const isLandscape = useBreakpointValue({ base: false, md: true }) ?? false

    const [mapVisible, setMapVisible] = useState(false)
    const [newlyCompletedEra, setNewlyCompletedEra] = useState<string | null>(null)
    const [newlyUnlockedEra, setNewlyUnlockedEra] = useState<string | null>(null)
    const [labelAnimation, setLabelAnimation] = useState(false)
    const [edgeAnimation, setEdgeAnimation] = useState(false)
    const [stampAnimation, setStampAnimation] = useState(false)
    const [selectedEra, setSelectedEra] = useState<{ index: number; x: number; y: number } | null>(null)
    const [isZooming, setIsZooming] = useState(false)

    const pushedRef = useRef(false)
    const wasInEraView = useRef(false)

    const boxRefs = useRef<(HTMLButtonElement | null)[]>([])
    const edgeRefs = useRef<(SVGPathElement | null)[]>([])
    const animatedEdgeRefs = useRef<(SVGPathElement | null)[]>([])
    const svgRef = useRef<SVGSVGElement>(null)
    const containerRef = useRef<HTMLDivElement>(null)
    const MAP_VIEW_KEY = "mygamingmap-map-view"

    const { nodes, viewBoxWidth, viewBoxHeight } = useMemo(
        () => buildMap(eras, isLandscape, isUnlocked),
        [eras, isLandscape, isUnlocked]
    )

    const [zoomTransform, setZoomTransform] = useState(
        "matrix(1, 0, 0, 1, 0, 0)"
    )

    const handleCompleteAll = () => {
        setMapVisible(false)

        window.setTimeout(() => {
            completeAll()

            eras.forEach((era) => {
                era.components.forEach((component, index) => {
                    // A skipped quiz should reveal its answer, not retain an old
                    // wrong answer from a previous partial map session.
                    if (component.type === "quiz")
                        saveComponentData(era.start, index, null)

                    markComponentComplete(era.start, index)
                })
            })

            setMapVisible(true)
        }, 500)
    }

    // Cache static edge geometry. The RAF loop updates the live SVG paths
    // directly as the nodes float.
    const edgePaths = useMemo(
        () => nodes.slice(0, -1).map((node, i) =>
            buildEdgePath(node, nodes[i + 1], i)
        ),
        [nodes]
    )

    // Evaluate completion and unlock predicates once per render dependency change.
    const completedStates = useMemo(
        () => nodes.map((node) => isCompleted(node.era.start)),
        [nodes, isCompleted]
    )

    const unlockedStates = useMemo(
        () => nodes.map((node, i) => isUnlocked(node.era.start, i)),
        [nodes, isUnlocked]
    )

    // Fade the map in on initial display and every time the map view is restored.
    // Fade the map in on initial display and whenever returning from an era.
    useLayoutEffect(() => {
        if (selectedEra) return

        let secondRaf = 0

        const firstRaf = requestAnimationFrame(() => {
            secondRaf = requestAnimationFrame(() => {
                setMapVisible(true)
            })
        })

        return () => {
            cancelAnimationFrame(firstRaf)
            cancelAnimationFrame(secondRaf)
        }
    }, [selectedEra])

    useEffect(() => {
        if (selectedEra && !pushedRef.current) {
            history.pushState({ eraView: true }, "")
            pushedRef.current = true
        }
    }, [selectedEra])

    useEffect(() => {
        const onPop = () => {
            if (pushedRef.current) {
                pushedRef.current = false
                sessionStorage.removeItem(MAP_VIEW_KEY)

                // Ensure the map mounts hidden when returning from an era.
                setMapVisible(false)
                setSelectedEra(null)
                setIsZooming(false)

                requestAnimationFrame(() => {
                    requestAnimationFrame(() => {
                        setMapVisible(true)
                    })
                })
            }
        }

        window.addEventListener("popstate", onPop)
        return () => window.removeEventListener("popstate", onPop)
    }, [])

    const closeEra = () => {
        if (pushedRef.current) {
            history.back()
        } else {
            sessionStorage.removeItem(MAP_VIEW_KEY)
            setMapVisible(false)
            setSelectedEra(null)
            setIsZooming(false)

            requestAnimationFrame(() => {
                requestAnimationFrame(() => {
                    setMapVisible(true)
                })
            })
        }
    }

    useEffect(() => {
        if (selectedEra) {
            wasInEraView.current = true
        } else if (wasInEraView.current) {
            wasInEraView.current = false

            if (newlyCompletedEra) {
                requestAnimationFrame(() => setLabelAnimation(true))
            }
        }
    }, [selectedEra, newlyCompletedEra])

    useEffect(() => {
        if (!labelAnimation) return

        const timeout = window.setTimeout(() => {
            setLabelAnimation(false)
            setEdgeAnimation(true)
        }, 800)

        return () => window.clearTimeout(timeout)
    }, [labelAnimation])

    useEffect(() => {
        if (!stampAnimation) return

        const timeout = window.setTimeout(() => {
            setStampAnimation(false)
            setEdgeAnimation(false)
            setNewlyCompletedEra(null)
            setNewlyUnlockedEra(null)
        }, 1500)

        return () => window.clearTimeout(timeout)
    }, [stampAnimation])

    const handleNodeClick = (index: number, x: number, y: number) => {
        sessionStorage.setItem(MAP_VIEW_KEY, String(index))
        const svg = svgRef.current
        const container = containerRef.current

        if (!svg || !container) return

        const ctm = svg.getScreenCTM()
        if (!ctm) return

        const node = new DOMPoint(x, y)
            .matrixTransform(ctm)

        const rect = container.getBoundingClientRect()

        const visibleTop = Math.max(0, rect.top)
        const visibleBottom = Math.min(window.innerHeight, rect.bottom)

        const centreX = rect.left + rect.width / 2
        const centreY = (visibleTop + visibleBottom) / 2

        const zoom = 1.7

        const dx = centreX - node.x
        const dy = centreY - node.y

        const tx = dx / ctm.a
        const ty = dy / ctm.d

        const translateX = x * (1 - zoom) + tx
        const translateY = y * (1 - zoom) + ty

        // Store the destination once, rather than recalculating during renders.
        setZoomTransform(
            `matrix(${zoom}, 0, 0, ${zoom}, ${translateX}, ${translateY})`
        )

        setSelectedEra({ index, x: x, y: y })
        setIsZooming(true)

        window.setTimeout(() => setIsZooming(false), 1500)
    }

    useEffect(() => {
        if (!edgeAnimation || !newlyUnlockedEra) return

        const index = nodes.findIndex((node) => node.era.start === newlyUnlockedEra) - 1

        if (index < 0) {
            const stampFrame = requestAnimationFrame(() => setStampAnimation(true))
            return () => cancelAnimationFrame(stampFrame)
        }

        const path = animatedEdgeRefs.current[index]

        if (!path) {
            const stampFrame = requestAnimationFrame(() => setStampAnimation(true))
            return () => cancelAnimationFrame(stampFrame)
        }

        const duration = 1200
        const length = path.getTotalLength()
        const start = performance.now()

        path.style.strokeDasharray = `${length}`
        path.style.strokeDashoffset = `${length}`

        let raf = 0

        const animate = (now: number) => {
            const progress = Math.min((now - start) / duration, 1)
            const eased = 1 - Math.pow(1 - progress, 3)
            path.style.strokeDashoffset = `${length * (1 - eased)}`

            if (progress < 0.50) {
                raf = requestAnimationFrame(animate)
            } else {
                setStampAnimation(true)
            }
        }

        raf = requestAnimationFrame(animate)
        return () => cancelAnimationFrame(raf)
    }, [edgeAnimation, newlyUnlockedEra, nodes])

    // Float nodes and redraw their connecting edges. The loop is stopped while
    // an era is open, then restarted when the map is shown again.
    useEffect(() => {
        if (nodes.length === 0 || selectedEra) return

        let animationFrameId = 0
        const start = performance.now()
        const offsetsX = new Float64Array(nodes.length)
        const offsetsY = new Float64Array(nodes.length)

        const loop = (now: number) => {
            const time = (now - start) / 1000

            for (let i = 0; i < nodes.length; i++) {
                const { x, y } = getFloatingOffset(i, time)
                offsetsX[i] = x
                offsetsY[i] = y

                const box = boxRefs.current[i]
                if (box) {
                    box.style.transform = `translate3d(${x}px, ${y}px, 0)`
                }
            }

            for (let i = 0; i < nodes.length - 1; i++) {
                const a = nodes[i]
                const b = nodes[i + 1]

                const d = buildEdgePath(
                    {
                        x: a.x + offsetsX[i],
                        y: a.y + offsetsY[i],
                        radius: a.radius,
                    },
                    {
                        x: b.x + offsetsX[i + 1],
                        y: b.y + offsetsY[i + 1],
                        radius: b.radius,
                    },
                    i
                )

                edgeRefs.current[i]?.setAttribute("d", d)
                animatedEdgeRefs.current[i]?.setAttribute("d", d)
            }

            animationFrameId = requestAnimationFrame(loop)
        }

        animationFrameId = requestAnimationFrame(loop)
        return () => cancelAnimationFrame(animationFrameId)
    }, [nodes, selectedEra])

    const color = selectedEra ? nodes[selectedEra.index]?.color : undefined

    const eraView = selectedEra ? (
        <EraView
            key={eras[selectedEra.index].start}
            era={eras[selectedEra.index]}
            eraIndex={selectedEra.index}
            totalEras={eras.length}
            color={color}
            onBack={closeEra}
            componentProgress={componentProgress}
            onComplete={() => {
                const index = selectedEra.index
                const start = eras[index].start
                const nextEra = eras[index + 1]

                if (!isCompleted(start)) {
                    markComplete(start)
                    setNewlyCompletedEra(start)

                    if (nextEra) {
                        setNewlyUnlockedEra(nextEra.start)
                    }
                }
            }}
        />
    ) : null

    const innerGroupStyle: React.CSSProperties = {
        transform: isZooming
            ? zoomTransform
            : "matrix(1, 0, 0, 1, 0, 0)",
        transformOrigin: "0 0",
        transformBox: "view-box",
        transition: "transform 800ms ease-in",
    }

    return (
        <Box display="grid" gridTemplateAreas="'content'" w="full">
            {(!selectedEra || isZooming) && (
                <Box
                    gridArea="content"
                    style={{
                        opacity: selectedEra ? 0 : 1,
                        transition: selectedEra ? "opacity 1s ease-in" : "opacity 0.6s ease-out",
                        pointerEvents: isZooming || selectedEra ? "none" : "auto",
                        visibility: selectedEra && !isZooming ? "hidden" : "visible",
                    }}
                >
                    <Box mb="8" textAlign="center">
                        <Heading className="page-title">Map</Heading>
                        <Text className="page-subtitle">Your gaming journey.</Text>
                    </Box>

                    <Box ref={containerRef} bg="bg" position="relative" overflow="hidden" borderRadius="xl" borderWidth="1px" maxWidth="120rem" mx="auto"
                        style={{
                            opacity: mapVisible ? 1 : 0,
                            transition: "opacity 0.5s ease-in",
                        }}>
                        {!completedStates.every(Boolean) && (
                            <Button
                                position="absolute"
                                top={4}
                                right={4}
                                zIndex={10}
                                variant="outline"
                                borderRadius="full"
                                borderWidth="2px"
                                borderColor="fg.muted"
                                fontSize="md"
                                onClick={handleCompleteAll}
                                _hover={{
                                    _dark: { bg: "brand.dark_blue" }
                                }}
                            >
                                Skip Reveal
                            </Button>
                        )}
                        <svg
                            ref={svgRef}
                            viewBox={`0 0 ${viewBoxWidth} ${viewBoxHeight}`}
                            preserveAspectRatio="xMidYMid meet"
                        >
                            <g style={innerGroupStyle}>
                                {edgePaths.map((edgePath, i) => {
                                    const node = nodes[i]
                                    const next = nodes[i + 1]
                                    if (!unlockedStates[i] || !unlockedStates[i + 1]) return null
                                    const isNewEdge = next.era.start === newlyUnlockedEra

                                    return (
                                        <g key={`edge-${node.era.start}`}>
                                            <defs>
                                                <mask id={`edge-reveal-${i}`} maskUnits="userSpaceOnUse">
                                                    <path
                                                        ref={(el) => {
                                                            animatedEdgeRefs.current[i] = el
                                                            if (el && !el.dataset.initialized) {
                                                                const length = el.getTotalLength()
                                                                el.style.strokeDasharray = `${length}`
                                                                el.style.strokeDashoffset = isNewEdge ? `${length}` : "0"
                                                                el.dataset.initialized = "true"
                                                            }
                                                        }}
                                                        d={edgePath}
                                                        pathLength={100}
                                                        fill="none"
                                                        stroke="var(--chakra-colors-fg-muted)"
                                                        strokeWidth={12}
                                                        strokeDasharray="12 15"
                                                        strokeDashoffset={isNewEdge ? 1 : 0}
                                                    />
                                                </mask>
                                            </defs>

                                            <path
                                                ref={(el) => { edgeRefs.current[i] = el }}
                                                d={edgePath}
                                                fill="none"
                                                stroke="var(--chakra-colors-fg)"
                                                strokeWidth={5}
                                                strokeDasharray="12 15"
                                                strokeLinecap="square"
                                                mask={`url(#edge-reveal-${i})`}
                                            />
                                        </g>
                                    )
                                })}

                                {nodes.map((node, i) => {
                                    if (!unlockedStates[i]) return null

                                    const isPendingUnlock =
                                        newlyUnlockedEra === node.era.start && !stampAnimation

                                    if (isPendingUnlock) return null

                                    const completed = completedStates[i]
                                    const justUnlocked =
                                        stampAnimation && newlyUnlockedEra === node.era.start



                                    return (
                                        <g
                                            key={node.era.start}
                                            transform={`translate(${node.x}, ${node.y})`}
                                        >
                                            <foreignObject
                                                x={-node.radius}
                                                y={-node.radius}
                                                width={node.radius * 2}
                                                height={node.radius * 2}
                                                style={{ overflow: "visible" }}
                                            >
                                                <Box
                                                    as="button"
                                                    {...{ type: "button" as const }}
                                                    ref={(el: HTMLButtonElement | null) => {
                                                        boxRefs.current[i] = el
                                                    }}
                                                    width="100%"
                                                    height="100%"
                                                    borderRadius="full"
                                                    border="4px solid"
                                                    bg="bg"
                                                    color={node.color}
                                                    borderColor="currentColor"
                                                    boxShadow="0 0 15px 1px currentColor, inset 0 0 10px currentColor"
                                                    display="flex"
                                                    alignItems="center"
                                                    justifyContent="center"
                                                    cursor="pointer"
                                                    transition="box-shadow 0.3s, border-color 0.3s"
                                                    style={{ willChange: "transform", backfaceVisibility: "hidden" }}
                                                    _hover={{
                                                        boxShadow: "0 0 25px 2px currentColor, inset 0 0 15px currentColor",
                                                    }}
                                                    _focusVisible={{
                                                        outline: "3px solid",
                                                        outlineColor: "fg",
                                                        outlineOffset: "6px",
                                                    }}
                                                    aria-label={`Open era ${i + 1}: ${node.era.label || "Unknown era"}`}
                                                    onClick={() => handleNodeClick(i, node.x, node.y)}
                                                    css={{
                                                        animation: justUnlocked
                                                            ? "stamp-in 700ms ease-out forwards"
                                                            : "none",
                                                    }}
                                                >
                                                    <Text
                                                        color={node.color}
                                                        fontSize={completed ? "xl" : "3xl"}
                                                        fontWeight="bold"
                                                        textAlign="center"
                                                        lineHeight="short"
                                                        p={2}
                                                    >
                                                        {completed ? node.era.label || i + 1 : "?"}
                                                    </Text>
                                                </Box>
                                            </foreignObject>
                                        </g>
                                    )
                                })}
                            </g>
                        </svg>
                    </Box>
                </Box>
            )}

            {selectedEra && !isZooming && (
                <Box gridArea="content">
                    {eraView}
                </Box>
            )}
        </Box>
    )
}
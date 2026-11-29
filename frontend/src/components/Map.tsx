import { Box, Heading, Text, useBreakpointValue } from "@chakra-ui/react"
import { useEffect, useRef, useMemo, useState } from "react"
import { EraView } from "./ui/EraView"

export type Era = {
    start: string
    end: string
    monthCount: number
    eraSummary: { label: string; summary: string }
    components: EraComponent[]
}

export type EraComponent = {
    type: string
    title: string
    description: string
    entries: any
}

type MapProps = { eras?: Era[] }

type Node = {
    era: Era
    x: number
    y: number
    radius: number
    completed: boolean
    rank: number
    color: string
}

const VIEWBOX_WIDTH_LANDSCAPE = 2000
const VIEWBOX_WIDTH_PORTRAIT = 400
const SPACING = 250

const FLOAT_AMPLITUDE = 5
const FLOAT_SPEED = 0.6

const RANK_COLORS = [
    "gray.400",
    "brand.green",
    "brand.blue",
    "pink.400",
    "brand.purple",
    "brand.yellow",
    "brand.orange",
    "brand.red",
] as const

function buildMap(eras: Era[], isLandscape: boolean) {
    if (eras.length === 0) {
        return { nodes: [], viewBoxWidth: 0, viewBoxHeight: 0 }
    }

    const sortedByMonths = [...eras].sort((a, b) => a.monthCount - b.monthCount)
    const rankByStart = new globalThis.Map<string, number>()
    sortedByMonths.forEach((era, i) => rankByStart.set(era.start, i))

    const total = eras.length
    const maxMonths = Math.max(...eras.map((e) => e.monthCount))

    const minRadius = 40
    const maxRadius = 80

    const viewBoxWidth = isLandscape ? VIEWBOX_WIDTH_LANDSCAPE : VIEWBOX_WIDTH_PORTRAIT
    const padding = isLandscape ? 100 : 250

    const viewBoxHeight = isLandscape
        ? 2 * (maxRadius * 2) + padding * 2
        : padding * 2 + SPACING * (total - 1)

    const chainWidth = SPACING * (total - 1)
    const chainStart = isLandscape ? (viewBoxWidth - chainWidth) / 2 : padding

    const nodes: Node[] = eras.map((era, i) => {
        const t = maxMonths > 0 ? era.monthCount / maxMonths : 0
        const radius = minRadius + (maxRadius - minRadius) * t

        const primaryPos = chainStart + i * SPACING
        const secondaryCentre = isLandscape ? viewBoxHeight / 2 : viewBoxWidth / 2
        const amplitude = isLandscape ? viewBoxHeight * 0.2 : viewBoxWidth * 0.15
        const secondaryPos = secondaryCentre + Math.sin(i * 1.1) * amplitude

        const x = isLandscape ? primaryPos : secondaryPos
        const y = isLandscape ? secondaryPos : primaryPos

        const rank = rankByStart.get(era.start) ?? 0
        const color = RANK_COLORS[Math.min(rank, RANK_COLORS.length - 1)]

        return { era, x, y, radius, completed: false, rank, color }
    })

    return { nodes, viewBoxWidth, viewBoxHeight }
}

function buildEdgePath(a: Node, b: Node, index: number): string {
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

export function Map({ eras = [] }: MapProps) {
    const isLandscape = useBreakpointValue({ base: false, md: true }) ?? false
    const [isReady, setIsReady] = useState(false)

    useEffect(() => {
        const raf = requestAnimationFrame(() => setIsReady(true))
        return () => cancelAnimationFrame(raf)
    }, [])

    const [selectedEra, setSelectedEra] = useState<{ index: number; x: number; y: number } | null>(null)
    const [isZooming, setIsZooming] = useState(false)
    const pushedRef = useRef(false)

    // Push a history entry when entering an era; consume it on popstate.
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
                setSelectedEra(null)
                setIsZooming(false)
            }
        }
        window.addEventListener("popstate", onPop)
        return () => window.removeEventListener("popstate", onPop)
    }, [])

    const closeEra = () => {
        if (pushedRef.current) {
            history.back()          // triggers popstate → setSelectedEra(null)
        } else {
            setSelectedEra(null)
            setIsZooming(false)
        }
    }

    const selectedEraRef = useRef(selectedEra)
    useEffect(() => { selectedEraRef.current = selectedEra }, [selectedEra])

    const nodeRefs = useRef<(SVGGElement | null)[]>([])
    const edgeRefs = useRef<(SVGPathElement | null)[]>([])

    const { nodes, viewBoxWidth, viewBoxHeight } = useMemo(
        () => buildMap(eras, isLandscape),
        [eras, isLandscape]
    )

    const handleNodeClick = (index: number, x: number, y: number) => {
        selectedEraRef.current = { index, x, y }

        setSelectedEra({ index, x, y })
        setIsZooming(true)
        setTimeout(() => setIsZooming(false), 1500)
    }

    useEffect(() => {
        if (nodes.length === 0) return

        let animationFrameId: number
        const start = performance.now()

        function loop(now: number) {
            if (selectedEraRef.current) {
                animationFrameId = requestAnimationFrame(loop)
                return
            }

            const time = (now - start) / 1000

            const floatingNodes = nodes.map((node, i) => {
                const phaseX = i * 1.5
                const phaseY = i * 2.3
                const offsetX = Math.sin(time * FLOAT_SPEED + phaseX) * FLOAT_AMPLITUDE
                const offsetY = Math.cos(time * (FLOAT_SPEED * 0.8) + phaseY) * FLOAT_AMPLITUDE
                return { ...node, x: node.x + offsetX, y: node.y + offsetY }
            })

            floatingNodes.forEach((node, i) => {
                const el = nodeRefs.current[i]
                if (el) el.setAttribute("transform", `translate(${node.x}, ${node.y})`)
            })

            floatingNodes.slice(0, -1).forEach((node, i) => {
                const el = edgeRefs.current[i]
                if (el) el.setAttribute("d", buildEdgePath(node, floatingNodes[i + 1], i))
            })

            animationFrameId = requestAnimationFrame(loop)
        }

        animationFrameId = requestAnimationFrame(loop)
        return () => cancelAnimationFrame(animationFrameId)
    }, [nodes])

    const selectedNode = selectedEra
        ? nodes.find((n) => n.era.start === eras[selectedEra.index]?.start)
        : null

    const color = selectedNode?.color

    const eraView = selectedEra ? (
        <EraView
            era={eras[selectedEra.index]}
            eraIndex={selectedEra.index}
            totalEras={eras.length}
            color={color}
            onBack={closeEra}
        />
    ) : null

    // ── transform: base scale on the <svg>, zoom on the inner <g> ────────────
    const baseScale = Math.min(1.2, 8 / Math.max(1, eras.length))

    const svgStyle: React.CSSProperties = {
        width: "100%",
        display: "block",
        aspectRatio: `${viewBoxWidth} / ${viewBoxHeight}`,
        transform: `scale(${baseScale})`,
        transformOrigin: "center center",
        transition: "transform 0.7s ease-in",
    }

    let innerGroupStyle: React.CSSProperties = {
        transform: "translate(0px, 0px) scale(1)",
        transformOrigin: "center center",
        transition: "transform 0.7s ease-in",
    }

    if (isZooming && selectedEra) {
        const zoom = 1.8
        // In user units: scale about the node, translate so it lands at viewBox centre.
        const totalScale = baseScale * zoom
        const tx = (viewBoxWidth / 2 - selectedEra.x) / totalScale
        const ty = (viewBoxHeight / 2 - selectedEra.y) / totalScale
        innerGroupStyle = {
            transform: `translate(${tx}px, ${ty}px) scale(${totalScale})`,
            transformOrigin: `${selectedEra.x}px ${selectedEra.y}px`,
            transformBox: "view-box",       // ← new: resolve origin against the SVG viewBox
            transition: "transform 0.7s ease-in",
        }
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

                    <Box overflow="hidden" borderRadius="xl" borderWidth="1px" maxWidth="120rem" mx="auto">
                        {isReady && (
                            <svg
                                viewBox={`0 0 ${viewBoxWidth} ${viewBoxHeight}`}
                                preserveAspectRatio="xMidYMid meet"
                                style={svgStyle}
                            >
                                <g style={innerGroupStyle}>
                                    {nodes.slice(0, -1).map((node, i) => (
                                        <path
                                            key={`edge-${node.era.start}`}
                                            ref={(el) => { edgeRefs.current[i] = el }}
                                            d={buildEdgePath(node, nodes[i + 1], i)}
                                            fill="none"
                                            stroke="var(--chakra-colors-fg-muted)"
                                            strokeWidth={5}
                                            strokeDasharray="7 15"
                                            strokeLinecap="round"
                                        />
                                    ))}

                                    {nodes.map((node, i) => {
                                        const nodeColor = node.color
                                        return (
                                            <g
                                                key={node.era.start}
                                                ref={(el) => { nodeRefs.current[i] = el }}
                                                transform={`translate(${node.x}, ${node.y})`}
                                                onClick={() => {
                                                    const index = eras.findIndex((e) => e.start === node.era.start)
                                                    if (index !== -1) handleNodeClick(index, node.x, node.y)
                                                }}
                                                cursor="pointer"
                                            >
                                                <foreignObject
                                                    x={-node.radius}
                                                    y={-node.radius}
                                                    width={node.radius * 2}
                                                    height={node.radius * 2}
                                                    style={{ overflow: "visible" }}
                                                >
                                                    <Box
                                                        width="100%"
                                                        height="100%"
                                                        bg="fg.default"
                                                        transform="translateZ(0)"
                                                        transition="box-shadow 0.3s, border-color 0.3s"
                                                        borderRadius="full"
                                                        border="3px solid"
                                                        color={nodeColor}
                                                        borderColor="currentColor"
                                                        boxShadow="0 0 15px 1px currentColor, inset 0 0 10px currentColor"
                                                        _hover={{
                                                            boxShadow: "0 0 25px 2px currentColor, inset 0 0 15px currentColor",
                                                        }}
                                                        display="flex"
                                                        alignItems="center"
                                                        justifyContent="center"
                                                    >
                                                        {(() => {
                                                            const label = node.completed ? (node.era.eraSummary?.label || "?") : "?"
                                                            return (
                                                                <Text
                                                                    color={nodeColor}
                                                                    fontSize={label === "?" ? "4xl" : "lg"}
                                                                    fontWeight="bold"
                                                                    textAlign="center"
                                                                    lineHeight="short"
                                                                    p={2}
                                                                >
                                                                    {label}
                                                                </Text>
                                                            )
                                                        })()}
                                                    </Box>
                                                </foreignObject>
                                            </g>
                                        )
                                    })}
                                </g>
                            </svg>
                        )}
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
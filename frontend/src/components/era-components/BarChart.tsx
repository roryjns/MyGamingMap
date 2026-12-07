import { Chart, useChart } from "@chakra-ui/charts"
import { Box, Text } from "@chakra-ui/react"
import { Bar, BarChart as RechartsBarChart, XAxis, YAxis, LabelList, Rectangle, ResponsiveContainer } from "recharts"
import pegi3 from "../../assets/pegi-3.png"
import pegi7 from "../../assets/pegi-7.png"
import pegi12 from "../../assets/pegi-12.png"
import pegi16 from "../../assets/pegi-16.png"
import pegi18 from "../../assets/pegi-18.png"
import esrbE from "../../assets/esrb-e.png"
import esrbE10 from "../../assets/esrb-e10+.png"
import esrbT from "../../assets/esrb-t.png"
import esrbM from "../../assets/esrb-m.png"
import { useEffect, useState } from "react"

export type ChartEntry = {
    label: string
    value: number
    unit?: string
}

export type BarChartProps = {
    entries: ChartEntry[]
    isActive?: boolean
    isCompleted?: boolean
    onComplete?: () => void
    color?: string
}

const ratingImages: Record<string, string> = {
    // PEGI
    "3": pegi3,
    "7": pegi7,
    "12": pegi12,
    "16": pegi16,
    "18": pegi18,
    // ESRB
    "E": esrbE,
    "E10+": esrbE10,
    "T": esrbT,
    "M": esrbM,
}

export function BarChart({
    entries,
    isActive = true,
    isCompleted = false,
    onComplete,
    color = "brand.yellow"
}: BarChartProps) {
    const [animationStarted, setAnimationStarted] = useState(false)

    useEffect(() => {
        if (!isActive) setAnimationStarted(false)
    }, [isActive])

    const chart = useChart({
        data: entries || [],
        series: [{ name: "value", color: color }]
    })

    useEffect(() => {
        if (isActive && !isCompleted && entries?.length) {
            onComplete?.()
        }
    }, [isActive, isCompleted, entries?.length, onComplete])

    if (!entries || entries.length === 0) {
        return <Text color="gray.500">No data to display.</Text>
    }

    const maxValue = Math.max(...entries.map(e => e.value))
    const topIndex = entries.findIndex(e => e.value === maxValue)

    // If we have 7 or more, go vertical. Otherwise horizontal.
    const isVertical = entries.length >= 7
    const layout = isVertical ? "vertical" : "horizontal"

    // Check if this chart is specifically for PEGI
    const isRatingChart = entries.every(e => ratingImages[e.label.trim()] !== undefined)

    // Helper to render the custom tick (used for both X and Y axes)
    const renderTick = (props: any) => {
        const { x, y, payload } = props
        const imageSrc = ratingImages[payload.value.trim()]

        if (imageSrc) {
            // If it's a PEGI image, render an SVG <image>
            const imgSize = 70
            // Center the image on the axis coordinate (x, y)
            const imgX = isVertical ? x - imgSize - 8 : x - imgSize / 2
            const imgY = isVertical ? y - imgSize / 2 : y + 8

            return (
                <g>
                    <image
                        href={imageSrc}
                        x={imgX}
                        y={imgY}
                        width={imgSize}
                        height={imgSize}
                    />
                </g>
            )
        }

        // Fallback to standard text for non-PEGI charts
        return (
            <text
                x={x}
                y={y}
                dy={isVertical ? 5 : 16}
                textAnchor={isVertical ? "end" : "middle"}
                fill={chart.color("fg.muted")}
                style={{ fontSize: "16px", fontWeight: "bold" }}
            >
                {payload.value}
            </text>
        )
    }

    return (
        <Box w="100%" maxW={isVertical ? "700px" : "400px"} minH={{ base: "21.4rem", md: "0rem" }} mx="auto" display="flex" alignItems="center" justifyContent="center">
            <Chart.Root chart={chart} h="18rem" opacity={animationStarted ? 1 : 0} transition="opacity 0.1s ease">
                <ResponsiveContainer >
                    <RechartsBarChart
                        key={isActive ? "active" : "inactive"}
                        data={chart.data}
                        layout={layout}
                        margin={{
                            top: isVertical ? 0 : 25,
                            right: isVertical ? 80 : 0,
                            left: 0,
                            bottom: (isVertical || !isRatingChart) ? 0 : 25
                        }}
                        barCategoryGap={isVertical ? "35%" : "15%"}
                    >
                        {isVertical ? (
                            <>
                                <XAxis type="number" hide domain={[0, 'dataMax']} />
                                <YAxis
                                    dataKey="label"
                                    type="category"
                                    axisLine={false}
                                    tickLine={false}
                                    width={isRatingChart ? 40 : 120} // Reduced width for images
                                    interval={0}
                                    tick={renderTick}
                                />
                            </>
                        ) : (
                            <>
                                <XAxis
                                    dataKey="label"
                                    type="category"
                                    axisLine={false}
                                    tickLine={false}
                                    interval={0}
                                    height={isRatingChart ? 70 : 40} // Extra height for images
                                    tick={renderTick}
                                />
                                <YAxis type="number" hide domain={[0, 'dataMax']} />
                            </>
                        )}

                        <Bar
                            dataKey="value"
                            isAnimationActive={isActive}
                            animationDuration={600}
                            animationBegin={0}
                            onAnimationStart={() => setAnimationStarted(true)}
                            shape={(props: any) => {
                                const { index } = props
                                const isTop = index === topIndex

                                return (
                                    <Rectangle
                                        {...props}
                                        fill={chart.color(color)}
                                        radius={10}
                                        style={{
                                            filter: isTop
                                                ? `drop-shadow(0px 0px 6px ${chart.color(color)})`
                                                : "none"
                                        }}
                                    />
                                )
                            }}
                        >
                            <LabelList
                                dataKey="value"
                                position={isVertical ? "right" : "top"}
                                content={(props: any) => {
                                    const { x, y, width, height, value, index } = props
                                    const labelX = isVertical ? x + width + 8 : x + width / 2
                                    const labelY = isVertical ? y + height / 2 : y - 8
                                    const unit = entries[index]?.unit || ""

                                    return (
                                        <text
                                            x={labelX}
                                            y={labelY}
                                            textAnchor={isVertical ? "start" : "middle"}
                                            dominantBaseline={isVertical ? "middle" : "auto"}
                                            fill={chart.color("fg.muted")}
                                            style={{
                                                fontSize: "16px",
                                                fontWeight: "bold",
                                            }}
                                        >
                                            {Number(value).toLocaleString()} {unit}
                                        </text>
                                    )
                                }}
                            />
                        </Bar>
                    </RechartsBarChart>
                </ResponsiveContainer>
            </Chart.Root>
        </Box>
    )
}
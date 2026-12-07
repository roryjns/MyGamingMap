import { Box, Flex, Text } from "@chakra-ui/react"
import { Chart, useChart } from "@chakra-ui/charts"
import { PieChart, Pie, Sector, Tooltip } from "recharts"
import { useEffect, useState } from "react"

export type ChartEntry = {
    label: string
    value: number
    unit?: string
    color?: string
}

export type DonutChartProps = {
    entries: ChartEntry[]
    isActive: boolean
    isCompleted: boolean
    onComplete: () => void
}

function getChartColor(label: string, index: number) {
    const l = label.toLowerCase()

    // Platforms
    if (l.includes("ps3")) return "#303030" // Grey
    if (l.includes("ps vita")) return "#707070" // Grey
    if (l.includes("ps4")) return "var(--chakra-colors-brand-blue)" // Brand Blue
    if (l.includes("ps5")) return "#f8f8f8" // Off-white

    // Game Modes
    if (l.includes("single player") && !l.includes("multiplayer")) return "var(--chakra-colors-brand-blue)"
    if (l.includes("multiplayer") && !l.includes("single player")) return "var(--chakra-colors-brand-yellow)"
    if (l.includes("single player") && l.includes("multiplayer")) return "var(--chakra-colors-brand-green)"

    // Fallback palette for Themes, Genres, etc.
    const palette = [
        "brand.green",
        "brand.blue",
        "brand.purple",
        "brand.yellow",
        "brand.orange",
        "brand.red",
    ]

    return `var(--chakra-colors-${palette[index % palette.length].replace('.', '-')})`
}

export function DonutChart({
    entries,
    isActive = true,
    isCompleted,
    onComplete
}: DonutChartProps) {
    const [animationStarted, setAnimationStarted] = useState(false)

    useEffect(() => {
        if (!isActive) setAnimationStarted(false)
    }, [isActive])

    useEffect(() => {
        if (isActive && !isCompleted && entries?.length) {
            onComplete()
        }
    }, [isActive, isCompleted, entries?.length, onComplete])

    const data = (entries || []).map((entry, index) => ({
        ...entry,
        // If the backend provided a color, use it. Otherwise, use our custom mapper.
        color: (entry as any).color || getChartColor(entry.label, index)
    }))

    const chart = useChart({
        data,
        series: [{ name: "value", color: "brand.blue" }]
    })

    return (
        <Flex
            direction={{ base: "column", md: "row" }}
            align="center"
            justify="center"
            gap={4}
            w="100%"
            color="fg"
        >
            <Box boxSize="280px" flexShrink={0} opacity={animationStarted ? 1 : 0} transition="opacity 0.1s ease">
                <Chart.Root chart={chart} h="100%" w="100%">
                    <PieChart responsive >
                        <Pie
                            key={isActive ? "active" : "inactive"}
                            data={chart.data}
                            dataKey="value"
                            nameKey="label"
                            innerRadius={75}  // Makes it a donut
                            startAngle={90}
                            endAngle={-360}
                            stroke="var(--chakra-colors-border)"
                            strokeWidth={1}
                            paddingAngle={0.5} // Adds a small gap between slices
                                isAnimationActive={isActive}

                            animationDuration={800}
                            animationBegin={0}
                            onAnimationStart={() => setAnimationStarted(true)}
                            shape={(props) => (
                                <Sector
                                    {...props}
                                    fill={chart.color(props.payload!.color)}
                                    outerRadius={props.isActive ? 120 : 110}
                                    style={{ transition: "all 0.3s ease-out" }}
                                />
                            )}
                        />

                        <Tooltip
                            content={({ active, payload }) => {
                                if (!active || !payload?.length) return null
                                const item = payload[0].payload

                                return (
                                    <Box
                                        bg="bg.panel"
                                        borderWidth="1px"
                                        borderColor="border"
                                        borderRadius="md"
                                        px="3"
                                        py="2"
                                        boxShadow="md"
                                    >
                                        <Text fontSize="md" fontWeight="medium">{item.label}</Text>
                                        <Flex justifyContent="space-between" gap="3">
                                            <Text color="var(--chakra-colors-fg-muted)" fontSize="md">
                                                {item.value.toLocaleString()} {item.unit}
                                            </Text>
                                        </Flex>
                                    </Box>
                                )
                            }}
                        />
                    </PieChart>
                </Chart.Root>
            </Box>

            <Flex direction="column" gap={2} flex="1" maxW="350px">
                {data.map((item, index) => (
                    <Box
                        key={index}
                        display="grid"
                        gridTemplateColumns="1fr auto"
                        alignItems="center"
                        columnGap={10}
                    >
                        <Flex align="center" gap={3} minW={0}>
                            <Box boxSize={3} borderRadius="full" bg={item.color} flexShrink={0} />
                            <Text fontWeight="medium" truncate>{item.label}</Text>
                        </Flex>
                        <Text color="fg.muted" textAlign="right" whiteSpace="nowrap">
                            {item.value.toLocaleString()} {item.unit}
                        </Text>
                    </Box>
                ))}
            </Flex>
        </Flex>
    )
}
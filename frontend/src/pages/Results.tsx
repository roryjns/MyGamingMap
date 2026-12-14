import { lazy, Suspense } from "react"
import { Flex, Spinner, Box, Text } from "@chakra-ui/react"
import type { useEraProgress } from "../hooks/useEraProgress"
import type { useComponentProgress } from "../hooks/useComponentProgress"
import type { AnalyticsResponse } from "../types/analytics"

const Map = lazy(() =>
    import("../components/Map").then(({ Map }) => ({ default: Map }))
)

const HallOfFame = lazy(() =>
    import("../components/HallOfFame").then(({ HallOfFame }) => ({ default: HallOfFame }))
)

const TierList = lazy(() =>
    import("../components/TierList").then(({ TierList }) => ({ default: TierList }))
)

type ResultsFeature = "map" | "hall-of-fame" | "tier-list"

export default function Results({
    feature,
    analytics,
    isSearching,
    searchError,
    eraProgress,
    componentProgress
}: {
    feature: ResultsFeature
    analytics: AnalyticsResponse | null
    isSearching: boolean
    searchError: string
    eraProgress: ReturnType<typeof useEraProgress>
    componentProgress: ReturnType<typeof useComponentProgress>
}) {
    const {
        isCompleted,
        markComplete,
        completeAll,
        isUnlocked
    } = eraProgress

    if (isSearching || !analytics) {
        return (
            <Box flex="1" display="flex" flexDirection="column" justifyContent="center">
                <Flex justify="center" align="center" flexDirection="column" gap="4">
                    <Spinner size="lg" animationDuration="0.5s" />
                    <Text color="fg.muted" textAlign="center" className="shimmer-text" fontSize="md">
                        Generating analytics...
                    </Text>
                </Flex>
            </Box>
        )
    }

    if (searchError) return null

    return (
        <Box
            flex="1"
            display="flex"
            flexDirection="column"
            justifyContent="center"
            w="full"
        >
            <Suspense
                fallback={
                    <Flex justify="center" align="center">
                        <Spinner size="xl" />
                    </Flex>
                }
            >
                {feature === "map" && analytics.map && (
                    <Map
                        eras={analytics.map.eras}
                        isCompleted={isCompleted}
                        markComplete={markComplete}
                        completeAll={completeAll}
                        isUnlocked={isUnlocked}
                        componentProgress={componentProgress}
                    />
                )}

                {feature === "hall-of-fame" && (
                    <HallOfFame data={analytics.hallOfFame} />
                )}

                {feature === "tier-list" && analytics.tierList && (
                    <TierList
                        ratingTiers={analytics.tierList.ratingTiers}
                        averageReviewRating={analytics.tierList.averageReviewRating}
                        averageReviewTier={analytics.tierList.averageReviewTier}
                    />
                )}
            </Suspense>
        </Box>
    )
}
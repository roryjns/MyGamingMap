import { lazy, Suspense, useEffect, useRef } from "react"
import { useParams, useNavigate } from "react-router-dom"
import { Flex, Spinner, Box, Text } from "@chakra-ui/react"

const Map = lazy(() => import("../components/Map").then(({ Map }) => ({ default: Map })))

const HallOfFame = lazy(() => import("../components/HallOfFame").then(({ HallOfFame }) => ({ default: HallOfFame })))

const TierList = lazy(() => import("../components/TierList").then(({ TierList }) => ({ default: TierList })))

export default function Results({ analytics, isSearching, searchError, activeTab, handleSearch }: {
    analytics: any, isSearching: boolean, searchError: string, activeTab: string, handleSearch: (username: string) => Promise<void>
}) {
    const { username } = useParams()
    const searchedUsername = useRef<string | null>(null)
    const navigate = useNavigate()

    useEffect(() => {
        if (username && !analytics && searchedUsername.current !== username) {
            searchedUsername.current = username
            handleSearch(username)
        }
    }, [username, analytics, handleSearch])

    useEffect(() => {
        if (searchError) {
            navigate("/", { replace: true })
        }
    }, [searchError, navigate])

    if (isSearching) {
        return (
            <Box flex="1" display="flex" flexDirection="column" justifyContent="center">
                <Flex justify="center" align="center" flexDirection="column" gap="4">
                    <Spinner size="lg" animationDuration="0.5s" />
                    <Text color="fg.muted" textAlign="center" className="shimmer-text" fontSize="md">Generating analytics...</Text>
                </Flex>
            </Box>
        )
    }

    return (
        <Box flex="1" display="flex" flexDirection="column" justifyContent="center" w="full">
            <Suspense
                fallback={
                    <Flex justify="center" align="center">
                        <Spinner size="lg" animationDuration="0.5s" />
                    </Flex>
                }
            >
                {activeTab === "map" && (
                    <Map
                        eras={analytics.map.eras}
                    />
                )}

                {activeTab === "hall-of-fame" && (
                    <HallOfFame

                    />
                )}

                {activeTab === "tier-list" && (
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
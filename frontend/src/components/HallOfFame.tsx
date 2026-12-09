import { useState, type ReactNode } from "react"
import { Box, Button, Flex, Grid, Heading, Image, Text } from "@chakra-ui/react"
import { FaChartPie, FaClock, FaGamepad } from "react-icons/fa6"
import ps4Logo from "../assets/PS4 Logo.png"
import ps5Logo from "../assets/PS5 Logo.png"
import type {
    HallOfFameAnalytics,
    HallOfFameEntityEntry,
    HallOfFameEntityRankings,
    HallOfFameGameEntry,
    MostPlayedGamePerReleaseYear,
} from "../types/analytics"

type PlatformMode = "combinedPlatforms" | "separatePlatforms"
type RankingMetric = "byHoursPlayed" | "byGamesPlayed"
type ClubKey = "threeHundredHourClub" | "twoHundredHourClub" | "hundredHourClub"

type HallOfFameProps = { data: HallOfFameAnalytics | null }
type GameCardProps = {
    name: string
    imageUrl: string | null
    platforms: string[]
    hoursPlayed: number
    playtimeSharePercentage?: number
    accent?: string
    mutedHours?: boolean
}

const GAME_CARD_WIDTH = 128
const GAME_CARD_HEIGHT = 286
const RELEASE_YEAR_CARD_HEIGHT = 252
const PLATFORM_LOGO_HEIGHT = "19px"
const CLUB_SECTIONS: {
    key: ClubKey
    title: string
    description: string
    accent: string
}[] = [
    {
        key: "threeHundredHourClub",
        title: "300 Hour Club",
        description: "All-time obsessions. These are the games that have claimed a serious share of your gaming time.",
        accent: "brand.purple",
    },
    {
        key: "twoHundredHourClub",
        title: "200 Hour Club",
        description: "Second homes. Games you have returned to for hundreds of hours of play.",
        accent: "brand.blue",
    },
    {
        key: "hundredHourClub",
        title: "100 Hour Club",
        description: "Familiar favourites. Games that have become a lasting part of your PlayStation history.",
        accent: "brand.green",
    },
]
const ENTITY_SECTIONS = [
    { key: "topDevelopers", title: "Top Developers", accent: "brand.blue" },
    { key: "topPublishers", title: "Top Publishers", accent: "brand.green" },
    { key: "topFranchises", title: "Top Franchises", accent: "brand.purple" },
] as const

const formatNumber = (value: number) =>
    new Intl.NumberFormat("en-GB", { maximumFractionDigits: 0 }).format(value)
const formatPercentage = (value: number) =>
    `${new Intl.NumberFormat("en-GB", { maximumFractionDigits: 2 }).format(value)}%`
const formatGameCount = (value: number) =>
    `${formatNumber(value)} ${value === 1 ? "game" : "games"}`
const getImageSource = (url: string | null) =>
    !url ? null : url.startsWith("http") ? url : `https://images.igdb.com/igdb/image/upload/t_cover_big/${url}.jpg`

function CoverImage({ imageUrl, alt }: { imageUrl: string | null; alt: string }) {
    const [hasError, setHasError] = useState(false)
    const src = getImageSource(imageUrl)
    return src && !hasError ? (
        <Image src={src} alt={alt} w="100%" h="100%" objectFit="contain" display="block" loading="lazy" decoding="async" onError={() => setHasError(true)} />
    ) : (
        <Flex w="100%" h="100%" align="center" justify="center" bg="linear-gradient(145deg, #172c55 0%, #0b163d 100%)" color="whiteAlpha.700">
            <FaGamepad size="30px" />
        </Flex>
    )
}

function PlatformLogos({ platforms }: { platforms: string[] }) {
    const logos = platforms.flatMap((platform) =>
        platform === "PS4" || platform === "PS5"
            ? [{ platform, source: platform === "PS4" ? ps4Logo : ps5Logo }]
            : []
    )
    if (!logos.length) return null

    return (
        <Flex position="absolute" right={1} bottom={1} align="center" gap={1.5} zIndex={2}>
            {logos.map(({ platform, source }) => (
                <Flex key={platform} h={PLATFORM_LOGO_HEIGHT} w="auto" borderRadius="sm" overflow="hidden">
                    <Image src={source} alt={platform} w="100%" h="100%" objectFit="contain" />
                </Flex>
            ))}
        </Flex>
    )
}

function GameCover({ imageUrl, name, platforms }: Pick<GameCardProps, "imageUrl" | "name" | "platforms">) {
    return (
        <Box position="relative" w="100%" aspectRatio={3 / 4} flexShrink={0} bg="#101f42" overflow="hidden">
            <CoverImage imageUrl={imageUrl} alt={name} />
            <Box position="absolute" insetX={0} bottom={0} h="38%" bg="linear-gradient(to top, #0b163d 0%, rgba(11,22,61,0) 100%)" pointerEvents="none" />
            <PlatformLogos platforms={platforms} />
        </Box>
    )
}

function StatRow({ kind, children, muted = false }: { kind: "hours" | "share"; children: string; muted?: boolean }) {
    const isShare = kind === "share"
    const Icon = isShare ? FaChartPie : FaClock
    return (
        <Flex align={isShare ? "flex-start" : "center"} gap={1.5} minW={0} color={isShare || muted ? "gray.300" : "inherit"}>
            <Box w="18px" h="18px" flexShrink={0} mt={isShare ? "1px" : 0} display="flex" alignItems="center" justifyContent="center">
                <Icon size="15px" color={!isShare && !muted ? "#b8c4d8" : undefined} />
            </Box>
            <Text
                fontSize={isShare ? "xs" : "md"}
                fontWeight={isShare ? "semibold" : "bold"}
                lineHeight={isShare ? "1.25" : undefined}
                minW={isShare ? 0 : undefined}
                whiteSpace={isShare ? undefined : "nowrap"}
                overflowWrap={isShare ? "anywhere" : undefined}
            >
                {children}
            </Text>
        </Flex>
    )
}

function GameCard({ name, imageUrl, platforms, hoursPlayed, playtimeSharePercentage, accent, mutedHours = false }: GameCardProps) {
    const isHourClub = accent !== undefined
    return (
        <Flex
            direction="column" w={`${GAME_CARD_WIDTH}px`}
            h={`${playtimeSharePercentage === undefined ? RELEASE_YEAR_CARD_HEIGHT : GAME_CARD_HEIGHT}px`}
            minW={0} overflow="hidden"
            borderRadius="xl" bg="#0b163d" color="white" borderWidth="2px"
            borderColor={accent ?? "whiteAlpha.200"}
            boxShadow={isHourClub ? "0 4px 12px rgba(0,0,0,0.16)" : undefined}
            transition={isHourClub ? "transform 0.18s ease, box-shadow 0.18s ease" : "transform 0.18s ease, border-color 0.18s ease"}
            _hover={isHourClub
                ? { transform: "translateY(-3px)", boxShadow: "0 8px 20px rgba(0,0,0,0.24)" }
                : { transform: "translateY(-3px)", borderColor: "brand.blue" }}
        >
            <GameCover imageUrl={imageUrl} name={name} platforms={platforms} />
            <Flex direction="column" flex="1" minH={0} justify="flex-start" px={2} py="6px" gap={1}>
                <Text fontSize="sm" fontWeight="bold" lineHeight="1.2" lineClamp={2} minH="2.4em">{name}</Text>
                <Flex direction="column" align="flex-start" gap={1}>
                    <StatRow kind="hours" muted={mutedHours}>{`${formatNumber(hoursPlayed)} hrs`}</StatRow>
                    {playtimeSharePercentage !== undefined && (
                        <StatRow kind="share">{`${formatPercentage(playtimeSharePercentage)} of total playtime`}</StatRow>
                    )}
                </Flex>
            </Flex>
        </Flex>
    )
}

function SectionHeading({ title, description, accent }: { title: string; description?: string; accent: string }) {
    return (
        <Flex align="center" gap={3} mb={4}>
            <Box w="4px" h="42px" borderRadius="full" bg={accent} flexShrink={0} />
            <Box flex="1" minW={0}>
                <Heading size="lg" lineHeight="1.1">{title}</Heading>
                {description && <Text mt={1} fontSize="sm" color="fg.muted">{description}</Text>}
            </Box>
        </Flex>
    )
}

function ToggleGroup<T extends string>({
    label, value, options, onChange,
}: {
    label: string
    value: T
    options: { value: T; label: string }[]
    onChange: (value: T) => void
}) {
    return (
        <Flex direction="column" align="flex-start" gap={1.5}>
            <Text className="stat-name" fontSize="xs">{label}</Text>
            <Flex align="center" gap={1} p="1" borderWidth="1px" borderColor="border" borderRadius="full" bg="bg" w="fit-content" maxW="100%">
                {options.map((option) => {
                    const selected = value === option.value
                    return (
                        <Button
                            key={option.value} type="button" size="sm" variant={selected ? "solid" : "ghost"}
                            bg={selected ? "brand.blue" : "transparent"} color={selected ? "white" : "fg.muted"}
                            _hover={{ bg: selected ? "brand.blue" : "bg.muted", color: selected ? "white" : "fg" }}
                            borderRadius="full" px={{ base: 3, sm: 4 }} onClick={() => onChange(option.value)}
                            aria-pressed={selected} whiteSpace="nowrap"
                        >
                            {option.label}
                        </Button>
                    )
                })}
            </Flex>
        </Flex>
    )
}

function DealCard({ index, children }: { index: number; children: ReactNode }) {
    return <Box className="hof-deal-card" style={{ animationDelay: `${index * 65}ms` }}>{children}</Box>
}

function HourClubSection({
    title, description, games, accent, animationKey,
}: {
    title: string
    description: string
    games: HallOfFameGameEntry[]
    accent: string
    animationKey: string
}) {
    if (!games.length) return null
    return (
        <Box as="section">
            <SectionHeading title={title} description={description} accent={accent} />
            <Grid
                key={animationKey} w="100%" maxW="1400px"
                templateColumns={`repeat(auto-fill, minmax(min(100%, ${GAME_CARD_WIDTH}px), ${GAME_CARD_WIDTH}px))`}
                justifyContent="center" gap={{ base: 2, md: 3 }}
            >
                {games.map((game, index) => (
                    <DealCard key={`${game.name}-${game.platforms.join("-")}`} index={index}>
                        <GameCard {...game} accent={accent} />
                    </DealCard>
                ))}
            </Grid>
        </Box>
    )
}

function EntityCard({ entity, metric }: { entity: HallOfFameEntityEntry; metric: RankingMetric }) {
    const byHours = metric === "byHoursPlayed"
    const primary = byHours ? `${formatNumber(entity.hoursPlayed)} hrs` : formatGameCount(entity.gamesPlayed)
    const secondary = byHours ? formatGameCount(entity.gamesPlayed) : `${formatNumber(entity.hoursPlayed)} hrs`
    return (
        <Flex
            minW={0} h="114px" borderRadius="xl" overflow="hidden" bg="#0b163d" color="white"
            borderWidth="2px" borderColor="whiteAlpha.200" boxShadow="0 4px 12px rgba(0,0,0,0.14)"
            transition="transform 0.18s ease, border-color 0.18s ease"
            _hover={{ transform: "translateY(-2px)", borderColor: "brand.blue" }}
        >
            <Box w="82px" aspectRatio={3 / 4} alignSelf="center" flexShrink={0} position="relative" bg="#101f42">
                <CoverImage imageUrl={entity.imageUrl} alt={entity.representativeGameName} />
                <Flex
                    position="absolute" top={2} left={2} w="27px" h="27px" borderRadius="full" align="center" justify="center"
                    bg={entity.rank === 1 ? "brand.yellow" : "whiteAlpha.900"} color="brand.dark_blue" fontWeight="bold" fontSize="sm"
                >
                    {entity.rank}
                </Flex>
            </Box>
            <Flex direction="column" justify="center" flex="1" minW={0} px={2} py={2} gap={1}>
                <Text fontSize="sm" fontWeight="bold" lineHeight="1.15" lineClamp={2} whiteSpace="normal" overflowWrap="anywhere">{entity.name}</Text>
                <Text fontSize="md" color={entity.rank === 1 ? "brand.yellow" : "white"} fontWeight="bold">{primary}</Text>
                <Text fontSize="xs" color="gray.300">{secondary}</Text>
            </Flex>
        </Flex>
    )
}

function getEntityEntries(rankings: HallOfFameEntityRankings, metric: RankingMetric) {
    return metric === "byHoursPlayed"
        ? rankings.byHoursPlayed
        : rankings.byGamesPlayed.filter((entity) => entity.gamesPlayed > 1)
}

function EntitySection({
    title, rankings, metric, accent, animationKey,
}: {
    title: string
    rankings: HallOfFameEntityRankings
    metric: RankingMetric
    accent: string
    animationKey: string
}) {
    const entries = getEntityEntries(rankings, metric)
    if (!entries.length) return null
    return (
        <Box as="section">
            <SectionHeading
                title={title}
                description={metric === "byHoursPlayed"
                    ? "Ranked by the hours you have spent across their games."
                    : "Ranked by the number of distinct games you have played."}
                accent={accent}
            />
            <Grid
                key={animationKey}
                templateColumns={{
                    base: "repeat(1, minmax(0, 1fr))", sm: "repeat(2, minmax(0, 1fr))",
                    md: "repeat(3, minmax(0, 1fr))", lg: "repeat(4, minmax(0, 1fr))",
                    xl: "repeat(5, minmax(0, 1fr))",
                }}
                gap={3}
            >
                {entries.map((entity, index) => (
                    <DealCard key={entity.name} index={index}><EntityCard entity={entity} metric={metric} /></DealCard>
                ))}
            </Grid>
        </Box>
    )
}

function ReleaseYearTimeline({ items }: { items: MostPlayedGamePerReleaseYear[] }) {
    return (
        <Box overflowX="auto" overflowY="hidden" pb={2}>
            <Box position="relative" w="max-content" pt={1}>
                <Box position="absolute" top="28px" left={0} right={0} h="2px" bg="border" />
                <Flex align="flex-start" position="relative" gap={0}>
                    {items.map((item, index) => (
                        <Flex key={item.year} direction="column" align="center" w={`${GAME_CARD_WIDTH + 16}px`} flexShrink={0}>
                            <Text h="24px" fontSize="sm" fontWeight="bold" color="brand.yellow" display="flex" alignItems="center">{item.year}</Text>
                            <Box position="relative" w="100%" h="18px">
                                <Box position="absolute" top={0} left="50%" transform="translateX(-50%)" w="2px" h="18px" bg="brand.yellow" borderRadius="full" />
                            </Box>
                            <DealCard index={index}>
                                <GameCard {...item.game} mutedHours />
                            </DealCard>
                        </Flex>
                    ))}
                </Flex>
            </Box>
        </Box>
    )
}

function Panel({ children }: { children: ReactNode }) {
    return (
        <Box as="section" borderWidth="1px" borderColor="border" borderRadius="xl" bg="bg" p={{ base: 3, md: 5 }}>
            {children}
        </Box>
    )
}

export function HallOfFame({ data }: HallOfFameProps) {
    const [platformMode, setPlatformMode] = useState<PlatformMode>("combinedPlatforms")
    const [rankingMetric, setRankingMetric] = useState<RankingMetric>("byHoursPlayed")

    const clubs = data ? CLUB_SECTIONS.flatMap((section) => {
        const games = data[section.key]?.[platformMode] ?? []
        return games.length ? [{ ...section, games }] : []
    }) : []
    const hasHourClubData = CLUB_SECTIONS.some(({ key }) => {
        const club = data?.[key]
        return (club?.combinedPlatforms.length ?? 0) > 0 || (club?.separatePlatforms.length ?? 0) > 0
    })

    const entitySections = data ? ENTITY_SECTIONS.map((section) => ({ ...section, rankings: data[section.key] })) : []
    const hasEntityData = entitySections.some(({ rankings }) =>
        rankings.byHoursPlayed.length > 0 || rankings.byGamesPlayed.some((entity) => entity.gamesPlayed > 1)
    )
    const hasVisibleEntityEntries = entitySections.some(({ rankings }) => getEntityEntries(rankings, rankingMetric).length > 0)
    const releaseYearGames = [...(data?.mostPlayedPerReleaseYear ?? [])].sort((a, b) => a.year - b.year)
    const hasContent = hasHourClubData || hasEntityData || releaseYearGames.length > 0

    return (
        <Box w="full" maxW="120rem" mx="auto">
            <style>{`
                @keyframes hall-of-fame-deal {
                    from { opacity: 0; transform: translateY(22px) scale(0.97); }
                    to { opacity: 1; transform: translateY(0) scale(1); }
                }
                .hof-deal-card {
                    opacity: 0;
                    animation: hall-of-fame-deal 420ms cubic-bezier(0.2, 0.75, 0.25, 1) forwards;
                }
                @media (prefers-reduced-motion: reduce) {
                    .hof-deal-card { opacity: 1; animation: none; }
                }
            `}</style>
            <Box mb={{ base: 6, md: 8 }} textAlign="center">
                <Heading className="page-title">Hall of Fame</Heading>
                <Text className="page-subtitle">Your all-time gaming achievements.</Text>
            </Box>

            {!hasContent ? (
                <Flex direction="column" align="center" justify="center" textAlign="center" borderWidth="1px" borderRadius="xl" py={16} px={6} color="fg.muted">
                    <FaGamepad size="34px" />
                    <Heading size="md" mt={4} color="fg">Your Hall of Fame is taking shape</Heading>
                    <Text mt={2} maxW="440px">There isn't enough matching game history to populate these rankings yet.</Text>
                </Flex>
            ) : (
                <Flex direction="column" gap={{ base: 5, md: 7 }}>
                    {hasHourClubData && (
                        <Panel>
                            <Box mb={6}>
                                <ToggleGroup
                                    label="PLATFORMS" value={platformMode} onChange={setPlatformMode}
                                    options={[{ value: "combinedPlatforms", label: "Combined" }, { value: "separatePlatforms", label: "Separate" }]}
                                />
                            </Box>
                            {clubs.length ? (
                                <Flex direction="column" gap={{ base: 6, md: 8 }}>
                                    {clubs.map(({ key, ...club }) => (
                                        <HourClubSection key={key} {...club} animationKey={platformMode} />
                                    ))}
                                </Flex>
                            ) : (
                                <Text color="fg.muted" fontSize="sm">No games qualify for the selected platform grouping.</Text>
                            )}
                        </Panel>
                    )}

                    {hasEntityData && (
                        <Panel>
                            <Box mb={6}>
                                <ToggleGroup
                                    label="RANK BY" value={rankingMetric} onChange={setRankingMetric}
                                    options={[{ value: "byHoursPlayed", label: "Hours played" }, { value: "byGamesPlayed", label: "Games played" }]}
                                />
                            </Box>
                            {hasVisibleEntityEntries ? (
                                <Flex direction="column" gap={{ base: 6, md: 8 }}>
                                    {entitySections.map(({ key, ...section }) => (
                                        <EntitySection key={key} {...section} metric={rankingMetric} animationKey={rankingMetric} />
                                    ))}
                                </Flex>
                            ) : (
                                <Text color="fg.muted" fontSize="sm">No developers, publishers or franchises have more than one game in your history.</Text>
                            )}
                        </Panel>
                    )}

                    {releaseYearGames.length > 0 && (
                        <Panel>
                            <SectionHeading title="Most Played by Release Year" description="The game you spent the most time with from each release year." accent="brand.yellow" />
                            <ReleaseYearTimeline items={releaseYearGames} />
                        </Panel>
                    )}
                </Flex>
            )}
        </Box>
    )
}

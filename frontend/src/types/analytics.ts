/**
 * Response models for GET /api/{username}/analytics.
 * Keep these aligned with MyGamingMap.API.Models.DTOs.
 */

export type AnalyticsResponse = {
    username: string | null
    map: MapAnalytics | null
    hallOfFame: HallOfFameAnalytics | null
    tierList: TierListAnalytics | null
}

export type MapAnalytics = {
    eras: Era[]
    summaryJobId?: string | null
}

export type EraSummaryJobResponse = {
    status: "pending" | "processing" | "completed" | "failed"
    results: EraSummaryUpdate[] | null
}

export type EraSummaryUpdate = {
    start: string
    label: string
    summary: string
}

export type Era = {
    start: string
    end: string
    monthCount: number
    gamesPerMonth: number
    label: string
    summary: string
    components: EraComponent[]
}

export type EraComponentBase = {
    title: string | null
    description: string | null
}

export type EraComponent =
    | CountdownEraComponent
    | CalloutEraComponent
    | GridEraComponent
    | DonutChartEraComponent
    | BarChartEraComponent
    | DroughtEraComponent
    | TimelineEraComponent
    | QuizEraComponent
    | SummaryEraComponent

export type Stat = {
    value: number
    unit: string
    label: string | null
}

export type CountdownEntry = {
    rank: number
    label: string
    imageUrl: string | null
    stats: Stat[]
    share: number | null
    platforms: string[] | null
}

export type CalloutEntry = {
    label: string
    imageUrl: string | null
    stats: Stat[]
    platforms: string[] | null
}

export type GridEntry = {
    label: string
    imageUrl: string | null
    stat: Stat | null
    platform: string
    platinumEarned: boolean | null
    hundredPercentEarned: boolean | null
}

export type ChartEntry = {
    label: string
    value: number
    unit: string | null
}

export type TimelineEntry = {
    month: string
    gamesStarted: TimelineGame[]
}

export type TimelineGame = {
    name: string
    imageUrl: string | null
}

export type QuizOption = {
    label: string
    imageUrl: string | null
}

export type CountdownEraComponent = EraComponentBase & {
    type: "countdown"
    entries: CountdownEntry[]
}

export type CalloutEraComponent = EraComponentBase & {
    type: "callout"
    entries: CalloutEntry[]
}

export type GridEraComponent = EraComponentBase & {
    type: "grid"
    entries: GridEntry[]
}

export type DonutChartEraComponent = EraComponentBase & {
    type: "donut"
    entries: ChartEntry[]
}

export type BarChartEraComponent = EraComponentBase & {
    type: "bar"
    entries: ChartEntry[]
}

export type DroughtEraComponent = EraComponentBase & {
    type: "drought"
    durationLabel: string
    entries: CalloutEntry[]
}

export type TimelineEraComponent = EraComponentBase & {
    type: "timeline"
    entries: TimelineEntry[]
}

export type QuizEraComponent = EraComponentBase & {
    type: "quiz"
    options: QuizOption[]
    correctIndex: number
    explanation: string | null
}

export type SummaryEraComponent = EraComponentBase & {
    type: "summary"
    summary: string
    /** Frontend-only state while the asynchronous summary job is running. */
    isGenerating?: boolean
}

export type HallOfFameAnalytics = {
    hundredHourClub: HourClubAnalytics
    twoHundredHourClub: HourClubAnalytics | null
    threeHundredHourClub: HourClubAnalytics | null
    topDevelopers: HallOfFameEntityRankings
    topPublishers: HallOfFameEntityRankings
    topFranchises: HallOfFameEntityRankings
    mostPlayedPerReleaseYear: MostPlayedGamePerReleaseYear[]
}

export type HourClubAnalytics = {
    combinedPlatforms: HallOfFameGameEntry[]
    separatePlatforms: HallOfFameGameEntry[]
}

export type HallOfFameGameEntry = {
    name: string
    imageUrl: string | null
    hoursPlayed: number
    playtimeSharePercentage: number
    platforms: string[]
}

export type HallOfFameEntityRankings = {
    byHoursPlayed: HallOfFameEntityEntry[]
    byGamesPlayed: HallOfFameEntityEntry[]
}

export type HallOfFameEntityEntry = {
    rank: number
    name: string
    hoursPlayed: number
    gamesPlayed: number
    representativeGameName: string
    imageUrl: string | null
}

export type MostPlayedGamePerReleaseYear = {
    year: number
    game: MostPlayedGameEntry
}

export type MostPlayedGameEntry = {
    name: string
    imageUrl: string | null
    hoursPlayed: number
    platforms: string[]
}

export type TierListAnalytics = {
    averageReviewRating: number
    averageReviewTier: string
    ratingTiers: ReviewRatingTier[]
}

export type ReviewRatingTier = {
    name: string
    gamesPlayed: number
    hoursPlayed: number
    sessionsPlayed: number
    averageHoursPerGame: number
    medianHoursPerGame: number
    averageSessionsPerGame: number
    medianSessionsPerGame: number
    averageSessionLength: number
    totalCompletion: number
    averageCompletion: number
    gamesCompleted: number
    platinumsEarned: number
    platinumsAvailable: number
    platinumRate: number
    breadth: number
    investment: number
    categoryRelevance: number
    games: TierListEntry[]
}

export type TierListEntry = {
    label: string
    coverId: string | null
    reviewRating: number
}

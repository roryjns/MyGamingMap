import { lazy, Suspense, useEffect, useMemo } from "react"
import {
  Text, Link, IconButton, Box, Flex, Tabs, useBreakpointValue
} from "@chakra-ui/react"
import { LuMenu } from "react-icons/lu"
import { ColorModeButton } from './components/ui/color-mode'
import BrandLogo from "./components/ui/BrandLogo"
import { useColorMode } from './components/ui/color-mode-hooks'
import {
  BrowserRouter,
  Route,
  Routes,
  Link as RouterLink,
} from "react-router-dom"
import { useEraProgress } from "./hooks/useEraProgress"
import { useComponentProgress } from "./hooks/useComponentProgress"
import { usePlayerProfile } from "./hooks/usePlayerProfile"

const MobileProfileMenu = lazy(() => import("./components/ui/MobileProfileMenu"))

import Home from "./pages/Home"
import FAQs from "./pages/FAQs"
import PrivacyPolicy from "./pages/Privacy"
import UpdateNpsso from "./pages/UpdateNPSSO"
import Results from "./pages/Results"
import NotFound from "./pages/NotFound"

import './App.css'

export default function App() {
  return (
    <BrowserRouter>
      <AppContent />
    </BrowserRouter>
  )
}

function AppContent() {
  const {
    pathname,
    isStaticPage,
    isResultsPage,
    analytics,
    analyticsLoadId,
    isSearching,
    searchError,
    activeTab,
    handleUsernameInput,
    handleClearProfile,
    handleSubmitSearch,
    handleTabChange
  } = usePlayerProfile()

  const isHomePage = pathname === "/"
  const eraStarts = useMemo(
    () => analytics?.map?.eras.map((era) => era.start) ?? [],
    [analytics]
  )

  const eraProgress = useEraProgress(eraStarts)
  const componentProgress = useComponentProgress()
  const resetEraProgress = eraProgress.reset
  const resetComponentProgress = componentProgress.reset

  // Reset both progress systems whenever new analytics arrive.
  useEffect(() => {
    if (analyticsLoadId === 0) return

    // Summary polling replaces the analytics object, but must not reset the
    // player's reveal progress. Reset only when a fresh analytics response arrives.
    resetEraProgress()
    resetComponentProgress()
  }, [analyticsLoadId, resetEraProgress, resetComponentProgress])

  const { toggleColorMode } = useColorMode()
  const isMobile = useBreakpointValue({ base: true, md: false }) ?? false

  // Scroll to the top whenever the current route changes.
  useEffect(() => {
    window.scrollTo(0, 0)
  }, [pathname])

  const resultsProps = {
    analytics,
    isSearching,
    searchError,
    eraProgress,
    componentProgress
  }

  const WAVE_WIDTH = 1560
  const WAVE_LENGTH = 520
  const WAVE_SEGMENTS = 12
  const WAVE_PHASES_COUNT = 16

  function createWavePath(phase: number, amplitude: number) {
    const frequency = (2 * Math.PI) / WAVE_LENGTH
    const step = WAVE_WIDTH / WAVE_SEGMENTS
    const handle = step / 3

    const points = Array.from({ length: WAVE_SEGMENTS + 1 }, (_, i) => {
      const x = -60 + i * step
      const angle = frequency * x + phase

      return {
        x,
        y: amplitude * Math.sin(angle),
        slope: amplitude * frequency * Math.cos(angle),
      }
    })

    const commands = [`M ${points[0].x} ${points[0].y}`]

    for (let i = 0; i < WAVE_SEGMENTS; i++) {
      const start = points[i]
      const end = points[i + 1]

      commands.push(
        `C ${start.x + handle} ${start.y + start.slope * handle} ` +
        `${end.x - handle} ${end.y - end.slope * handle} ` +
        `${end.x} ${end.y}`
      )
    }

    return commands.join(" ")
  }

  function createWavePhases(amplitude: number) {
    return Array.from(
      { length: WAVE_PHASES_COUNT + 1 },
      (_, i) => createWavePath(
        (2 * Math.PI * i) / WAVE_PHASES_COUNT,
        amplitude
      )
    )
  }

  const WAVE_PHASES = createWavePhases(24)
  const MOBILE_WAVE_PHASES = createWavePhases(8)

  return (
    <Box
      minH="100vh"
      height={isHomePage ? "100dvh" : undefined}
      display="flex"
      flexDirection="column"
      overflow={isHomePage ? "hidden" : undefined}
    >
      {/* Global animated route map */}
      <Box
        position="fixed"
        inset="0"
        zIndex={-1}
        pointerEvents="none"
        overflow="hidden"
        aria-hidden="true"
        color="brand.dark_blue"
        opacity={0.05}
        _dark={{
          color: "brand.blue",
          opacity: 0.1,
        }}
      >
        <svg
          className="logo-route app-wave-pattern"
          viewBox="0 0 1440 1000"
          preserveAspectRatio="none"
          aria-hidden="true"
        >
          {[
            { name: "desktop", phases: WAVE_PHASES },
            { name: "mobile", phases: MOBILE_WAVE_PHASES },
          ].map(({ name, phases }) => (
            <g key={name} className={`app-wave-${name}`}>
              {Array.from({ length: 10 }, (_, index) => (
                <g
                  key={index}
                  transform={`translate(0 ${50 + index * 100})`}
                >
                  <path d={phases[0]}>
                    <animate
                      attributeName="d"
                      values={phases.join(";")}
                      dur="20s"
                      begin={`${-index * 2.5}s`}
                      calcMode="linear"
                      repeatCount="indefinite"
                    />
                  </path>
                </g>
              ))}
            </g>
          ))}
        </svg>
      </Box>

      <Flex
        as="header"
        bg="bg"
        position="sticky"
        top="0"
        left="0"
        right="0"
        zIndex="1000"
        align="center"
        justify="space-between"
        px="6"
        py="4"
        borderBottomWidth="1px"
      >
        <RouterLink to="/" onClick={handleClearProfile}>
          <BrandLogo />
        </RouterLink>

        {/* Desktop navigation */}
        {analytics && (isResultsPage || isStaticPage) && (
          <Tabs.Root
            value={activeTab}
            variant="plain"
            position="absolute"
            left="50%"
            transform="translateX(-50%)"
            activationMode="manual"
            display={{ base: "none", md: "block" }}
            css={{
              "--tabs-indicator-shadow": "shadows.xs",
              "--tabs-trigger-radius": "radii.full",
            }}
          >
            <Tabs.List>
              <Tabs.Indicator
                opacity={isStaticPage ? 0 : 1}
                _dark={{ bg: "brand.dark_blue" }}
              />

              <Tabs.Trigger
                fontSize="md"
                value="map"
                data-static={isStaticPage ? "" : undefined}
                onClick={() => handleTabChange("map")}
              >
                Map
              </Tabs.Trigger>

              <Tabs.Trigger
                fontSize="md"
                value="hall-of-fame"
                data-static={isStaticPage ? "" : undefined}
                onClick={() => handleTabChange("hall-of-fame")}
              >
                Hall of Fame
              </Tabs.Trigger>

              <Tabs.Trigger
                fontSize="md"
                value="tier-list"
                data-static={isStaticPage ? "" : undefined}
                onClick={() => handleTabChange("tier-list")}
              >
                Tier List
              </Tabs.Trigger>
            </Tabs.List>
          </Tabs.Root>
        )}

        <Box ml="auto" display={{ base: "none", md: "block" }}>
          <Flex align="center" gap="3">
            {analytics?.username && pathname !== "/" && (
              <Text
                fontSize="md"
                fontWeight="semibold"
                color="fg.muted"
              >
                {analytics.username === "me" ? "" : analytics.username}
              </Text>
            )}
            <ColorModeButton />
          </Flex>
        </Box>

        {/* Mobile menu */}
        <Box ml="auto" display={{ base: "block", md: "none" }}>
          {!analytics || pathname === "/" ? (
            <ColorModeButton />
          ) : isMobile ? (
            <Suspense
              fallback={
                <IconButton variant="ghost" aria-label="Open menu" disabled>
                  <LuMenu />
                </IconButton>
              }
            >
              <MobileProfileMenu
                onTabChange={handleTabChange}
                onToggleColorMode={toggleColorMode}
              />
            </Suspense>
          ) : null}
        </Box>
      </Flex>

      <Box
        as="main"
        flex="1"
        minH={isHomePage ? "0" : undefined}
        display="flex"
        width="100%"
        mx="auto"
        flexDirection="column"
        overflow={isHomePage ? "hidden" : undefined}
        p={isHomePage ? 0 : 10}
      >
        <Routes>
          <Route
            path="/"
            element={
              <Home
                searchError={searchError}
                onUsernameInput={handleUsernameInput}
                onSearch={handleSubmitSearch}
              />
            }
          />

          <Route path="/faqs" element={<FAQs />} />
          <Route path="/privacy" element={<PrivacyPolicy />} />
          <Route path="/update-npsso" element={<UpdateNpsso />} />

          <Route
            path="/:username"
            element={<Results feature="map" {...resultsProps} />}
          />

          {/* Individual profile feature pages */}
          <Route
            path="/:username/map"
            element={<Results feature="map" {...resultsProps} />}
          />

          <Route
            path="/:username/hall-of-fame"
            element={<Results feature="hall-of-fame" {...resultsProps} />}
          />

          <Route
            path="/:username/tier-list"
            element={<Results feature="tier-list" {...resultsProps} />}
          />

          <Route path="*" element={<NotFound />} />
        </Routes>
      </Box>

      <Flex
        as="footer"
        position="relative"
        zIndex={1}
        bg="bg"
        direction="column"
        align="center"
        px="6"
        py="5"
        borderTopWidth="1px"
      >
        <Flex
          width="100%"
          direction={{ base: "column", md: "row" }}
          align="center"
          justify="space-between"
          gap="2"
        >
          <Text color="fg.muted" textAlign="center">
            © {new Date().getFullYear()} MyGamingMap. MyGamingMap is not affiliated with Sony or PlayStation in any way.
          </Text>

          <Flex gap="4">
            <Link asChild>
              <RouterLink to="/faqs">FAQs</RouterLink>
            </Link>
            <Link asChild>
              <RouterLink to="/privacy">Privacy</RouterLink>
            </Link>
            <Link href="mailto:contact@mygamingmap.com">Contact</Link>
          </Flex>
        </Flex>
      </Flex>
    </Box>
  )
}
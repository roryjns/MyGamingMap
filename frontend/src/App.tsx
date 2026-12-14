import { lazy, Suspense, useEffect, useMemo } from "react"
import {
  Text, Link, IconButton, Box, Flex, Heading, Tabs, useBreakpointValue
} from "@chakra-ui/react"
import { LuMenu } from "react-icons/lu"
import { ColorModeButton } from './components/ui/color-mode'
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

  return (
    <Box minH="100vh" display="flex" flexDirection="column">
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
          <Box>
            <Heading
              size="md"
              fontFamily="'logo-font'"
              fontSize="1.4rem"
              letterSpacing="-0.02em"
            >
              MyGamingMap
            </Heading>
            <svg
              className="logo-route"
              margin-top="5px"
              viewBox="0 0 300 35"
              aria-hidden="true"
            >
              <path d="M 8 28 Q 150 2 292 28" />
            </svg>
          </Box>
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
        display="flex"
        width="100%"
        mx="auto"
        flexDirection="column"
        p="10"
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
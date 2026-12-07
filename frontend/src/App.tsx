
import { useCallback, useState, useEffect, useRef, useMemo } from "react"
import { Text, Link, IconButton, Box, Flex, Heading, Tabs, Menu, Portal } from "@chakra-ui/react"
import { LuMenu } from "react-icons/lu"
import { ColorModeButton, useColorMode } from './components/ui/color-mode'
import { BrowserRouter, Route, Routes, Link as RouterLink, useLocation, useNavigate } from "react-router-dom"
import { useEraProgress } from "./hooks/useEraProgress"
import { useComponentProgress } from "./hooks/useComponentProgress"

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
  const navigate = useNavigate()
  const location = useLocation()

  const [isSearching, setIsSearching] = useState(false)
  const [searchError, setSearchError] = useState("")
  const [analytics, setAnalytics] = useState<any>(null)
  const [activeTab, setActiveTab] = useState("")

  const eraStarts = useMemo(
    () => analytics?.map?.eras?.map((era: any) => era.start) ?? [],
    [analytics]
  )

  const eraProgress = useEraProgress(eraStarts)
  const componentProgress = useComponentProgress()

  // Reset both progress systems whenever new analytics arrive.
  useEffect(() => {
    if (!analytics) return

    eraProgress.reset()
    componentProgress.reset()
  }, [analytics])

  const { toggleColorMode } = useColorMode()

  const searchedUsername = useRef<string | null>(null)

  const staticPaths = ["/faqs", "/privacy", "/update-npsso"]

  const isStaticPage = staticPaths.includes(location.pathname.toLowerCase())

  const routeUsername = !isStaticPage
    ? location.pathname.match(/^\/([^/]+)\/?$/)?.[1] ?? null
    : null

  const isResultsPage = Boolean(routeUsername)
  const [username, setUsername] = useState("")

  const handleUsernameChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const sanitised = e.target.value
      .replace(/[^a-zA-Z0-9_-]/g, "")
      .slice(0, 16)

    setUsername(sanitised)
    setSearchError("")
  }

  const handleSubmitSearch = (e: React.FormEvent) => {
    e.preventDefault()

    if (!username) return

    setSearchError("")
    navigate(`/${encodeURIComponent(username)}`)
  }

  const handleSearch = useCallback(async (searchUsername: string) => {
    if (!searchUsername) return

    setSearchError("")
    setAnalytics(null)
    setIsSearching(true)

    try {
      const response = await fetch(
        `http://localhost:5199/api/${encodeURIComponent(searchUsername)}/analytics`
      )

      if (!response.ok) {
        let message = `Request failed (${response.status})`

        try {
          const errorData = await response.json()

          if (errorData.message) {
            message = errorData.message
          }
        } catch {
          if (response.status === 500) {
            message = "The server encountered an unknown error"
          }
        }

        setSearchError(message)
        return
      }

      const data = await response.json()

      setAnalytics(data)
      setActiveTab("map")
    } catch {
      setSearchError("Unable to connect to the server")
    } finally {
      setIsSearching(false)
    }
  }, [])

  // Generate analytics when entering a player profile.
  useEffect(() => {
    if (!routeUsername) return

    setUsername(routeUsername)

    if (searchedUsername.current === routeUsername) return

    searchedUsername.current = routeUsername
    void handleSearch(routeUsername)
  }, [routeUsername, handleSearch])

  // Replace the requested username with the canonical username.
  // Updating the ref prevents another analytics request.
  useEffect(() => {
    if (
      routeUsername &&
      analytics?.username &&
      routeUsername !== analytics.username
    ) {
      searchedUsername.current = analytics.username

      navigate(`/${encodeURIComponent(analytics.username)}`, {
        replace: true
      })
    }
  }, [analytics, routeUsername, navigate])

  // Return to Home after a failed search.
  useEffect(() => {
    if (searchError && isResultsPage) {
      searchedUsername.current = null
      navigate("/", { replace: true })
    }
  }, [searchError, isResultsPage, navigate])

  // Reset search state when returning Home.
  // Static pages retain analytics but hide the results navigation.
  useEffect(() => {
    if (location.pathname === "/") {
      searchedUsername.current = null
      setAnalytics(null)
      setActiveTab("")
      setUsername("")
    }

    window.scrollTo(0, 0)
  }, [location.pathname])

  const handleTabChange = (tab: string) => {
    if (!tab || !analytics?.username) return

    setActiveTab(tab)

    const target = `/${encodeURIComponent(analytics.username)}`

    if (location.pathname !== target) {
      navigate(target)
    }

    window.scrollTo(0, 0)
  }

  return (
    <Box minH="100vh" display="flex" flexDirection="column">
      <Flex as="header" bg="bg" position="sticky" top="0" left="0" right="0" zIndex="1000" align="center" justify="space-between" px="6" py="4" borderBottomWidth="1px">
        <RouterLink to="/">
          <Box>
            <Heading size="md" fontFamily="'logo-font'" fontSize="1.4rem" letterSpacing="-0.02em">MyGamingMap</Heading>
            <svg className="logo-route" margin-top="5px" viewBox="0 0 300 35" aria-hidden="true">
              <path d="M 8 28 Q 150 2 292 28" />
            </svg>
          </Box>
        </RouterLink>

        {/* Desktop navigation */}
        {analytics && location.pathname !== "/" && (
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
              <Tabs.Indicator opacity={isStaticPage ? 0 : 1} _dark={{ bg: "brand.dark_blue" }} />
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
            {analytics?.username && location.pathname !== "/" && (
              <Text
                fontSize="md"
                fontWeight="semibold"
                color="fg.muted"
              >
                {analytics.username == "me" ? "" : analytics.username }
              </Text>
            )}
            <ColorModeButton />
          </Flex>
        </Box>

        {/* Mobile menu */}
        <Box ml="auto" display={{ base: "block", md: "none" }}>
          {!analytics || location.pathname === "/" ? (
            <ColorModeButton />
          ) : (
            <Menu.Root>
              <Menu.Trigger asChild>
                <IconButton variant="ghost" aria-label="Open menu">
                  <LuMenu />
                </IconButton>
              </Menu.Trigger>

              <Portal>
                <Menu.Positioner>
                  <Menu.Content>
                    <Menu.Item value="map" onClick={() => handleTabChange("map")}>
                      Map
                    </Menu.Item>
                    <Menu.Item value="hall-of-fame" onClick={() => handleTabChange("hall-of-fame")}>
                      Hall of Fame
                    </Menu.Item>
                    <Menu.Item value="tier-list" onClick={() => handleTabChange("tier-list")}>
                      Tier List
                    </Menu.Item>
                    <Menu.Separator />
                    <Menu.Item value="color-mode" onClick={toggleColorMode}>
                      Toggle Colour Mode
                    </Menu.Item>
                  </Menu.Content>
                </Menu.Positioner>
              </Portal>
            </Menu.Root>
          )}
        </Box>
      </Flex>

      <Box as="main" flex="1" display="flex" width="100%" mx="auto" flexDirection="column" p="10">
        <Routes>
          <Route
            path="/"
            element={
              <Home
                username={username}
                searchError={searchError}
                handleUsernameChange={handleUsernameChange}
                handleSubmit={handleSubmitSearch}
              />
            }
          />

          <Route path="/faqs" element={<FAQs />} />
          <Route path="/privacy" element={<PrivacyPolicy />} />
          <Route path="/update-npsso" element={<UpdateNpsso />} />

          <Route
            path="/:username"
            element={
              <Results
                analytics={analytics}
                isSearching={isSearching}
                searchError={searchError}
                activeTab={activeTab}
                eraProgress={eraProgress}
                componentProgress={componentProgress}
              />
            }
          />

          <Route path="*" element={<NotFound />} />
        </Routes>
      </Box>

      <Flex as="footer" direction="column" align="center" px="6" py="5" borderTopWidth="1px">
        <Flex width="100%" direction={{ base: "column", md: "row" }} align="center" justify="space-between" gap="2">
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
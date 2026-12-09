import { Box, Button, Flex, Text, Image } from "@chakra-ui/react"
import { useState } from "react"
import { FaClock, FaPlay, FaCalendarDays, FaTrophy } from "react-icons/fa6"
import { IoGameController } from "react-icons/io5"
import { MdTimeline } from "react-icons/md"
import type { Stat } from "../../types/analytics"
export type { Stat } from "../../types/analytics"
import ps4Logo from "../../assets/PS4 Logo.png"
import ps5Logo from "../../assets/PS5 Logo.png"

export type GameCardProps = {
    label: string
    imageUrl?: string | null
    stats: Stat[]
    platforms?: string[] | null
    rank?: number
    isTop?: boolean
    onClick?: () => void
    className?: string
    color?: string

    // Visual state props
    isDealt?: boolean      // Controls the slide-in animation
    isRevealed?: boolean   // Controls the flip state (defaults false)
    isActive?: boolean     // Resets the flip when swiped away
    canReveal?: boolean    // Controls if the card is allowed to be clicked
}

function getStatIcon(unit: string) {
    const u = unit.toLowerCase()
    const iconStyle = {
        width: "13px",
        height: "13px",
    }

    if (u.includes("hour")) return <FaClock style={iconStyle} />
    if (u.includes("sessions")) return <FaPlay style={iconStyle} />
    if (u.includes("day run")) return <MdTimeline style={iconStyle} />
    if (u.includes("game")) return <IoGameController style={iconStyle} />
    if (u.includes("complete") || u.includes("platinum")) return <FaTrophy style={iconStyle} />
    if (u.includes("day") || u.includes("release")) return <FaCalendarDays style={iconStyle} />
}

export function GameCard({
    label,
    imageUrl,
    stats,
    platforms,
    rank,
    isTop,
    onClick,
    className = "game-card",
    color = "brand.yellow",
    isDealt = true,        // Default to true for cases where we don't need a deal animation
    isRevealed = false,
    isActive = true,
    canReveal = true
}: GameCardProps) {
    const [imageError, setImageError] = useState(false)
    const [manuallyFlipped, setManuallyFlipped] = useState(false)

    const isFlipped = isRevealed || (isActive && manuallyFlipped)

    const imageSrc = imageUrl
        ? (imageUrl.startsWith("http") ? imageUrl : `https://images.igdb.com/igdb/image/upload/t_720p/${imageUrl}.jpg`)
        : null

    const getPlatformLogo = (platform: string) => {
        if (platform === "PS4") return <Image src={ps4Logo} alt="PS4" w="100%" h="100%" objectFit="contain" />
        if (platform === "PS5") return <Image src={ps5Logo} alt="PS5" w="100%" h="100%" objectFit="contain" />
        return null
    }

    const handleCardClick = () => {
        if (!isDealt || isFlipped || !canReveal) return

        setManuallyFlipped(true)
        onClick?.()
    }

    return (
        <Button
            type="button"
            variant="ghost"
            w="130px"
            h="273px"
            minW="130px"
            p={0}
            display="block"
            flexShrink={0}
            className={className}
            bg="transparent"
            border="none"
            boxShadow="none"
            style={{ perspective: "1000px" }}
            onClick={handleCardClick}
            aria-disabled={!isDealt || isFlipped || !canReveal}
            tabIndex={isDealt && !isFlipped && canReveal ? 0 : -1}
            pointerEvents={isDealt ? "auto" : "none"}
            aria-label={`Reveal ${label}`}
            _focus={{
                bg: "transparent",
                border: "none",
                boxShadow: "none",
            }}
            _focusVisible={{
                outline: "3px solid",
                outlineColor: "blue.300",
                outlineOffset: "4px",
                borderRadius: "xl",
            }}
            opacity={isDealt ? 1 : 0}
            transform={isDealt ? "translateY(0)" : "translateY(30px)"}
            transition="opacity 0.15s ease-out, transform 0.15s ease-out"
            cursor={isDealt && !isFlipped && canReveal ? "pointer" : "default"}
            // Keep the lift interaction available on both card faces.
            _hover={isDealt ? {
                bg: "transparent",
                border: "none",
                boxShadow: "none",
                transform: "translateY(-5px)",
            } : undefined}
            _active={{ bg: "transparent", border: "none", boxShadow: "none" }}
        >
            <Box
                w="100%"
                h="100%"
                position="relative"
                style={{
                    transformStyle: "preserve-3d",
                    transition: "transform 0.6s cubic-bezier(0.4, 0.2, 0.2, 1)",
                    transform: isFlipped ? "rotateY(180deg)" : "rotateY(0deg)",
                }}
            >
                {/* FRONT OF CARD (Face Down) */}
                <Box
                    position="absolute"
                    w="100%"
                    h="100%"
                    borderRadius="xl"
                    overflow="hidden"
                    bg="#0b163d"
                    color={color}
                    borderWidth="2px"
                    borderColor={canReveal ? "currentColor" : "transparent"}
                    boxShadow="0 4px 12px rgba(0,0,0,0.3)"
                    display="flex"
                    alignItems="center"
                    justifyContent="center"
                    style={{ backfaceVisibility: "hidden" }}
                    backgroundImage="radial-gradient(circle at 50% 50%, rgba(222, 189, 43, 0.1) 0%, transparent 60%)"
                    transition="box-shadow 0.3s, border-color 0.3s"
                    _hover={canReveal && !isFlipped ? {
                        boxShadow: "0 0 10px 5px currentColor, inset 0 0 10px currentColor",
                    } : undefined}
                >
                    <Text
                        fontSize={rank !== undefined ? "2xl" : "4xl"}
                        fontWeight="bold"
                        color="currentColor"
                        opacity={canReveal ? 1 : 0.3}
                    >
                        {rank !== undefined ? `#${rank}` : "?"}
                    </Text>
                </Box>

                {/* BACK OF CARD (Revealed) */}
                <Box
                    position="absolute"
                    w="100%"
                    h="100%"
                    style={{ backfaceVisibility: "hidden", transform: "rotateY(180deg)" }}
                >
                    <Box
                        position="relative"
                        display="flex"
                        flexDirection="column"
                        boxSizing="border-box"
                        w="100%"
                        h="100%"
                        borderRadius="xl"
                        overflow="hidden"
                        boxShadow={isTop ? "0 0 10px 1px currentColor" : "0 8px 16px rgba(0,0,0,0.1)"}
                        borderWidth={isTop ? "2px" : "1px"}
                        borderColor={isTop ? "currentColor" : "transparent"}
                        bg="#0b163d"
                    >
                        {/* Rank Badge */}
                        {rank !== undefined && (
                            <Flex
                                position="absolute"
                                top={1}
                                left={1}
                                w="30px"
                                h="30px"
                                borderRadius="full"
                                bg={isTop ? "brand.yellow" : "whiteAlpha.900"}
                                color="brand.dark_blue"
                                align="center"
                                justify="center"
                                fontWeight="bold"
                                fontSize="md"
                                zIndex={2}
                            >
                                {rank}
                            </Flex>
                        )}

                        {/* Image Area */}
                        <Box
                            w="100%"
                            h="173px"
                            position="relative"
                            bg="#0b163d"
                            overflow="hidden"
                            flexShrink={0}
                        >
                            {imageSrc && !imageError && (
                                <Image
                                    src={imageSrc}
                                    alt={label}
                                    position="absolute"
                                    inset={0}
                                    display="block"
                                    w="100%"
                                    h="100%"
                                    objectFit="cover"
                                    onError={() => setImageError(true)}
                                />
                            )}

                            {/* Platform Badges */}
                            {platforms && platforms.length > 0 && (
                                <Flex position="absolute" right={1} bottom={0.5} gap={1.5} zIndex={2} justify="space-between">
                                    {platforms.map((platform, i) => {
                                        const logo = getPlatformLogo(platform)
                                        if (!logo) return null
                                        return (
                                            <Flex key={i} h="20px" w="auto" borderRadius="sm" overflow="hidden">
                                                {logo}
                                            </Flex>
                                        )
                                    })}
                                </Flex>
                            )}
                            <Box
                                position="absolute"
                                bottom={0}
                                w="100%"
                                h="40%"
                                bg="linear-gradient(to top, #0b163d 0%, #0b163d00 100%)"
                                pointerEvents="none"
                            />
                            {/* Opaque bridge conceals sub-pixel gaps where the two
                                independently composited regions meet during a flip. */}
                            <Box
                                position="absolute"
                                bottom={0}
                                left={0}
                                right={0}
                                h="4px"
                                bg="#0b163d"
                                zIndex={2}
                                pointerEvents="none"
                            />
                        </Box>

                        {/* Content */}
                        <Flex
                            flex="1"
                            minH={0}
                            mt="-1px"
                            position="relative"
                            zIndex={1}
                            direction="column"
                            px={1}
                            py={2}
                            justify="center"
                            align="center"
                            color="white"
                            bg="#0b163d"
                            gap={1}
                        >
                            <Text fontWeight="bold" textAlign="center" lineClamp={2} fontSize="sm" lineHeight="1.3" w="100%">
                                {label}
                            </Text>
                            <Flex direction="column" gap={0.5} w="100%">
                                {stats?.slice(0, 2).map((stat, index) => (
                                    <Flex key={index} align="center" justify="center" gap={1} fontSize="sm" color="gray.300">
                                        <Box color="gray.400">
                                            {getStatIcon(stat.unit)}
                                        </Box>
                                        <Text
                                            textAlign="left"
                                            whiteSpace="normal"
                                            overflowWrap="break-word"
                                            minW={0}
                                        >
                                            {stat.label ?? `${stat.value} ${stat.unit}`}
                                        </Text>
                                    </Flex>
                                ))}
                            </Flex>
                        </Flex>
                    </Box>
                </Box>
            </Box>
        </Button>
    )
}

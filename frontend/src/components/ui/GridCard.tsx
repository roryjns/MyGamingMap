import { Box, Flex, Text, Image } from "@chakra-ui/react"
import { useState } from "react"
import { FaTrophy, FaCircleCheck, FaCalendarDays } from "react-icons/fa6"
import ps3Logo from "../../assets/PS3 Logo.png"
import psVitaLogo from "../../assets/PSVITA Logo.png"
import ps4Logo from "../../assets/PS4 Logo.png"
import ps5Logo from "../../assets/PS5 Logo.png"
import type { Stat } from "../ui/GameCard"

type GridCardProps = {
    label: string
    imageUrl?: string | null
    platform?: string | null
    stat?: Stat | null
    platinumEarned?: boolean | null
    hundredPercentEarned?: boolean | null
    color?: string
}

export function GridCard({ label, imageUrl, platform, platinumEarned, hundredPercentEarned, stat, color }: GridCardProps) {
    const [fallbackImageUrl, setFallbackImageUrl] = useState<string | null>(null)
    const primaryImageSrc = imageUrl
        ? imageUrl.startsWith("https")
            ? `https://wsrv.nl/?url=${encodeURIComponent(imageUrl)}&w=540&output=webp`
            : `https://images.igdb.com/igdb/image/upload/t_720p/${imageUrl}.jpg`
        : null
    const imageSrc = fallbackImageUrl === imageUrl ? imageUrl : primaryImageSrc

    const getStatIcon = (stat: Stat) => {
        const haystack = `${stat.label ?? ""} ${stat.unit ?? ""}`.toLowerCase()
        if (haystack.includes("trophy")) return <FaTrophy size={14} />
        if (haystack.includes("day")) return <FaCalendarDays size={14} />
        return null
    }

    const getPlatformLogo = (platform: string) => {
        if (platform === "PS3") return <Image src={ps3Logo} alt="PS3" w="100%" h="100%" objectFit="contain" />
        if (platform === "PSVITA") return <Image src={psVitaLogo} alt="PS Vita" w="100%" h="100%" objectFit="contain" />
        if (platform === "PS4") return <Image src={ps4Logo} alt="PS4" w="100%" h="100%" objectFit="contain" />
        if (platform === "PS5") return <Image src={ps5Logo} alt="PS5" w="100%" h="100%" objectFit="contain" />
        return null
    }

    const statIcon = stat ? getStatIcon(stat) : null
    const hasIcons = platinumEarned || hundredPercentEarned

    return (
        <Flex
            direction="column"
            w="100%"
            bg="#0b163d"
            borderRadius="xl"
            overflow="hidden"
            borderWidth="3px"
            borderColor="transparent"
            boxShadow="0 8px 16px rgba(0,0,0,0.1)"
            transition="transform 0.2s ease, box-shadow 0.2s ease, border-color 0.2s ease"
            color={color}
            _hover={{
                transform: "translateY(-2px)",
                boxShadow: "0 0 10px 1px currentColor",
                borderColor: "currentColor"
            }}
        >
            <Box
                bg="black"
                position="relative"
                aspectRatio={16 / 9}
                w="100%"
            >
                {imageSrc ? (
                    <Image
                        src={imageSrc}
                        alt={label}
                        w="100%"
                        aspectRatio={16 / 9}
                        objectFit="cover"
                        loading="lazy"
                        onError={() => {
                            if (imageUrl && imageSrc !== imageUrl && !imageSrc?.includes("image.api.playstation.com")) {
                                setFallbackImageUrl(imageUrl)
                            }
                        }}
                    />
                ) : (
                    <Flex w="100%" h="100%" align="center" justify="center" color="whiteAlpha.400">
                        {label}
                    </Flex>
                )}

                {/* Platform Badge */}
                {platform && (
                    <Flex
                        position="absolute"
                        right={1.5}
                        bottom={1.5}
                        zIndex={2}
                        h="20px"
                        gap={1.5}
                        filter="drop-shadow(0px 1px 2px rgba(0,0,0,0.8))"
                    >
                        {platform
                            .split(',')
                            .map(p => p.trim())
                            .filter(Boolean)
                            .map(p => {
                                const logo = getPlatformLogo(p)
                                return logo ? (
                                    <Flex key={p} h="20px" w="auto" borderRadius="sm" overflow="hidden">
                                        {logo}
                                    </Flex>
                                ) : null
                            })}
                    </Flex>
                )}

                {/* Gradient Overlay (moved INSIDE the image container) */}
                <Box
                    position="absolute"
                    bottom={0}
                    w="100%"
                    h="50%"
                    bg="linear-gradient(to top, #0b163d 0%, transparent 100%)"
                    pointerEvents="none"
                />
            </Box>

            {/* Footer Area (now in normal flow, not absolute) */}
            <Box
                position="relative"
                px={2}
                py={2}
                h={stat ? "80px" : "50px"}
                bg="#0b163d" // Explicit background ensures it doesn't look weird
            >
                <Flex direction="column" h="100%" justify="center" gap={0.5}>
                    <Text
                        fontWeight="bold"
                        fontSize="sm"
                        color="white"
                        lineClamp={2}
                        lineHeight="1.3"
                        pr={hasIcons ? 10 : 0}
                        title={label}
                    >
                        {label}
                    </Text>

                    {stat && (
                        <Flex align="center" gap={1} fontSize="sm" color="gray.300">
                            {statIcon && (
                                <Box color="gray.400" pr={0.5} flexShrink={0}>
                                    {statIcon}
                                </Box>
                            )}
                            <Text color="gray.400" pr={hasIcons ? 10 : 0}>
                                {stat.label ?? `${stat.value} ${stat.unit}`}
                            </Text>
                        </Flex>
                    )}
                </Flex>

                {hasIcons && (
                    <Flex position="absolute" bottom={2} right={2.5} gap={1.5}>
                        {platinumEarned && (
                            <Box color="brand.blue" title="Platinum Earned">
                                <FaTrophy size={16} />
                            </Box>
                        )}
                        {hundredPercentEarned && (
                            <Box color="brand.green" title="100% Completed">
                                <FaCircleCheck size={16} />
                            </Box>
                        )}
                    </Flex>
                )}
            </Box >
        </Flex >
    )
}
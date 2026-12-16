import { Box, Heading } from "@chakra-ui/react"

type BrandLogoProps = {
    as?: "h1" | "h2"
    size?: "header" | "hero"
}

export default function BrandLogo({
    as = "h2",
    size = "header",
}: BrandLogoProps) {
    const isHero = size === "hero"

    return (
        <Box className={isHero ? "brand-logo-hero" : undefined}>
            <Heading
                as={as}
                size="md"
                fontFamily="'logo-font'"
                fontSize={
                    isHero
                        ? { base: "2.55rem", md: "3rem" }
                        : "1.4rem"
                }
                letterSpacing="-0.02em"
            >
                MyGamingMap
            </Heading>

            {isHero ? (
                <Box
                    className="brand-logo-hero-route"
                    w={{ base: "min(62vw, 240px)", sm: "min(68vw, 300px)", md: "280px" }}
                    maxW="100%"
                    mt="5px"
                    mx="auto"
                >
                    <svg
                        className="logo-route"
                        viewBox="0 0 300 35"
                        aria-hidden="true"
                        style={{
                            display: "block",
                            width: "100%",
                            height: "auto",
                        }}
                    >
                        <path d="M 8 28 Q 150 2 292 28" />
                    </svg>
                </Box>
            ) : (
                <svg
                    className="logo-route"
                    margin-top="5px"
                    viewBox="0 0 300 35"
                    aria-hidden="true"
                >
                    <path d="M 8 28 Q 150 2 292 28" />
                </svg>
            )}
        </Box>
    )
}
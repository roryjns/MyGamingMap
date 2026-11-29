import { Box, Text, Image } from "@chakra-ui/react"
import { useState } from "react"

type TierListCardProps = {
  label: string
  coverId?: string | null
  reviewRating: number
}  

export function TierListCard({ label, coverId, reviewRating }: TierListCardProps) {
  const [isFlipped, setIsFlipped] = useState(false)

  return (
    <Box
      w="88.2px"
      aspectRatio={3 / 4}
      style={{ perspective: "1000px" }}
      onMouseEnter={() => setIsFlipped(true)}
      onMouseLeave={() => setIsFlipped(false)}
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
        {/* FRONT OF CARD (The Cover) */}
        <Box
          position="absolute"
          w="100%"
          h="100%"
          bg="black"
          overflow="hidden"
          style={{
            backfaceVisibility: "hidden",
            WebkitBackfaceVisibility: "hidden" // Safari support
          }}
        >
          <Image
            src={`https://images.igdb.com/igdb/image/upload/t_cover_big/${coverId}.jpg`}
            alt={label}
            w="100%"
            h="100%"
            objectFit="cover"
            loading="lazy"
            decoding="async"
          />
        </Box>

        {/* BACK OF CARD (The Review Score) */}
        <Box
          position="absolute"
          w="100%"
          h="100%"
          bg="#0b163d"
          borderWidth="2px"
          borderColor="brand.yellow"
          display="flex"
          alignItems="center"
          justifyContent="center"
          style={{
            backfaceVisibility: "hidden",
            WebkitBackfaceVisibility: "hidden", // Safari support
            transform: "rotateY(180deg)"
          }}
        >
          {reviewRating != null ? (
            <Text
              fontSize="xl" // Adjusted for the smaller 96px card
              fontWeight="bold"
              color="brand.yellow"
            >
              {reviewRating.toFixed(1)}%
            </Text>
          ) : (
            <Text fontSize="xs" color="fg.muted">No rating</Text>
          )}
        </Box>
      </Box>
    </Box>
  )
}
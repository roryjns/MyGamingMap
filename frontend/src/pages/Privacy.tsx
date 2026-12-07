import { Heading, Text, Box } from "@chakra-ui/react"

export default function PrivacyPolicy() {
  return (
    <Box
      flex="1"
      w="full"
      display="flex"
      flexDirection="column"
      justifyContent="center"
      alignItems="center"
      px="4"
    >
      <Box w="full" maxW="900px">
        <Box mb="12" textAlign="center">
          <Heading className="page-title">Privacy Policy</Heading>
        </Box>

        <Box textAlign="justify">
          <Text>
            lorem ipsum dolor sit amet consectetur adipiscing elit ipsum amet qui eos velit quos minim eos cumque et sunt nulla eos dolor eu est atque fugiat optio sunt in eligendi animi culpa nulla culpa praesentium voluptate laborum pariatur eos ut laborum omnis adipiscing facere amet soluta cumque non reprehenderit nihil.
          </Text>
        </Box>
      </Box>
    </Box>
  )
}
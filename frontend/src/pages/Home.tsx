import { useState } from "react"
import type { ChangeEventHandler, FormEventHandler } from "react"
import { Field, Group, Input, Flex, IconButton, Text } from "@chakra-ui/react"
import { LuSearch } from "react-icons/lu"
import { InfoTip } from "../components/ui/toggle-tip"

type HomeProps = {
    searchError: string
    onUsernameInput: () => void
    onSearch: (username: string) => void
}

export default function Home({ searchError, onUsernameInput, onSearch }: HomeProps) {
    const [username, setUsername] = useState("")

    const handleUsernameChange: ChangeEventHandler<HTMLInputElement> = (event) => {
        const sanitised = event.target.value
            .replace(/[^a-zA-Z0-9_-]/g, "")
            .slice(0, 16)

        setUsername(sanitised)
        onUsernameInput()
    }

    const handleSubmit: FormEventHandler<HTMLFormElement> = (event) => {
        event.preventDefault()
        onSearch(username)
    }

    return (
        <Flex flex="1" align="center" justify="center">
            <form onSubmit={handleSubmit} style={{ width: "100%" }}>
                <Field.Root required w="100%" maxW="350px" mx="auto" invalid={!!searchError}>
                    <Group attached w="100%">
                        <Input zIndex={1} fontSize="md" placeholder="Enter a PSN username" value={username} onChange={handleUsernameChange} />
                        <IconButton variant="outline" aria-label="Search" type="submit" disabled={!username.trim()}>
                            <LuSearch />
                        </IconButton>
                    </Group>

                    <Field.HelperText textAlign="center" fontSize="sm">
                        Account must have gaming history set to public.
                        <InfoTip>
                            <Text fontSize="sm">
                                If you are the account owner: <br />
                                1. Go to Settings on your PlayStation. <br />
                                2. Select Users and Accounts → Privacy. <br />
                                3. Select "View and Customize Your Privacy Settings". <br />
                                4. Set "Who can see your gaming history" to "Anyone".
                            </Text>

                        </InfoTip>
                    </Field.HelperText>

                    <Field.ErrorText textAlign="center" fontSize="sm">{searchError}</Field.ErrorText>
                </Field.Root>
            </form>
        </Flex>
    )
}

import { useState } from "react"
import { Field, Group, Input, Flex, IconButton, Text } from "@chakra-ui/react"
import { LuRefreshCw } from "react-icons/lu"

export default function UpdateNpsso() {
    const [npsso, setNpsso] = useState("")
    const [error, setError] = useState("")
    const [success, setSuccess] = useState(false)
    const [isSubmitting, setIsSubmitting] = useState(false)

    const handleSubmit = async (e: React.FormEvent<HTMLFormElement>) => {
        e.preventDefault()
        if (!npsso.trim() || isSubmitting) return

        setError("")
        setSuccess(false)
        setIsSubmitting(true)

        try {
            const response = await fetch(
                "http://localhost:5199/api/update-npsso",
                {
                    method: "POST",
                    headers: {
                        "Content-Type": "application/json"
                    },
                    body: JSON.stringify({ npsso: npsso.trim() })
                }
            )

            if (!response.ok) {
                const data = await response.json().catch(() => null)
                setError(data?.message ?? "Failed to update NPSSO.")
                return
            }

            setNpsso("")
            setSuccess(true)
        } catch {
            setError("Unable to connect to the server.")
        } finally {
            setIsSubmitting(false)
        }
    }

    return (
        <Flex flex="1" align="center" justify="center">
            <form onSubmit={handleSubmit} style={{ width: "100%" }}>
                <Field.Root
                    required
                    w="100%"
                    maxW="350px"
                    mx="auto"
                    invalid={!!error}
                >
                    <Group attached w="100%">
                        <Input
                            zIndex={1}
                            fontSize="md"
                            type="password"
                            placeholder="Enter your NPSSO token"
                            value={npsso}
                            onChange={(e) => {
                                setNpsso(e.target.value)
                                setError("")
                                setSuccess(false)
                            }}
                        />

                        <IconButton
                            variant="outline"
                            aria-label="Update NPSSO"
                            type="submit"
                            loading={isSubmitting}
                            disabled={!npsso.trim()}
                        >
                            <LuRefreshCw />
                        </IconButton>
                    </Group>

                    <Field.HelperText textAlign="center" fontSize="sm">
                        Update the PlayStation authentication token.
                    </Field.HelperText>

                    <Field.ErrorText textAlign="center" fontSize="sm">
                        {error}
                    </Field.ErrorText>

                    {success && (
                        <Text color="green.500" textAlign="center" fontSize="sm">
                            NPSSO successfully updated!
                        </Text>
                    )}
                </Field.Root>
            </form>
        </Flex>
    )
}
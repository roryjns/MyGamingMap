import { IconButton, Menu, Portal } from "@chakra-ui/react"
import { LuMenu } from "react-icons/lu"

type MobileProfileMenuProps = {
    onTabChange: (tab: string) => void
    onToggleColorMode: () => void
}

export default function MobileProfileMenu({
    onTabChange,
    onToggleColorMode,
}: MobileProfileMenuProps) {
    return (
        <Menu.Root>
            <Menu.Trigger asChild>
                <IconButton variant="ghost" aria-label="Open menu">
                    <LuMenu />
                </IconButton>
            </Menu.Trigger>

            <Portal>
                <Menu.Positioner>
                    <Menu.Content
                        bg="bg"
                        borderWidth="1px"
                        borderColor="border"
                        boxShadow="lg"
                    >
                        <Menu.Item value="map" onClick={() => onTabChange("map")}>
                            Map
                        </Menu.Item>
                        <Menu.Item value="hall-of-fame" onClick={() => onTabChange("hall-of-fame")}>
                            Hall of Fame
                        </Menu.Item>
                        <Menu.Item value="tier-list" onClick={() => onTabChange("tier-list")}>
                            Tier List
                        </Menu.Item>
                        <Menu.Separator />
                        <Menu.Item value="color-mode" onClick={onToggleColorMode}>
                            Toggle Colour Mode
                        </Menu.Item>
                    </Menu.Content>
                </Menu.Positioner>
            </Portal>
        </Menu.Root>
    )
}

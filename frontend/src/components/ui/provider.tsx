"use client"

import {
  ChakraProvider,
  createSystem,
  defaultBaseConfig,
  defineConfig,
} from "@chakra-ui/react"

import {
  animationStyles,
  breakpoints,
  buttonRecipe,
  carouselSlotRecipe,
  cssVarsPrefix,
  cssVarsRoot,
  fieldSlotRecipe,
  globalCss,
  headingRecipe,
  inputRecipe,
  keyframes,
  layerStyles,
  linkRecipe,
  menuSlotRecipe,
  popoverSlotRecipe,
  progressCircleSlotRecipe,
  semanticTokens as defaultSemanticTokens,
  skeletonRecipe,
  spinnerRecipe,
  tabsSlotRecipe,
  textStyles,
  toastSlotRecipe,
  tokens as defaultTokens,
  tooltipSlotRecipe,
} from "@chakra-ui/react/theme"

import {
  ColorModeProvider,
  type ColorModeProviderProps,
} from "./color-mode"

// Keep Chakra's default button variants and sizing, while applying the app's
// existing dark-mode hover/active colours.
const appButtonRecipe = {
  ...buttonRecipe,
  base: {
    ...buttonRecipe.base,
    _hover: {
      _dark: {
        bg: "brand.dark_blue",
      },
    },
    _active: {
      _dark: {
        bg: "brand.dark_blue",
      },
    },
    _open: {
      _dark: {
        bg: "brand.dark_blue",
      },
    },
    _selected: {
      _dark: {
        bg: "brand.dark_blue",
      },
    },
  },
}

const config = defineConfig({
  preflight: true,
  cssVarsPrefix,
  cssVarsRoot,
  globalCss,
  theme: {
    breakpoints,
    keyframes,
    tokens: {
      ...defaultTokens,
      colors: {
        ...defaultTokens.colors,
        brand: {
          purple: { value: "#9a1dd4" },
          blue: { value: "#2e6db4" },
          green: { value: "#2adc95" },
          orange: { value: "#ed9810" },
          yellow: { value: "#f5d849" },
          red: { value: "#f75f66" },
          dark_blue: { value: "#132b47" },
        },
      },
    },
    semanticTokens: {
      ...defaultSemanticTokens,
      colors: {
        ...defaultSemanticTokens.colors,
        bg: {
          DEFAULT: {
            value: {
              _light: "#edf0f4f2",
              _dark: "#000b20f2 ",
            },
          },
        },
      },
    },
    textStyles,
    layerStyles,
    animationStyles,
    recipes: {
      button: appButtonRecipe,
      heading: headingRecipe,
      input: inputRecipe,
      link: linkRecipe,
      skeleton: skeletonRecipe,
      spinner: spinnerRecipe,
    },
    slotRecipes: {
      carousel: carouselSlotRecipe,
      field: fieldSlotRecipe,
      menu: menuSlotRecipe,
      popover: popoverSlotRecipe,
      progressCircle: progressCircleSlotRecipe,
      tabs: tabsSlotRecipe,
      toast: toastSlotRecipe,
      tooltip: tooltipSlotRecipe,
    },
  },
})

const system = createSystem(defaultBaseConfig, config)

export function Provider(props: ColorModeProviderProps) {
  return (
    <ChakraProvider value={system}>
      <ColorModeProvider {...props} />
    </ChakraProvider>
  )
}

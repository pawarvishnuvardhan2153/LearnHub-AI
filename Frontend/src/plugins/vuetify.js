import 'vuetify/styles'
import '@mdi/font/css/materialdesignicons.css'
import { createVuetify } from 'vuetify'
import {
  VAlert,
  VApp,
  VBtn,
  VBtnToggle,
  VCard,
  VCardActions,
  VCardText,
  VCardTitle,
  VChip,
  VDialog,
  VIcon,
  VList,
  VListItem,
  VMain,
  VMenu,
  VNavigationDrawer,
  VProgressCircular,
  VSelect,
  VSpacer,
  VTextarea,
  VTextField,
} from 'vuetify/components'
import { Ripple } from 'vuetify/directives'

export default createVuetify({
  components: {
    VAlert,
    VApp,
    VBtn,
    VBtnToggle,
    VCard,
    VCardActions,
    VCardText,
    VCardTitle,
    VChip,
    VDialog,
    VIcon,
    VList,
    VListItem,
    VMain,
    VMenu,
    VNavigationDrawer,
    VProgressCircular,
    VSelect,
    VSpacer,
    VTextarea,
    VTextField,
  },
  directives: { Ripple },
  theme: {
    defaultTheme: 'learnhubLight',
    themes: {
      learnhubLight: { dark: false, colors: { primary: '#5b5bd6', secondary: '#8d8bb4', background: '#f6f7fb', surface: '#ffffff', success: '#238a6b', error: '#c85252' } },
      learnhubDark: { dark: true, colors: { primary: '#a5a4ff', secondary: '#b9b7d1', background: '#11121a', surface: '#1b1c27', 'on-background': '#ececf4', 'on-surface': '#ececf4', success: '#62c9a4', error: '#f18a8a' } },
    },
  },
})

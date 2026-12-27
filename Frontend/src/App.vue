<script setup>
import { ref, watch } from 'vue'
import { useTheme } from 'vuetify'
import { useAuthStore } from '@/stores/authStore'
const auth = useAuthStore()
const theme = useTheme()
function readStoredTheme() {
  try { return localStorage.getItem('learnhub-theme') } catch { return null }
}
const storedTheme = readStoredTheme()
const dark = ref(storedTheme === 'dark' || (storedTheme !== 'light' && window.matchMedia('(prefers-color-scheme: dark)').matches))
watch(dark, (enabled) => {
  theme.global.name.value = enabled ? 'learnhubDark' : 'learnhubLight'
  document.documentElement.dataset.theme = enabled ? 'dark' : 'light'
  try { localStorage.setItem('learnhub-theme', enabled ? 'dark' : 'light') } catch { /* theme still applies for this session */ }
}, { immediate: true })
</script>

<template>
  <v-app>
    <v-btn class="theme-toggle" :icon="dark ? 'mdi-weather-sunny' : 'mdi-weather-night'" :aria-label="dark ? 'Switch to light mode' : 'Switch to dark mode'" :title="dark ? 'Light mode' : 'Dark mode'" variant="elevated" size="small" @click="dark = !dark" />
    <div v-if="auth.isInitializing" class="auth-loading" role="status"><v-progress-circular indeterminate color="primary" /> Restoring your session…</div>
    <router-view v-else />
  </v-app>
</template>

<script setup>
import { computed, ref } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useAuthStore } from '@/stores/authStore'
import { emailError as validateEmail, loginPasswordError } from '@/utils/authValidation'

const auth = useAuthStore()
const route = useRoute()
const router = useRouter()
const email = ref('')
const password = ref('')
const showPassword = ref(false)
const attempted = ref(false)
const emailError = computed(() => validateEmail(email.value))
const passwordError = computed(() => loginPasswordError(password.value))

async function submit() {
  attempted.value = true
  if (emailError.value || passwordError.value || auth.isLoading) return
  try {
    await auth.login(email.value, password.value)
    const redirect = typeof route.query.redirect === 'string' && route.query.redirect.startsWith('/') && !route.query.redirect.startsWith('//')
      ? route.query.redirect : '/'
    await router.replace(redirect)
  } catch { /* the store displays the error */ }
}
</script>

<template>
  <main class="auth-page">
    <div class="auth-card">
      <div class="auth-brand"><div class="brand-mark"><v-icon icon="mdi-lightbulb-on-outline" /></div><strong>LearnHub <span>AI</span></strong></div>
      <h1>Welcome back</h1>
      <p>Sign in to continue learning where you left off.</p>
      <v-alert v-if="route.query.registered === '1'" type="success" variant="tonal" density="compact" class="auth-alert">Account created. Sign in to get started.</v-alert>
      <v-alert v-if="route.query.reason === 'expired'" type="info" variant="tonal" density="compact" class="auth-alert">Your session expired. Please sign in again.</v-alert>
      <v-alert v-if="auth.error && auth.error !== 'Your session has expired. Please sign in again.'" type="error" variant="tonal" density="compact" class="auth-alert">{{ auth.error }}</v-alert>
      <form novalidate @submit.prevent="submit">
        <v-text-field v-model="email" label="Email" type="email" autocomplete="email" variant="outlined" density="comfortable" :error-messages="attempted && emailError ? [emailError] : []" />
        <v-text-field v-model="password" label="Password" :type="showPassword ? 'text' : 'password'" autocomplete="current-password" variant="outlined" density="comfortable" :append-inner-icon="showPassword ? 'mdi-eye-off-outline' : 'mdi-eye-outline'" :error-messages="attempted && passwordError ? [passwordError] : []" @click:append-inner="showPassword = !showPassword" />
        <v-btn color="primary" type="submit" block size="large" :loading="auth.isLoading" :disabled="auth.isLoading">Sign in</v-btn>
      </form>
      <div class="auth-switch">New here? <router-link to="/register">Create an account</router-link></div>
    </div>
  </main>
</template>

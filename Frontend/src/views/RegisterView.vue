<script setup>
import { computed, ref } from 'vue'
import { useRouter } from 'vue-router'
import { useAuthStore } from '@/stores/authStore'
import { emailError as validateEmail, registrationPasswordError, confirmationError as validateConfirmation } from '@/utils/authValidation'

const auth = useAuthStore()
const router = useRouter()
const email = ref('')
const password = ref('')
const confirmPassword = ref('')
const showPassword = ref(false)
const attempted = ref(false)
const emailError = computed(() => validateEmail(email.value))
const passwordError = computed(() => registrationPasswordError(password.value))
const confirmationError = computed(() => validateConfirmation(password.value, confirmPassword.value))

async function submit() {
  attempted.value = true
  if (emailError.value || passwordError.value || confirmationError.value || auth.isLoading) return
  try {
    await auth.register(email.value, password.value)
    await router.replace({ name: 'login', query: { registered: '1' } })
  } catch { /* backend validation details are shown by the store */ }
}
</script>

<template>
  <main class="auth-page">
    <div class="auth-card">
      <div class="auth-brand"><div class="brand-mark"><v-icon icon="mdi-lightbulb-on-outline" /></div><strong>LearnHub <span>AI</span></strong></div>
      <h1>Create your account</h1>
      <p>Save your conversations and pick up from any session.</p>
      <v-alert v-if="auth.error" type="error" variant="tonal" density="compact" class="auth-alert">{{ auth.error }}</v-alert>
      <form novalidate @submit.prevent="submit">
        <v-text-field v-model="email" label="Email" type="email" autocomplete="email" variant="outlined" density="comfortable" :error-messages="attempted && emailError ? [emailError] : []" />
        <v-text-field v-model="password" label="Password" :type="showPassword ? 'text' : 'password'" autocomplete="new-password" variant="outlined" density="comfortable" :append-inner-icon="showPassword ? 'mdi-eye-off-outline' : 'mdi-eye-outline'" :error-messages="attempted && passwordError ? [passwordError] : []" @click:append-inner="showPassword = !showPassword" />
        <v-text-field v-model="confirmPassword" label="Confirm password" :type="showPassword ? 'text' : 'password'" autocomplete="new-password" variant="outlined" density="comfortable" :error-messages="attempted && confirmationError ? [confirmationError] : []" />
        <p class="auth-hint">The backend requires 12+ characters, uppercase, lowercase, a number, and a symbol.</p>
        <v-btn color="primary" type="submit" block size="large" :loading="auth.isLoading" :disabled="auth.isLoading">Create account</v-btn>
      </form>
      <div class="auth-switch">Already have an account? <router-link to="/login">Sign in</router-link></div>
    </div>
  </main>
</template>

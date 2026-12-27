export const emailError = (value) => /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value.trim()) ? '' : 'Enter a valid email address.'
export const loginPasswordError = (value) => value ? '' : 'Enter your password.'
export const registrationPasswordError = (value) => value.length >= 12 ? '' : 'Use at least 12 characters.'
export const confirmationError = (password, confirmation) => password === confirmation ? '' : 'Passwords do not match.'

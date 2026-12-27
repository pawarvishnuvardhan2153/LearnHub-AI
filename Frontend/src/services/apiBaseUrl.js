const configuredBaseUrl = import.meta.env.VITE_API_BASE_URL

// Unset keeps local development; an explicit empty value selects same-origin Vercel rewrites.
export const apiBaseUrl = (configuredBaseUrl === undefined ? 'http://localhost:5080' : configuredBaseUrl).replace(/\/$/, '')

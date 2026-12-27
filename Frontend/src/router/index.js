import { createRouter, createWebHistory } from 'vue-router'
import { setSessionExpiredHandler, useAuthStore } from '@/stores/authStore'

const router = createRouter({
  history: createWebHistory(import.meta.env.BASE_URL),
  routes: [
    { path: '/login', name: 'login', component: () => import('@/views/LoginView.vue'), meta: { guest: true } },
    { path: '/register', name: 'register', component: () => import('@/views/RegisterView.vue'), meta: { guest: true } },
    { path: '/profile', name: 'profile', component: () => import('@/views/ProfileView.vue'), meta: { requiresAuth: true } },
    { path: '/approvals', name: 'approvals', component: () => import('@/views/ApprovalsView.vue'), meta: { requiresAuth: true } },
    { path: '/study-tasks', name: 'study-tasks', component: () => import('@/views/StudyTasksView.vue'), meta: { requiresAuth: true } },
    { path: '/evaluations', name: 'evaluations', component: () => import('@/views/EvaluationsView.vue'), meta: { requiresAuth: true } },
    { path: '/study-plan', name: 'study-plan', component: () => import('@/views/StudyPlanView.vue'), meta: { requiresAuth: true } },
    { path: '/memory', name: 'memory', component: () => import('@/views/MemorySettingsView.vue'), meta: { requiresAuth: true } },
    { path: '/documents', name: 'documents', component: () => import('@/views/DocumentsView.vue'), meta: { requiresAuth: true } },
    { path: '/documents/:id', name: 'document-details', component: () => import('@/views/DocumentDetailsView.vue'), meta: { requiresAuth: true } },
    { path: '/semantic-search', name: 'semantic-search', component: () => import('@/views/SemanticSearchView.vue'), meta: { requiresAuth: true } },
    { path: '/', name: 'chat-home', component: () => import('@/views/ChatView.vue'), meta: { requiresAuth: true } },
    { path: '/chat/:id', name: 'chat-conversation', component: () => import('@/views/ChatView.vue'), meta: { requiresAuth: true } },
    { path: '/:pathMatch(.*)*', redirect: '/' },
  ],
})

setSessionExpiredHandler(() => router.currentRoute.value.meta.requiresAuth
  ? router.replace({ name: 'login', query: { reason: 'expired', redirect: router.currentRoute.value.fullPath } })
  : Promise.resolve())

router.beforeEach(async (to) => {
  const auth = useAuthStore()
  await auth.initializeSession()
  if (to.meta.requiresAuth && !auth.isAuthenticated) {
    return { name: 'login', query: { redirect: to.fullPath } }
  }
  if (to.meta.guest && auth.isAuthenticated) return { name: 'chat-home' }
})

export default router

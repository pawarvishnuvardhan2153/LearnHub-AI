# LearnHub AI frontend

The app has a global light/dark switch in the corner of every page. It starts with the system preference unless a choice was saved, and remembers the chosen theme in browser localStorage. Theme storage contains no account or conversation data.

Vue 3, Vuetify 3, Pinia, Vue Router, Fetch API, and Vitest. This project remains in JavaScript as requested. The frontend uses the ASP.NET Core API; it does not contain signing keys, model keys, database access, or authentication authority.

## Local setup

Use Node.js 20.19+ or 22.12+. Start the backend at `http://localhost:5080` with its database configured, then run:

```sh
npm install
npm run dev
```

Open `http://localhost:5173`. `.env.example` defines the only public configuration value, `VITE_API_BASE_URL=http://localhost:5080`. Copy it to `.env` if the backend address differs. The backend CORS origin must include the exact frontend origin and allow credentials. Use `localhost` for both hosts in development so its `SameSite=Strict` cookies work.

```sh
npm run build
npm run test
```

## Authentication flow

The router restores the session once before entering a route. It calls `POST /api/auth/refresh` with the browser's HttpOnly refresh cookie and CSRF header. A successful response supplies an access token and user for Pinia memory. A failed or absent refresh session sends protected routes to `/login`. `/login` and `/register` are public; `/`, `/chat/:id`, and `/profile` are protected. A successful login returns to the requested protected URL. Registration returns to login.

The access token stays in memory and is never written to localStorage or sessionStorage. JavaScript never reads the HttpOnly refresh cookie. Login, refresh, and logout use `credentials: include`. The API's `GET /api/auth/csrf` returns `{ requestToken }` and sets the antiforgery cookie; the frontend sends `X-CSRF-TOKEN: <requestToken>` on login, refresh, and logout. Registration does not require this header in the current backend controller. The refresh cookie is named `lhai.refresh`, is HttpOnly, has `SameSite=Strict`, and has path `/api/auth`. The frontend does not use the cookie name directly.

Conversation requests and SSE POSTs send `Authorization: Bearer <accessToken>`. On a 401 before reading a response body, the client shares one refresh promise across concurrent requests and retries each failed request once. A stream that has already delivered content is never replayed automatically. If refresh fails, the token and chat state are cleared and the user is sent to login with a session-expired message. Logout clears chat state, aborts active streams, and asks the API to revoke its refresh session. Route guards improve navigation; the backend remains responsible for authorization and ownership.

## Auth API contract

| Method | Route | Request | Response |
| --- | --- | --- | --- |
| GET | `/api/auth/csrf` | Cookie credentials | `{ requestToken }` plus antiforgery cookie |
| POST | `/api/auth/register` | `{ email, password }` | `201 { id, email }` or `400` ProblemDetails |
| POST | `/api/auth/login` | `{ email, password }`, CSRF header, cookie credentials | `{ accessToken, expiresIn, user: { id, email, role } }` plus refresh cookie |
| POST | `/api/auth/refresh` | CSRF header, cookie credentials | Same body as login plus rotated refresh cookie |
| POST | `/api/auth/logout` | CSRF header, cookie credentials | `204` and refresh cookie cleared |
| GET | `/api/auth/me` | Bearer token | `{ id, email, role }` |

The backend requires passwords of at least 12 characters with uppercase, lowercase, a digit, and a non-alphanumeric character. The registration page checks email, minimum length, and confirmation locally, then shows the backend's full validation details. Login failures show a friendly message.

## Conversations and streaming

| Method | Route | Purpose |
| --- | --- | --- |
| GET | `/api/conversations?page=1&pageSize=100` | Paginated summaries; all pages are loaded |
| POST | `/api/conversations` | Create `{ title }` |
| GET | `/api/conversations/{id}` | Conversation and saved messages |
| PATCH | `/api/conversations/{id}` | Rename `{ title }` |
| DELETE | `/api/conversations/{id}` | Delete |
| POST | `/api/conversations/{id}/messages/stream` | Stream `{ content }` as SSE |

The existing SSE parser handles `message_saved`, `delta`, `done`, and `error`. The store uses temporary message IDs until `message_saved`, keeps partial text when stopped, and keeps streams attached to their original conversation. The sidebar searches, sorts, creates, opens, renames, and deletes saved conversations. `/chat/:id` restores a conversation after refresh. No browser storage is the source of truth for conversations.

## Document library

Open **Documents** from the chat sidebar or profile. `/documents` lists the signed-in user's files, supports filename search, drag and drop, and the file picker. `/documents/:id` shows extracted text grouped by page. Deletion requires confirmation. Upload and deletion refresh the list. Loading, empty, success, and error states are shown in the page.

The file picker accepts PDF (`.pdf`), plain text (`.txt`), and Markdown (`.md`). The frontend checks extension, browser MIME type, nonempty content, and the default 5 MiB limit. When a browser omits a MIME type, the client supplies the type required by the backend. The backend performs its own validation. Upload uses `FormData` with one field named `file`; the client does not set multipart `Content-Type`, allowing the browser to generate its boundary. Fetch does not expose upload progress, so the UI shows an indeterminate “Uploading and processing” indicator until the backend responds. The backend extracts text synchronously before returning `201`.

| Method | Route | Result |
| --- | --- | --- |
| POST | `/api/documents` | Multipart `file` → `201` document summary |
| GET | `/api/documents` | Array of the current user's summaries |
| GET | `/api/documents/{id}` | Summary plus `pages: [{ pageNumber, content }]` |
| DELETE | `/api/documents/{id}` | `204` |

All document requests use the shared authenticated client and its one-time 401 refresh handling. No `UserId` is sent; the backend scopes requests to the Bearer token. Pinia stores only the current account's document summaries and selected details. Logout and account changes abort pending document requests and clear that state. Extracted text uses Vue interpolation in a `<pre>` element; it is never inserted as HTML.

To test locally, sign in, upload a small `.txt`, `.md`, or text-based `.pdf` file, open its pages, then delete it. Run `npm run test` for file validation, multipart, store, routing, confirmation, and text-rendering checks.

## Indexing and semantic search

Open a document to see its index status and an **Index document** action. The status endpoint reports `not_indexed`, `indexing`, `indexed`, or `failed`, plus chunk count, model ID, and whether the last attempt failed. The UI shows an indeterminate indicator while indexing and polls the status when another request is already indexing. It disables duplicate indexing requests. A failed attempt shows the backend error and a retry action. Re-indexing calls the same endpoint; the backend keeps the previous published index until the new generation succeeds.

Open **Semantic Search** from the chat sidebar or Documents page. Enter a natural language query, optionally select one of your documents, and choose 1–20 results. Results appear in descending similarity order with the file name, page number, matching passage, and a link to document details. Similarity measures ranking closeness; it is not answer accuracy. An empty result means no indexed passages matched the query or filter.

| Method | Route | Request / result |
| --- | --- | --- |
| POST | `/api/documents/{id}/index` | `{ documentId, chunkCount, status: "indexed" }` |
| GET | `/api/documents/{id}/index-status` | `{ documentId, status, chunkCount, model, lastAttemptFailed }` |
| POST | `/api/search/semantic` | `{ query, topK, documentId: null or UUID }` → `{ results: [{ chunkId, documentId, fileName, pageNumber, content, similarity }] }` |

The backend default limits are 1,000 query characters and `topK` 1–20. All requests use the same Bearer client and access-token refresh as chat and documents. The backend verifies document ownership. Pinia holds search inputs, results, loading state, and errors; it cancels an old search when a new one begins and ignores late responses. Logout or account change aborts pending search and indexing requests and clears user-specific state. Result passages are rendered with Vue text interpolation, not raw HTML.

## RAG chat and citations

In the chat composer, choose **Normal chat** or **Document chat**. Document chat loads the current user's indexed documents, lets you select several, and disables sending until at least one is selected. Selected documents appear as removable chips. Index a document from its details page when it is missing from the picker.

The same authenticated streaming endpoint receives `{ content, mode: "chat" | "rag", documentIds }`. Normal chat sends an empty document ID array. Document chat sends only the selected indexed IDs. The backend checks ownership and performs retrieval. The frontend does not generate embeddings or access model credentials.

The SSE parser accepts `message_saved`, `sources`, `delta`, `done`, and `error`. Source records are attached to the assistant message whose stream produced them. Saved message citations are normalized when conversation history loads, so reopening a chat restores labels, filenames, page numbers, and excerpts. A cited `[S1]` label is linked only when it matches a source label on that message. Clicking it shows a source preview and scrolls to its card. Excerpts render as Vue text; assistant Markdown remains sanitized. Source cards navigate only for a validated internal document ID. A deleted source keeps its saved excerpt and shows that the original is unavailable when the backend returns a null document ID.

Pinia holds the chat mode, selected document IDs, available indexed documents, citations on messages, and retrieval loading state. Logout clears those values along with conversations and document state. Existing stop generation and conversation switching behavior remain in place.

Known limitation: source availability after a document is deleted depends on the backend returning `documentId: null` in saved citations. A source card with an old document ID may open a document page that reports it unavailable.

## File responsibilities

- `src/services/authService.js`: CSRF handshake and auth endpoints.
- `src/stores/authStore.js`: in-memory user and token, startup restoration, shared refresh, logout, and expired-session handling.
- `src/services/chatService.js`: protected conversation requests, one retry after refresh, normalization, and SSE parsing.
- `src/services/apiClient.js`: shared Bearer requests and one-time refresh retry for chat and documents.
- `src/services/documentService.js` and `src/utils/documentFiles.js`: multipart transport, response normalization, and file validation.
- `src/stores/documentStore.js`: document list, details, upload, delete, error states, and account reset.
- `src/services/semanticSearchService.js`, `src/utils/semanticSearch.js`, and `src/stores/semanticSearchStore.js`: authenticated semantic request, query validation, cancellation, and result state.
- `src/views/SemanticSearchView.vue` and `src/components/search/SearchResultCard.vue`: search form and ranked passage cards.
- `src/components/documents/DocumentIndexPanel.vue`: status, progress, retry, and re-index controls.
- `src/views/DocumentsView.vue`, `DocumentDetailsView.vue`, and `src/components/documents/`: library, upload, cards, details, and confirmation UI.
- `src/stores/chatStore.js`: conversation state, optimistic messages, stream cancellation, and account-change reset.
- `src/router/index.js`: public and protected routes, redirect after restoration.
- `src/views/LoginView.vue`, `RegisterView.vue`, `ProfileView.vue`: authentication screens.
- `src/views/ChatView.vue` and `src/components/chat/ChatSidebar.vue`: chat shell and account menu.
- `src/utils/authValidation.js`: shared form checks.
- `src/**/*.test.js`: API, auth, route, chat, and streaming regression tests.

AI Markdown is rendered with HTML disabled and DOMPurify sanitization in `ChatMessage.vue`.

## Known limitations

- The backend health endpoint responded during Phase 4 verification, and unauthenticated `GET /api/documents` returned the expected 401. No account credentials were supplied for a live authenticated upload round trip. The document API shape was checked against the backend controller and DTOs.
- The backend limits the document list to 100 items by default. The current UI displays that returned set; it has no document pagination.
- Scanned PDFs need OCR, which the backend does not support. The backend also limits PDFs to 100 pages and extracted text to one million characters by default.
- If the backend is unavailable during logout, the frontend clears its state but cannot revoke the server's HttpOnly refresh cookie. The user sees an error; retry logout when the backend is available.
- Tokens are kept per browser tab. A fresh tab restores its own session through the refresh cookie.
- The backend does not expose its configured semantic limits to the frontend. The UI uses the backend defaults (1,000 characters and topK 1–20); a backend override may produce a validation error until the UI is configured to match.
- Indexing runs on the backend and provides no percentage or per-chunk progress. The UI shows an indeterminate state. Search requires the local embedding model and a ready document index; the frontend does not create embeddings.

## Phases 7 and 8

Memory is explicit and off by default. Manage it at /memory. Enabled preferences are added to later chat prompts; deleting them does not rewrite past answers. Chat has a read-only tools toggle, off by default. Tool activity uses tool_started and tool_finished SSE events and is restored from message history. The backend allows only calculate, date/time, owner-scoped document and conversation listing, and owner-scoped semantic search. In document chat, tool access is limited to calculate and date/time so selected-document restrictions remain intact. See the backend README for migration and API details.

## Phases 9 and 10: MCP status and Study Plan

Profile shows the authenticated MCP status and approved tool list. The server is configured only on the backend; the UI cannot register arbitrary servers. The Study Plan page at /study-plan accepts a topic, 1–30 days and 1–5 owned indexed documents. It loads document index status, displays an indeterminate progress bar during the single POST, supports request cancellation, and renders the completed plan, steps and source links back to document details. Previous runs are listed from the owner scoped workflow API. The Pinia workflow store aborts active generation and clears results on logout or account change; stale responses are ignored. Vue interpolates generated text without executing HTML.

The service uses JWT authenticated requests and sends an Idempotency-Key per generation. The API returns a completed preview; the frontend does not claim live step progress. MCP is disabled by default. See the backend README for MCP configuration, workflow contracts, migration and security boundaries. This frontend remains JavaScript because the existing Vue project is JavaScript; no framework conversion was introduced.

## Phases 11–14: approvals, recovery and evaluations

Profile links to /approvals, /study-tasks and /evaluations and shows a badge for unexpired pending approvals. The Study Plan page displays saved checkpoint times, current step and safe failure code. It offers resume only when the API says a run is recoverable and lets the user cancel an eligible run. A completed plan can create a study task *proposal*; approval is a separate explicit action. The Approvals page displays exact tasks and expiry, requires confirmation before approving, and supports rejection. The Study Tasks page lists owned tasks and toggles Pending/Completed. These pages use the JWT authenticated API client and Vue text interpolation for generated content.

The Evaluations page creates and edits owner scoped golden cases, selects up to ten enabled cases, and runs deterministic checks. The LLM judge option displays an extra confirmation because it uses model quota. The dashboard renders totals, pass/fail counts, available average scores and latency from the API; unavailable scores are shown as Unavailable. Historical runs are available from the list. See the backend README for the complete API contract and rubric.

Relevant files: src/services/approvalService.js, evaluationService.js and workflowService.js hold HTTP contracts; src/stores/approvalStore.js, evaluationStore.js and workflowStore.js hold user scoped state, abort in-flight requests on logout, and ignore stale responses; src/views/ApprovalsView.vue, StudyTasksView.vue, EvaluationsView.vue and StudyPlanView.vue render the flows. src/router/index.js protects these routes. Existing JavaScript/Vuetify conventions were retained.

Start locally with npm install, npm run build, npm run test, then npm run dev. First start and migrate the backend against a confirmed development database. The UI does not grant permissions; the backend checks ownership on every operation. Checkpoint status is fetched as a snapshot, so there is no invented live step progress. The judge is optional and model-dependent. PostgreSQL concurrency and live Groq outputs require manual verification in the designated development environment.

## Future Vercel deployment

The root vercel.json routes /api/* to the configured Render API host and falls back to index.html for Vue Router SPA routes. Before a future deployment, replace the explicit REPLACE_WITH_RENDER_HOST placeholder with the real Render hostname. In Vercel set VITE_API_BASE_URL to an empty string for same-origin requests through that rewrite. Local .env.example keeps VITE_API_BASE_URL=http://localhost:5080. Never put private credentials in VITE_* variables.

The same-origin rewrite preserves the HttpOnly refresh cookie and CSRF flow. Direct browser calls from Vercel to Render are cross-site and may block the API Strict refresh cookie. The frontend CI workflow runs npm ci, tests, and the production build without deploying. See the backend repository DEPLOYMENT.md for the full manual checklist.

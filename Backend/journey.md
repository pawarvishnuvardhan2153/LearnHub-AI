# LearnHub AI development journey

This file records implemented work phase by phase. The project is currently a .NET 10 modular monolith: separate Domain, Application, Infrastructure, API, and test projects are built and run as one application.

## Phase 1 - Chat API and streaming

Status: implemented.

- Created `LearnHubAI.sln` and the Domain, Application, Infrastructure, API, and xUnit test projects targeting .NET 10.
- Added a framework-independent chat message model and role enum.
- Added `IChatProvider` and `ChatService` for request validation, system prompt insertion, history bounds, and cancellation.
- Added the deterministic mock provider and Groq-compatible streaming provider using `HttpClient` and provider SSE parsing.
- Added `GET /health`, `POST /api/chat/stream`, and the SSE `delta`, `done`, and safe `error` contract.
- Added request size limits, per-IP rate limiting, configurable CORS, safe exception handling, and a three-minute provider timeout.
- Added Swagger UI for local development, a local HTTP launch profile, and documented user-secrets setup for Groq.
- Added xUnit coverage for valid and invalid chat requests, limits, mock streaming, cancellation, and provider failure.

## Phase 2 - PostgreSQL conversations and server-owned context

Status: implemented in code; the configured database reports the migration as applied.

### Architecture and persistence

- Added Domain `Conversation` and `ConversationMessage` entities plus user/assistant role and streaming/completed/cancelled/failed status values. Domain has no EF Core dependency.
- Added `IConversationStore`, conversation DTOs, `ConversationService`, and configurable message/context/output/pagination limits in Application.
- Added `AppDbContext`, Fluent API configurations, `EfConversationStore`, and Npgsql registration in Infrastructure.
- Added `Phase2ConversationPersistence` migration with `Conversations` and `Messages`, UUID keys, UTC timestamp columns, cascade delete, the unique conversation/sequence index, and the conversation updated-time index.
- Added a local dotnet tool manifest pinned to `dotnet-ef` 10.0.15 and EF Core Design/Npgsql packages compatible with the .NET 10 project.

### API and chat flow

- Added create, paginated list, detail, rename, delete, and conversation message streaming endpoints under `/api/conversations`.
- New conversations start as `New conversation`; the first user message produces a deterministic title from its text.
- The message stream persists the user message and a streaming assistant row before provider generation, sends `message_saved`, streams bounded deltas, persists completed output, then sends `done`.
- On request cancellation, a fresh bounded cleanup token persists partial output with `Cancelled`; provider failures persist partial output with `Failed` and become safe SSE errors after streaming begins.
- Model context is loaded from PostgreSQL. It excludes non-completed assistant responses, applies message and approximate character limits, preserves the newest question, and adds the server-controlled system prompt.
- Short transactions surround start and finish operations. A conversation row lock prevents two concurrent generations for the same conversation; the unique sequence index provides an additional integrity guard.
- On startup, if a connection string is configured and the database is reachable with migrations applied, leftover streaming assistant rows are marked failed. Recovery errors are logged without connection details and do not prevent API/Swagger startup.

### Verification and database status

- NuGet restore completed.
- EF Core migration generation completed with the EF 10 tool.
- Unit tests passed: 18 passed, 0 failed.
- Final `dotnet restore`, `dotnet build`, and `dotnet test` completed successfully: build had 0 warnings/errors; tests had 18 passed and 0 failed.
- Swagger document smoke check listed the Phase 1 and Phase 2 endpoints.
- A later user-requested `dotnet-ef database update` succeeded outside the sandbox against the API-configured connection. No connection value was displayed; EF confirmed the database is up to date.
- Fixed the stream-start sequence lookup after a pasted EF translation exception by replacing `DefaultIfEmpty().MaxAsync()` with nullable `MaxAsync`. Isolated build passed with 0 warnings/errors; all 18 unit tests passed.
- The first startup verification encountered an authentication failure. After the user updated the setting, a read-only EF migration metadata check succeeded and reported the Phase 2 migration as applied. This run did not apply it. No PostgreSQL CRUD/streaming integration test ran; compatibility is not claimed from unit tests alone.

### Remaining manual setup

1. Confirm that the configured database is the intended development database.
2. The read-only migration check reports Phase 2 as applied, so no migration update is needed if that status matches the intended database.
3. Run a PostgreSQL CRUD/streaming integration test against an explicitly designated test database when one is available.
4. Run `dotnet restore`, `dotnet build`, and `dotnet test` after subsequent changes.

## Phase 3 - Identity and conversation ownership

- Added ASP.NET Core Identity accounts with GUID IDs, User/Admin roles, strong password policy, unique normalized email, login lockout and per-IP rate limiting.
- Added 15-minute signed JWTs, hashed opaque refresh sessions, transactional rotation, reuse-family revocation, logout revocation and an HttpOnly refresh cookie.
- Added `GET /api/auth/csrf`, register, login, refresh, logout and authenticated current-user endpoints. Cookie operations validate antiforgery tokens.
- Added nullable `Conversations.UserId`; all conversation CRUD and message streaming now require JWT authentication and filter by owner ID. Cross-user and unowned conversations return 404.
- Generated `Phase3IdentityAndOwnership` EF migration with Identity, refresh-session and ownership schema. It was not applied to Supabase. Existing data remains intact; explicit ownership backfill is documented in README.
- Added HTTP integration tests with SQLite for Identity, CSRF, JWT, refresh and ownership, alongside Phase 1/2 tests. PostgreSQL compatibility still requires a development database check.
- Verification: `dotnet restore` passed, isolated solution build passed with 0 warnings/errors, all 21 tests passed, and EF reported no pending model changes. No live database migration or connection was attempted in this phase.

## Phase 4 - Document upload and ingestion

- Added JWT protected multipart PDF, TXT and Markdown upload with owner-scoped list, detail and delete endpoints.
- Added `Documents` and `DocumentPages` domain entities, EF configurations, focused persistence and text-extraction interfaces, and the `Phase4DocumentIngestion` migration. The migration does not change conversations and was not applied to Supabase.
- Used PdfPig for PDF page extraction and strict UTF-8 decoding for TXT/Markdown. Original files are not retained. Upload bytes, pages, extracted characters and concurrent extraction are bounded.
- Added isolated SQLite HTTP tests covering valid PDF/TXT/Markdown, empty/oversized/unsupported/malformed files, authorization and ownership, page deletion, storage failure and cancellation. PostgreSQL verification remains a manual development-database step.
- A live upload log showed PostgreSQL rejecting a NUL byte in PDF-extracted text. Added text cleaning before persistence and regression tests for NUL/control-only content. No migration changed, and no live database command was run for this fix.
- Verification after the fix: restore passed, isolated solution build passed with zero warnings/errors, all 27 tests passed, and EF had previously reported no pending model changes. No Supabase migration was applied in this work.

## Phase 5 - Embeddings and semantic search

- Added token-aware chunking of stored document pages with overlap, blank-page skipping, and hard token and chunk limits.
- Added a local, pinned all-MiniLM-L6-v2 ONNX adapter with attention-mask mean pooling and normalized 384-dimensional embeddings. The model assets are installed separately and ignored by Git.
- Added `DocumentChunks` and `DocumentIndexStates`, pgvector mappings, owner-filtered exact cosine search, and the generated `Phase5SemanticIndex` migration. It was not applied to Supabase.
- Added authenticated index, status, and semantic-search endpoints. Atomic generation replacement retains the prior index if reindexing fails; concurrent attempts on one document are rejected.
- Added isolated tests for chunking, pooling, indexing, owner scope, reindexing, failure, recovery, cancellation and cascading deletion. SQLite is used for these tests; PostgreSQL production SQL requires a designated development database check.
- The ONNX model download was blocked by CDN DNS in this work environment. Real model inference remains unverified until the matching ONNX file is installed and a smoke check is run.
- Verification: solution restore and isolated build passed with zero warnings/errors; all 32 tests passed. EF generated the Phase 5 SQL offline and reported no pending model changes. No database connection or migration application was attempted.

## Phase 6 - RAG and source citations

- Extended the authenticated conversation stream with `chat` and `rag` modes and selected document IDs.
- Reused Phase 5 embeddings and owner-filtered pgvector search to retrieve bounded passages for a dedicated grounded prompt builder.
- Added server-generated `sources` SSE events and validated source-label mapping. Unknown labels are replaced with `(uncited)` before persistence; no-evidence questions avoid a Groq request.
- Added citation snapshots with nullable document/chunk links. Message deletion cascades to citations; deleting source documents leaves historical file name, page and excerpt snapshots readable.
- Generated `20261226132834_Phase6RagCitations` without applying it to Supabase.
- Added deterministic tests for selected-document retrieval, source-label validation, ownership rejection and no-evidence behavior. PostgreSQL/pgvector and live Groq verification remain manual development-environment steps.

## Current architectural description

LearnHub AI is a modular monolith with a separate local stateless MCP tool process. The backend projects are compile-time modules, and the API owns the business database and authorization. Workflow leases protect resumption, while approvals protect task creation. Cloud deployment remains out of scope.

## Phase 7 - Long-term user memory

- Added explicit owner-scoped memory CRUD, individual enable flags, and an account-level setting that defaults off.
- Stored bounded preference and learning-goal records separately from conversations; duplicate normalized text is disallowed per user.
- Added bounded enabled-memory selection to chat prompts as untrusted preference data. The frontend offers a memory page and a user-confirmed save action.

## Phase 8 - Controlled local tools

- Added an allowlisted `IChatTool` registry for safe arithmetic, time zone lookup, owner-scoped document metadata and search, and owner-scoped conversation titles.
- Extended Groq transport for local `tool_calls` and matching `tool_call_id` results, with bounded rounds and tool executions.
- Added optional `tool_started` and `tool_finished` SSE events, metadata-only audit storage, and frontend activity display and toggle.
- Generated `20261226134955_Phase7MemoryPhase8ToolAudit` without applying it to Supabase.

# Phase 9 — MCP integration

Added a separate stateless MCP stdio server with read only calculator and date/time tools. The authenticated API connects only to its configured local assembly, validates discovered tools, maps them under `mcp_` names in the existing chat tool registry, and exposes safe status and tool metadata. MCP is disabled by default.

# Phase 10 — controlled Study Plan

Added owner scoped workflow and step history, idempotent starts, bounded document retrieval, Groq or mock study plan generation, strict day and source validation, cancellation cleanup and abandoned run recovery. Added the authenticated workflow API and a Vue study plan page. Migration `Phase9McpPhase10Workflows` was generated for review and was not applied. See README for configuration, contracts and limits.

# Phase 11 — human approval

Added immutable, hashed study task proposals from saved plans, explicit approve/reject APIs, owner scoped task CRUD and a transactional one-time task execution path. The frontend now has Approvals and Study Tasks pages. No task is created until the owner approves.

# Phase 12 — durable workflow checkpoints

Added versioned checkpoints, saved request identity, current step, failure code, attempt budget and database leases. Resume revalidates selected documents and uses only complete saved model JSON. AwaitingApproval and Cancelled runs cannot resume. Added checkpoint and recovery controls to Study Plan history.

# Phase 13 — guardrails and reliability

Added configurable workflow/evaluation limits, bounded Groq header retries for 429 and transient errors, correlation IDs, safer error logging, authenticated evaluation rate limiting and a database readiness endpoint. Existing chat, RAG, tool and citation boundaries remain in place.

# Phase 14 — golden datasets and evaluation

Added owner scoped chat/RAG evaluation cases, isolated bounded runs, deterministic checks, optional validated LLM judge, saved case snapshots and dashboard metrics. Added Evaluations UI. Migration `20261226184756_Phase11ApprovalPhase12CheckpointsPhase14Evaluations` was generated for review and was not applied to Supabase.

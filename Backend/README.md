# LearnHub AI backend (Phases 1 to 14)

For GitHub and future hosting preparation, see [DEPLOYMENT.md](DEPLOYMENT.md). The guide is preparatory only; no deployment or automatic migration is configured.

ASP.NET Core 10 modular monolith with clean project boundaries, mock and Groq streaming providers, PostgreSQL conversation persistence, and Identity authentication.

## Run locally

The backend root `Dockerfile` targets .NET 10, publishes the API and MCP server, downloads the pinned Apache-2.0 embedding assets with SHA-256 verification, runs as the image's non-root user, and binds to Render's `PORT`. Build with `docker build -t learnhubai-api .`. It requires network access to NuGet and the pinned Hugging Face revision. Run `./scripts/get-embedding-model.ps1` on Windows when you need the same assets for local semantic indexing; binaries are intentionally excluded from Git.

`.github/workflows/ci.yml` runs restore, Release build, tests, the opt-in PostgreSQL integration test against a disposable PostgreSQL service, and Docker image build. It has no deployment step and uses no live Supabase or Groq credentials.

Install the .NET 10 SDK. Mock mode is the default and needs no Groq key. Configure the PostgreSQL connection string and Phase 3 JWT keys below before running the API:

```powershell
dotnet restore
dotnet tool restore
dotnet run --project src/LearnHubAI.Api
```

Listen at `http://localhost:5080`; open `http://localhost:5080/swagger` for the interactive Swagger UI. The root route lists the available endpoints and `GET /health` checks the API. CORS allows `http://localhost:5173`; configure additional origins with `Cors__Origins__0` and indexed entries.

## Groq setup

Create an API key in the Groq console, then check its current model catalog and your account for an available free tier model. Model availability and limits change. From the API project directory:

```powershell
cd src/LearnHubAI.Api
dotnet user-secrets init
dotnet user-secrets set "Groq:ApiKey" "YOUR_KEY"
dotnet user-secrets set "Groq:Model" "YOUR_AVAILABLE_MODEL_ID"
dotnet user-secrets set "ChatProvider:Mode" "Groq"
dotnet run
```

Environment variables `Groq__ApiKey`, `Groq__Model`, and `ChatProvider__Mode` also work. Never commit credentials. Groq uses its OpenAI-compatible `https://api.groq.com/openai/v1/chat/completions` endpoint.
## PostgreSQL and migrations

The API reads `ConnectionStrings:DefaultConnection`. Set it through user secrets from the API project directory; the value is not stored in appsettings:

```powershell
cd src/LearnHubAI.Api
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=learnhub;Username=learnhub;Password=YOUR_LOCAL_PASSWORD"
cd ../..
dotnet tool restore
dotnet tool run dotnet-ef migrations list --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api
```

The checked-in local tool manifest pins `dotnet-ef` to EF Core 10. `Microsoft.EntityFrameworkCore.Design` and `Npgsql.EntityFrameworkCore.PostgreSQL` are aligned to the .NET 10 / EF Core 10 provider line. Migrations are not applied automatically at API startup. Apply Phase 3 only after reviewing the intended database and the safe migration steps below.

### Start PostgreSQL locally with Docker

Choose a local development password in the current PowerShell session (keep it out of source control), then start PostgreSQL:

```powershell
$env:LEARNHUB_PG_PASSWORD = 'choose-a-local-password'
docker run --name learnhub-postgres -e POSTGRES_USER=learnhub -e POSTGRES_PASSWORD=$env:LEARNHUB_PG_PASSWORD -e POSTGRES_DB=learnhub -p 5432:5432 -d postgres:17
```

Use that local password in the user-secrets command above. To stop the container, run `docker stop learnhub-postgres`; to restart it, run `docker start learnhub-postgres`.

### Supabase PostgreSQL

Copy the connection parameters from the Supabase Dashboard's **Connect** panel and keep the password in user secrets. Supabase commonly displays a `postgresql://USER:PASSWORD@HOST:PORT/DATABASE` URI; Npgsql expects semicolon-separated `Host=...;Port=...;Database=...;Username=...;Password=...` key/value pairs, so translate the URI components instead of saving the URI as-is. Preserve the pooler username from the dashboard. Use a connection mode suitable for a persistent backend and enable TLS. For certificate verification, download the project CA certificate and configure Npgsql with `SSL Mode=VerifyFull;Root Certificate=PATH_TO_CA_CERTIFICATE`. Supabase documents that `SSL Mode=Require` encrypts traffic but does not verify the server certificate; see [Supabase connection and SSL guidance](https://supabase.com/docs/guides/database/connecting-to-postgres). The application validates the Npgsql string format at startup and logs a safe configuration message without printing its value.

## API and SSE

```http
POST http://localhost:5080/api/chat/stream
Content-Type: application/json

{"messages":[{"role":"user","content":"Explain dependency injection in C#"}]}
```

Only `user` and `assistant` roles are accepted. Messages start with user, alternate, and end with user; the server adds its own system prompt. Limits: 20 messages, 4,000 characters each, 64 KiB request body, 10 requests per client IP per minute, and 1,024 output tokens. Events are flushed as they arrive:

```text
event: delta
data: {"content":"A response chunk"}

event: done
data: {}

```

Failures after streaming starts use `event: error` with a safe message. Client cancellation ends quietly. Earlier validation errors use ProblemDetails.
## Phase 2 conversation API

Create a conversation (the title defaults to `New conversation`):

```http
POST /api/conversations
Content-Type: application/json
Authorization: Bearer <accessToken>

{"title":"New conversation"}
```

Returns `201` with `{ "id", "title", "createdAt", "updatedAt" }`. The first user message changes the default title to a deterministic short form of that message; no extra model call is made.

List conversations with bounded pagination: `GET /api/conversations?page=1&pageSize=20`. The response is `{ "items": [...], "page": 1, "pageSize": 20, "totalCount": 0 }`, sorted by `updatedAt` descending. Page size is 1–100.

- `GET /api/conversations/{id}` returns the summary fields plus `messages`, ordered by `sequenceNumber`. Each message includes `id`, `role`, `content`, `status`, `sequenceNumber`, and `createdAt`.
- `PATCH /api/conversations/{id}` with `{"title":"Dependency Injection"}` renames the conversation.
- `DELETE /api/conversations/{id}` deletes the conversation and cascades to messages. Delete returns `409` while generation is active.
- `POST /api/conversations/{id}/messages/stream` with `{"content":"Explain dependency injection"}` saves the user message, then emits `message_saved`, zero or more `delta`, and `done` SSE events. Generation failures emit the safe `error` event after streaming begins.

Example stream call from PowerShell:

```powershell
curl.exe -N -H "Content-Type: application/json" -H "Authorization: Bearer YOUR_ACCESS_TOKEN" -d '{"content":"Explain dependency injection"}' http://localhost:5080/api/conversations/CONVERSATION_ID/messages/stream
```

The stream starts with `event: message_saved` and data like `{"userMessageId":"...","assistantMessageId":"..."}`, then sends `event: delta` with `{"content":"..."}` for each chunk, and ends with `event: done` and `{}`. Failures after the first event use `event: error` and `{"message":"Unable to complete the response."}`. Every event is terminated by a blank line and flushed.

## Phase 2 persistence and reliability

EF Core maps the domain entities to PostgreSQL using Fluent API configurations. `Conversations` stores UUID, title, and UTC timestamps. `Messages` stores UUID, conversation FK, role, text content, status, bigint sequence number, and UTC timestamp. The schema has cascade delete, unique `(ConversationId, SequenceNumber)`, and an `UpdatedAt` index.

Generation starts in a short transaction: lock the conversation row, reject an existing streaming assistant message, allocate two sequence values, and save the user and streaming assistant messages. The transaction commits before calling Groq. Completion or cleanup uses another short transaction. A PostgreSQL row lock serializes generation starts for the same conversation; the unique sequence index is a second integrity guard. This is a single-instance local design, not a distributed generation lock.

Model context comes only from PostgreSQL. The service excludes failed, cancelled, and streaming assistant responses, applies message-count and character limits, and keeps the newest user question. A server-owned system prompt is added after selection. Character limits are approximate and do not equal model token counts. Context summarization is not implemented.

The assistant row starts as `Streaming`. On normal completion it becomes `Completed`; request cancellation persists accumulated output as `Cancelled`; provider failure persists accumulated output as `Failed`. Cleanup uses a fresh bounded token rather than the cancelled request token. On process startup, if a connection string is configured and the database is reachable with migrations applied, leftover `Streaming` assistant rows are marked `Failed`. Recovery errors are logged without connection details and do not prevent the API/Swagger from starting. This recovery assumes one local API instance; do not run multiple instances with this startup sweep.

## Project responsibilities and decisions

- `LearnHubAI.Domain`: framework-independent chat and conversation entities, roles, and statuses.
- `LearnHubAI.Application`: chat and conversation orchestration, DTOs, bounded context selection, and focused persistence/provider abstractions.
- `LearnHubAI.Infrastructure`: Npgsql `AppDbContext`, Fluent API mappings, migrations, and PostgreSQL store implementation.
- `LearnHubAI.Api`: controllers, request validation, SSE framing, Swagger, CORS, rate limiting, and safe exception responses.
- `LearnHubAI.UnitTests`: provider, validation, conversation, context, cancellation, generation-conflict, and failure behavior tests.

EF Core tracks entity changes and translates LINQ queries to PostgreSQL SQL; Npgsql is the provider. The application uses a focused conversation store rather than a generic repository. `IChatProvider` remains the provider boundary. Domain does not depend on EF Core. This keeps PostgreSQL mapping in Infrastructure while making orchestration testable with fakes. Tests currently cover application behavior with a mock provider; they do not prove PostgreSQL compatibility. A read-only migration metadata check connected successfully and reported the Phase 2 migration as applied. This run did not apply it; PostgreSQL CRUD/streaming integration tests remain unrun.

The API remains a modular monolith: these projects build and run as one deployable app. Phase 3 adds authentication and conversation ownership. Other limitations include no summarization, no distributed lock/rate limit, and no automated live Groq or PostgreSQL tests.

## Architecture

- `LearnHubAI.Domain`: chat and conversation entities, roles, and statuses; no project dependencies.
- `LearnHubAI.Application`: chat/conversation validation and orchestration, bounded context selection, and provider/store abstractions.
- `LearnHubAI.Infrastructure`: Groq and mock providers, Npgsql `AppDbContext`, Fluent API configurations, migrations, and persistence store.
- `LearnHubAI.Api`: HTTP/SSE contracts, Swagger, CORS, rate limiting, exception handling, and composition root.
- `LearnHubAI.UnitTests`: chat/provider tests and conversation workflow tests.

SOLID: `IChatProvider` separates application policy from vendor details (dependency inversion); each layer has a focused responsibility (single responsibility); additional providers can implement the abstraction (open/closed). A configuration branch selects providers instead of adding a factory for only two cases. The in-memory limiter is for one local instance and does not coordinate across instances. Production also needs proxy-aware client identity, distributed throttling, observability, and review of provider policies.

### Architecture style: modular monolith

LearnHub AI is currently a **modular monolith**, not a microservices system. The API, application logic, domain model, and infrastructure adapters live in separate projects with clear dependency directions, but they are built and run together as one ASP.NET Core application and one deployable unit. Project boundaries organize responsibilities; they do not create independently deployed network services. The structure leaves room to split a service later if there is a concrete operational need.

## Phase-wise changes

This section records implemented work and proposed next steps. Phases 1 to 5 are implemented in code; Phase 5 still needs its model file and a reviewed database migration before use.

### Phase 1 - Chat API and streaming (implemented)

- Created the .NET 10 solution with Domain, Application, Infrastructure, API, and xUnit test projects.
- Added `GET /health`, `POST /api/chat/stream`, camelCase JSON, and SSE `delta`, `done`, and `error` events.
- Added client role/order checks, history and content limits, and a request body limit.
- Added a server-owned system prompt, `IChatProvider`, deterministic mock streaming, and Groq streaming.
- Added cancellation, provider timeout, safe errors, per-IP rate limiting, configurable CORS, Swagger UI, and exception handling.

### Phase 2 - PostgreSQL conversations and server-owned context (implemented; migration reported applied)

- Added EF Core/Npgsql conversation persistence, entities, Fluent API mappings, and the `Phase2ConversationPersistence` migration.
- Added conversation create/list/detail/rename/delete endpoints and SSE message generation from database history.
- Added short transactions, per-conversation generation serialization, bounded model context/output, automatic first-message titles, and abandoned generation recovery.
- Added tests for conversation lifecycle, message order, context truncation, generation conflicts, completion, cancellation, and provider failure.
- No migration was applied during this run. The read-only metadata check reports the Phase 2 migration as applied; no PostgreSQL CRUD/streaming integration test was run.

### Phase 3 - Identity and ownership (implemented; migration generated, not applied)

- Added Identity users and roles, JWT authentication, refresh sessions, CSRF protection, and auth endpoints.
- Added owner-filtered conversation CRUD and streaming; unowned older conversations remain hidden pending explicit backfill.
- Generated `Phase3IdentityAndOwnership` migration without connecting to or updating Supabase.

### Phase 4 - Document upload and ingestion (implemented; migration generated, not applied)

- Added JWT protected PDF, TXT and Markdown upload; extracted text is stored by page with document metadata.
- Added per-owner list, detail and delete endpoints and bounded synchronous extraction.
- Generated `Phase4DocumentIngestion` migration without applying it to Supabase.

### Phase 5 - Embeddings and semantic search (implemented in code; migration not applied)

- Added local ONNX MiniLM embeddings, tokenizer-aware document chunking, pgvector storage, and owner-scoped exact nearest-neighbor search.
- Added explicit indexing, status, and semantic-search endpoints. Reindexing publishes a complete new generation atomically and preserves the previous generation on failure.
- Generated `Phase5SemanticIndex` migration. It has not been applied to Supabase. The local ONNX model file must be installed separately.

RAG, MCP, agent workflows, and cloud deployment are not implemented. Run the unit suite with `dotnet test`; live PostgreSQL and Groq verification require explicit local configuration.

## Phase 3 authentication and ownership

The API uses ASP.NET Core Identity for user accounts, password hashing, validation and lockout. Registration assigns only `User`; `Admin` is a supported role but must be granted manually by an operator. JWT bearer tokens are signed and validated for signature, issuer, audience and expiry; they last 15 minutes. The bearer token carries `sub`, `email`, `role` and `jti`. All `/api/conversations` endpoints require a bearer token and query by the validated `sub` owner ID. Other users' conversations return 404, including for Admin. `/health` remains public. The Phase 1 stateless `/api/chat/stream` remains available for local learning and should be protected or retired before public deployment.

Configure these keys through .NET User Secrets or environment variables in the API project: `Jwt:Issuer`, `Jwt:Audience`, `Jwt:SigningKey`, and `ConnectionStrings:DefaultConnection`. The signing key needs at least 32 UTF-8 bytes. For example, in PowerShell from the repository root:

```powershell
dotnet user-secrets set "Jwt:Issuer" "LearnHubAI.Local" --project src/LearnHubAI.Api
dotnet user-secrets set "Jwt:Audience" "LearnHubAI.Local" --project src/LearnHubAI.Api
$jwtRng = [Security.Cryptography.RandomNumberGenerator]::Create()
$jwtBytes = New-Object byte[] 48
$jwtRng.GetBytes($jwtBytes)
$jwtSigningKey = [Convert]::ToBase64String($jwtBytes)
dotnet user-secrets set "Jwt:SigningKey" "$jwtSigningKey" --project src/LearnHubAI.Api
$jwtRng.Dispose()
Remove-Variable jwtRng,jwtBytes,jwtSigningKey
```

Do not put the signing key or database password in tracked files. Configure a local HTTPS launch URL for secure cookies. For `http://localhost` only, Development permits a non-Secure refresh cookie; other environments require Secure. The refresh cookie is HttpOnly, SameSite=Strict, path `/api/auth`, with a seven-day expiry. Refresh tokens are 64 random bytes, only SHA-256 hashes are stored in `RefreshSessions`. Refresh rotates the token inside a short database transaction and a reused token revokes its session family. Logout revokes the current session and clears the cookie. A previously issued access JWT remains valid until expiry; revocation is enforced on refresh.

Call `GET /api/auth/csrf` first with `credentials: 'include'`; use its JSON `requestToken` as the `X-CSRF-TOKEN` header for `POST /api/auth/login`, `/refresh`, and `/logout`, also with credentials included. The CSRF cookie is set by the server. CORS allows credentials only from configured `Cors:Origins` (default `http://localhost:5173`). A browser client must use the same host name consistently, including `localhost` versus `127.0.0.1`.

| Method | Path | Request / result |
| --- | --- | --- |
| POST | `/api/auth/register` | `{ "email": "user@example.com", "password": "ExampleStrongPassword1!" }` → 201 `{ "id": "uuid", "email": "user@example.com" }` |
| POST | `/api/auth/login` | Same request + CSRF header → 200 `{ "accessToken": "jwt", "expiresIn": 900, "user": { "id": "uuid", "email": "user@example.com", "role": "User" } }` and refresh cookie |
| POST | `/api/auth/refresh` | Refresh cookie + CSRF header → same JSON shape as login and rotated cookie |
| POST | `/api/auth/logout` | Refresh cookie + CSRF header → 204 and cleared cookie |
| GET | `/api/auth/me` | `Authorization: Bearer <accessToken>` → user object |

Conversation requests likewise send `Authorization: Bearer <accessToken>`. The existing Phase 2 request and SSE event shapes are unchanged; `UserId` is never accepted from the client.

### Safe Phase 3 migration

The generated migration is `20261226064116_Phase3IdentityAndOwnership`. It adds Identity tables, `RefreshSessions`, a unique normalized-email index, and a nullable `Conversations.UserId` with a foreign key and index. Nullable ownership preserves existing conversations and messages. Existing unowned rows are hidden by the API; no migration assigns them to a public account.

Back up and confirm the intended **development** database before applying. Review the generated SQL, then run these commands only when you explicitly choose to update that database:

```powershell
dotnet tool restore
dotnet tool run dotnet-ef migrations script Phase2ConversationPersistence Phase3IdentityAndOwnership --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api --output phase3-review.sql
dotnet tool run dotnet-ef database update Phase3IdentityAndOwnership --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api
```

After registration, obtain your ID from `/api/auth/me`, review the unowned rows, then explicitly backfill **only** the learning conversations you recognize. Example SQL for a chosen conversation:

```sql
UPDATE "Conversations"
SET "UserId" = '<your-user-id>'::uuid
WHERE "Id" = '<chosen-conversation-id>'::uuid AND "UserId" IS NULL;
```

After all unowned rows are reviewed and assigned or intentionally handled, generate a **later** migration to make `UserId` non-null. Do not enforce non-null while unowned rows remain. The migration was not applied in this work session; PostgreSQL behavior must be verified against an explicitly configured development database. The HTTP integration suite uses SQLite and does not prove Npgsql compatibility.

Identity-specific account and refresh logic lives in `Api/Auth/AuthService` and uses Identity's Infrastructure stores; JWT/HTTP cookie and CSRF handling live in API. `AppDbContext`, Identity entities and EF mappings are in Infrastructure; Application's focused `IConversationStore` accepts owner IDs, keeping Domain free of EF. These responsibilities follow single responsibility and interface segregation. Dependency inversion is retained for provider and conversation persistence boundaries, while Identity is used directly where an extra abstraction would add little value. Short transactions protect token rotation and conversation turn creation; no database transaction spans Groq streaming.

This remains local development. There is no email verification or password reset delivery, no distributed rate limiting or lock, no immediate JWT revocation, and no automated PostgreSQL integration run. Review HTTPS, proxy trust, observability, retention and account recovery before public exposure.

## Phase 4 document ingestion

All `/api/documents` endpoints require `Authorization: Bearer <accessToken>`. The server takes the owner ID from the validated JWT; it never accepts an owner field in the upload. `POST /api/documents` accepts `multipart/form-data` with one field named `file`. For example:

```powershell
curl.exe -X POST "http://localhost:5080/api/documents" -H "Authorization: Bearer YOUR_ACCESS_TOKEN" -F "file=@C:\path\to\notes.pdf;type=application/pdf"
```

The response is HTTP 201 with `{ "id", "fileName", "contentType", "sizeBytes", "status": "ready", "pageCount", "createdAt" }`. `GET /api/documents` returns an array of at most 100 of the current user's newest document summaries. `GET /api/documents/{id}` returns the same metadata plus `pages: [{ "pageNumber": 1, "content": "..." }]`. `DELETE /api/documents/{id}` returns 204 and deletes its pages. A missing or another user's document returns 404. TXT and Markdown each have one logical page. No original upload is retained.

`Documents:MaxFileBytes` defaults to 5 MiB; `Documents:MaxPages` to 100; `Documents:MaxExtractedCharacters` to 1,000,000; `Documents:MaxConcurrentExtractions` to 2; and `Documents:MaxListItems` to 100. The Kestrel request body limit allows the configured file size plus multipart overhead. Uploads are checked again while reading the stream. Extensions and MIME types must match: `.pdf` with `application/pdf`, `.txt` with `text/plain`, and `.md` with `text/markdown` or `text/plain`. PDF needs a `%PDF-` signature and must parse successfully. TXT/Markdown must be valid UTF-8 without binary control characters. Display filenames are reduced to a safe leaf name; uploaded content is never executed or logged. Empty files and documents with no usable text are rejected with safe ProblemDetails. Scanned PDFs need OCR and are unsupported.

The upload is buffered up to the file limit, then a process-wide semaphore bounds concurrent extraction. PdfPig checks page and extracted-character limits while reading. Extracted text is cleaned of NUL and other unsupported control characters before storage because PostgreSQL `text` rejects NUL bytes. Cancellation is checked before extraction and between PDF pages. PDF parsing itself is synchronous and cannot be interrupted mid-page; a hostile, compressed PDF can still consume resources before those limits are reached. For larger files or public deployment, move extraction to a separately constrained background worker with a queue, timeout, and stronger file scanning. Synchronous ingestion keeps the Phase 4 request and single `SaveChanges` write simple and atomic: metadata and pages are either persisted together or not persisted.

The [PdfPig NuGet package](https://www.nuget.org/packages/PdfPig/0.1.16) version 0.1.16 targets .NET 6 and .NET Standard 2.0, so it is compatible with this .NET 10 solution; its [repository lists Apache 2.0](https://github.com/UglyToad/PdfPig). Keep its license notice when redistributing the application.

| Area | Responsibility |
| --- | --- |
| `Domain/Entities/Document.cs`, `DocumentPage.cs` | Framework independent metadata, owner ID, status, and ordered page text |
| `Application/Features/Documents` | Upload validation, bounded orchestration, DTOs, options, and extraction concurrency gate |
| `Application/Abstractions/Documents` | Focused extraction and persistence interfaces |
| `Infrastructure/Documents` | PdfPig PDF extraction and strict UTF-8 TXT/Markdown extraction |
| `Infrastructure/Persistence/EfDocumentStore.cs`, `Configurations/Document*.cs` | Owner filtered EF queries, table mappings, relationships, and indexes |
| `Api/Controllers/DocumentsController.cs` | Multipart HTTP handling, bearer authorization, and safe responses |
| `tests/LearnHubAI.UnitTests/DocumentsIntegrationTests.cs` | PDF fixture, HTTP upload/security/CRUD, failure, and cancellation checks using SQLite |

This keeps extraction separate from HTTP and database code (single responsibility), uses small purpose-built interfaces (interface segregation), and injects those implementations at startup (dependency inversion and dependency injection). The Domain project has no EF dependency. `Documents.UserId` references Identity users; `DocumentPages.DocumentId` cascades on document deletion. `(DocumentId, PageNumber)` is unique, and `(UserId, CreatedAt)` supports owner-scoped newest-first listing.

### Safe Phase 4 migration

`20261226073115_Phase4DocumentIngestion` creates only `Documents` and `DocumentPages`, their foreign keys and indexes. It does not change conversation data. Review the SQL and confirm an explicitly chosen development database and backup before applying. Phase 3's Identity migration must be present first because `Documents.UserId` references `AspNetUsers`.

```powershell
dotnet tool restore
dotnet tool run dotnet-ef migrations script Phase3IdentityAndOwnership Phase4DocumentIngestion --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api --output .tmp/phase4-review.sql
# After confirming the configured development database and reviewing that SQL:
dotnet tool run dotnet-ef database update Phase4DocumentIngestion --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api
```

No migration was applied to Supabase in this phase. The HTTP tests use an isolated SQLite in-memory database and do not establish PostgreSQL compatibility. RAG, document-grounded answers, OCR, and original file retention are out of scope.

## Phase 5 local embeddings and semantic search

Phase 5 indexes Phase 4's extracted page text. It does not answer questions from documents. The API is still one modular monolith. `POST /api/documents/{id}/index` explicitly starts a synchronous index; `GET /api/documents/{id}/index-status` reports `not_indexed`, `indexing`, `indexed`, or `failed`, the chunk count, model, and whether the last attempt failed. `POST /api/search/semantic` accepts `{ "query": "dependency injection", "topK": 5, "documentId": null }` and returns `{ "results": [{ "chunkId", "documentId", "fileName", "pageNumber", "content", "similarity" }] }`. `documentId` is optional; when supplied it must belong to the caller. All three endpoints require a bearer JWT. Another user's document returns 404 from index, status, or document-filtered search; unfiltered search never includes another user's chunks. `topK` is 1–20 and the query is at most 1,000 characters. Index and search have separate rate limits.

Example requests after authenticating and uploading a document:

```powershell
curl.exe -X POST "http://localhost:5080/api/documents/DOCUMENT_ID/index" -H "Authorization: Bearer YOUR_ACCESS_TOKEN"
curl.exe "http://localhost:5080/api/documents/DOCUMENT_ID/index-status" -H "Authorization: Bearer YOUR_ACCESS_TOKEN"
curl.exe -X POST "http://localhost:5080/api/search/semantic" -H "Authorization: Bearer YOUR_ACCESS_TOKEN" -H "Content-Type: application/json" -d '{"query":"dependency injection","topK":5}'
```

### Model setup

The code expects the publisher's `sentence-transformers/all-MiniLM-L6-v2` ONNX export and matching tokenizer at revision `1110a243fdf4706b3f48f1d95db1a4f5529b4d41`. The [model card](https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2) identifies Apache 2.0 licensing, 384-dimensional sentence embeddings, a 256 word-piece input limit, attention-mask mean pooling, and L2 normalization. Review that license and retain any required attribution when distributing. These model assets are downloaded separately and ignored by Git. From the repository root:

```powershell
$revision = '1110a243fdf4706b3f48f1d95db1a4f5529b4d41'
New-Item -ItemType Directory -Force 'models/all-MiniLM-L6-v2' | Out-Null
curl.exe -L --fail -o 'models/all-MiniLM-L6-v2/model.onnx' "https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2/resolve/$revision/onnx/model.onnx"
curl.exe -L --fail -o 'models/all-MiniLM-L6-v2/tokenizer.json' "https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2/resolve/$revision/tokenizer.json"
```

Both files must be from that same revision. The model is loaded lazily when indexing or searching; missing or invalid files produce a safe 503. `Semantic:ModelPath`, `Semantic:TokenizerPath`, and `Semantic:ModelId` can be changed for a compatible model, but a model change requires reindexing and matching vector dimensions. The default paths are resolved relative to the API content root. The ONNX file is roughly 90 MB; allow disk space and download time. Tokenization and inference run locally, without sending document text to a hosted embedding API.

### Data, indexing, and concurrency

The migration `20261226090440_Phase5SemanticIndex` enables PostgreSQL's `vector` extension in the `extensions` schema and adds `DocumentChunks` and `DocumentIndexStates`. Each chunk records its owning document, actual page, ordered chunk index, text, model ID, generation ID, creation time, and `vector(384)` embedding. The page/document composite foreign key prevents assigning a chunk to a page in a different document. Document deletion cascades to pages, chunks, and index state. A unique `(DocumentId, GenerationId, ChunkIndex)` index prevents duplicate positions. Existing conversations and document text are unchanged.

The chunker uses the same tokenizer as the embedding model, targeting 200 tokens per chunk with 32 tokens of overlap by default. It skips blank pages and limits each document to 512 chunks. Every chunk and query is capped at the model's 256 token input. Indexing claims one attempt per document with a conditional database update, then reads pages and embeds outside a database transaction. A process-wide gate allows one indexing job at a time by default; the inference gate allows two concurrent model calls. A short transaction inserts the complete replacement generation, switches the active pointer, and deletes obsolete chunks. Readers see the old or the new active generation; failed or cancelled reindexing retains the old one. A failed attempt is marked with a fresh, five-second cleanup token. Startup recovery marks attempts abandoned by a prior process as failed. This startup recovery assumes a single API instance; multiple instances need a lease-based recovery protocol. A crash can leave an attempt marked in progress until restart.

Search ranks only the caller's active chunks from the same model by pgvector cosine distance (`<=>`), returning `1 - distance` as similarity. This is exact search without an approximate vector index, which is appropriate for a small local corpus. The query includes the owner condition before ranking and optional document filter. Similarity is a ranking score, not proof that a passage answers a question. With a large corpus, measure query plans and add an appropriate pgvector index after deciding the search and tenant partitioning strategy. No automatic reindexing is triggered by upload, and no background queue is present. Indexing is synchronous and may take a while; a constrained background worker would be appropriate for larger documents or public deployment.

| File area | Responsibility |
| --- | --- |
| `Domain/Entities/DocumentChunk.cs`, `DocumentIndexState.cs` | Framework-independent chunk and generation state |
| `Application/Features/Semantic` | Chunking limits, index orchestration, DTOs, search validation, and concurrency gate |
| `Application/Abstractions/Semantic` | Focused embedding, chunking, and vector persistence contracts |
| `Infrastructure/Semantic` | Local tokenizer, ONNX inference, mean pooling, and vector normalization |
| `Infrastructure/Persistence/EfVectorSearchRepository.cs` and configurations | Owner-filtered pgvector queries, generation publication, EF mappings |
| `Api/Controllers/DocumentsController.cs`, `SemanticSearchController.cs` | JWT protected index/status/search HTTP endpoints and safe errors |
| `tests/LearnHubAI.UnitTests/SemanticTests.cs` | Pooling, chunk bounds, owner scope, generation replacement and failure checks |

The Domain does not reference EF or ONNX. Application depends on narrow interfaces; Infrastructure implements them and API handles HTTP. This applies single responsibility and dependency inversion without a generic repository. The SQLite test branch implements cosine ranking for isolated tests only; it does not verify the PostgreSQL extension, migration, or production SQL.

### Review and apply the Phase 5 migration

Do not apply this migration to live Supabase automatically. Confirm a designated development database, back it up, and verify the database role can create or use the `vector` extension. Phase 4 must already be applied. Review the generated SQL before opting to update that development database:

```powershell
dotnet restore
dotnet tool restore
dotnet tool run dotnet-ef migrations script Phase4DocumentIngestion Phase5SemanticIndex --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api --output .tmp/phase5-review.sql
# Only after reviewing the SQL and confirming the target is a development database:
dotnet tool run dotnet-ef database update Phase5SemanticIndex --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api
dotnet build LearnHubAI.sln
dotnet test LearnHubAI.sln
```

For Supabase, enable `vector` in the intended schema through the dashboard or reviewed SQL first if your role cannot create extensions. If it already exists in `public`, review the generated migration's extension statement before applying; the application sets the connection search path to `public,extensions` when unspecified. No live database migration was run as part of this implementation. PostgreSQL integration and real ONNX inference still need verification on a designated development setup.

The Phase 5 SQL was generated offline at `.tmp/phase5-review.sql`, and EF reported no pending model changes. The isolated suite passed 32 tests. The model CDN was unreachable from this development environment, so real ONNX inference remains unverified.

## Phase 6: grounded chat and citations

The existing authenticated conversation stream supports `mode: "chat"` (the default) and `mode: "rag"`. RAG requires 1 to 10 unique selected document IDs. The backend checks ownership and active index model for every selection, embeds the question with the Phase 5 model, and ranks only chunks from those selected documents using pgvector cosine similarity. It deduplicates identical page passages and admits at most five passages within a configurable token budget. Similarity is a ranking signal, not proof of factual support. Tune `Semantic:RagMinimumSimilarity` with representative questions and documents; the default is `0.25`. Other settings are `Semantic:RagTopK` (5), `Semantic:RagMaxDocuments` (10), and `Semantic:RagContextTokenBudget` (1800). These are embedding tokenizer counts and only an approximation of Groq prompt tokens. Long questions exceeding the embedding model limit are rejected.

```http
POST /api/conversations/{id}/messages/stream
Authorization: Bearer <accessToken>
Content-Type: application/json

{"content":"Explain dependency injection","mode":"rag","documentIds":["DOCUMENT_UUID"]}
```

The SSE order is `message_saved`, optional `sources`, answer `delta` events, then `done`. `sources` is generated from retrieved chunks and contains `{ "sources": [{ "label": "S1", "documentId": "...", "fileName": "notes.pdf", "pageNumber": 4, "excerpt": "..." }] }`. Every event is valid JSON, ends with a blank line, and is flushed. If no passage passes the relevance threshold, the API persists a clear insufficient-evidence answer without calling Groq or inventing citations. Normal chat retains its existing request shape and streaming behavior.

`GroundedPromptBuilder` keeps system instructions separate from retrieved text and labels the latter as untrusted data. The server tells Groq to answer from supplied material, cite `[S1]` labels, and admit insufficient evidence. The server maps cited labels back to retrieved chunks. Unknown labels in buffered RAG output become `(uncited)`; an answer with no valid label becomes an insufficient-evidence response. RAG buffers generated text until citation validation, so its answer can arrive as one delta after generation. On cancellation or provider failure, the existing cleanup persists partial content with Cancelled or Failed status. A streamed `sources` event lists available evidence; it does not itself assert that the final answer used every source. Citation validation confirms label provenance, not factual correctness.

`MessageCitations` stores message ID, nullable document/chunk IDs, label, file name, page, excerpt, similarity and timestamp. The message FK cascades on message deletion. Document and chunk FKs become null when originals are deleted or reindexed, while the citation snapshot remains readable. The final assistant status, answer text and citations are committed in one short transaction after generation; no transaction spans Groq streaming. Historical excerpts remain in the database after document deletion until their conversation is deleted, so account deletion and data retention policies must include citations. `GET /api/conversations/{id}` includes each assistant message's `citations` array. API output never includes raw vectors.

The migration is `20261226132834_Phase6RagCitations`; it has only been generated. Review the SQL and confirm an explicitly chosen development database and backup before applying. Phase 5 must already be applied and the local ONNX model installed. Do not run database update against live Supabase as an automatic step.

```powershell
dotnet tool run dotnet-ef migrations script Phase5SemanticIndex Phase6RagCitations --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api --output .tmp/phase6-review.sql
# After reviewing the SQL and confirming a development target:
dotnet tool run dotnet-ef database update Phase6RagCitations --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api
```

RAG uses a process-local request and provider timeout, Phase 2's per-conversation generation lock, owner-filtered retrieval, and safe SSE errors. The tests use fakes and isolated SQLite; they do not prove the production pgvector SQL or live Groq behavior. This phase adds no OCR, agent tools, MCP, or cloud deployment.

## Phase 7: explicit user memory

Memory is separate from conversation history and starts **off** for every account. JWT protected `GET/POST /api/memories`, `PATCH/DELETE /api/memories/{id}`, and `GET/PUT /api/memories/settings` always derive the user ID from validated claims. `POST` accepts `{ "content": "I prefer C# examples", "category": "preference" }`, returning HTTP 201 with ID, category, enabled state and timestamps. `PATCH` can change content, category and `isEnabled`. The setting contract is `{ "enabled": true }`. Each memory is limited to 500 characters; `(UserId, NormalizedContent)` is unique. Credentials are rejected by basic keyword validation; users should still avoid saving sensitive information. The frontend requires an explicit confirmation to save a user message as memory.

When the global setting is enabled, the backend selects at most ten enabled memories owned by the caller, newest first, and inserts them into chat context as clearly labeled untrusted user preference data. No model call extracts memories automatically. Disabled or deleted memories are excluded from future prompts. Deletion does not alter past messages or answers. This is deterministic, bounded selection; it does not perform semantic ranking of memories.

## Phase 8: controlled local tools

`POST /api/conversations/{id}/messages/stream` accepts `toolsEnabled: true`; the default is false. When enabled, the Groq provider sends JSON-schema function definitions in a non-streaming selection call. The backend validates the returned tool name and JSON arguments, runs only registered read-only tools, appends the assistant `tool_calls` message and tool results with matching `tool_call_id`, then obtains a final answer. The loop is limited to three selection rounds and five executions. In RAG mode, only calculator and date/time tools are offered, so tools cannot search outside selected documents. Tool results and document text are untrusted data. No raw arguments or results are stored in the audit table.

Available tools are `calculate` (safe arithmetic parser), `get_current_datetime` (validated timezone, UTC default), `list_my_documents` (bounded metadata), `search_my_documents` (owner-scoped semantic passages), and `list_my_conversations` (bounded titles and IDs). The registry and `IChatTool` implementations keep execution separate from Groq transport. The model proposes calls; the server remains the permission boundary. [Groq's local tool calling guide](https://console.groq.com/docs/tool-use/local-tool-calling) describes the `tools`, assistant `tool_calls`, and matching tool result ID contract. Model support and behavior depend on the configured `Groq:Model`; no paid service is added.

Example request:

```json
{"content":"Calculate 125 multiplied by 48","mode":"chat","documentIds":[],"toolsEnabled":true}
```

The endpoint retains `message_saved`, `sources`, `delta`, `done`, and `error`. It can also emit `event: tool_started` with `{"executionId":"uuid","toolName":"calculate"}` and `event: tool_finished` with `{"executionId":"uuid","toolName":"calculate","status":"completed","durationMs":12}`. Failure status is `failed`; raw arguments and results are not sent in tool activity events. `GET /api/conversations/{id}` includes `toolActivity` on messages. The frontend toggle is off by default and clears on logout.

`20261226134955_Phase7MemoryPhase8ToolAudit` adds `UserMemories`, `UserMemorySettings`, and `ToolExecutions` with owner and message foreign keys and relevant indexes. Audit rows record only tool name, status, duration and timestamp. They cascade when their message or user is deleted. Domain entities remain independent of EF; API controls HTTP/JWT; Application handles prompt selection and tool orchestration; Infrastructure maps persistence and Groq transport. Focused interfaces and DI make the tools replaceable and testable. The tool registry is a constrained strategy selection; each tool is a read-only command. There is no arbitrary code execution, SQL, shell, filesystem or network tool.

Review the SQL in an explicitly designated development environment before applying. Phase 6 must already be applied. Never run this automatically against live Supabase:

```powershell
dotnet tool run dotnet-ef migrations script Phase6RagCitations Phase7MemoryPhase8ToolAudit --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api --output .tmp/phase78-review.sql
# Only after reviewing SQL, checking a backup and confirming a development database:
dotnet tool run dotnet-ef database update Phase7MemoryPhase8ToolAudit --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api
```

Local run: configure development PostgreSQL, JWT secrets and optional Groq credentials as described above; apply the reviewed migrations to that development database; start the API with `dotnet run --project src/LearnHubAI.Api`; start the Vue frontend with `npm run dev` from `Frontend`. Local mock mode keeps the app usable but does not simulate Groq tool proposals. The frontend README covers the new memory page and chat toggle. Tool calls add model round trips and may be unavailable on a model that lacks local tool support. The tests use fake providers and SQLite; live Groq and PostgreSQL verification remain manual.

## Phase 9: local MCP tools

`LearnHubAI.McpServer` is a separate stateless .NET 10 process using the official MCP C# SDK over stdio. It exposes only bounded arithmetic and validated date/time. It has no database, document, conversation, filesystem or shell access. Protocol data uses stdout; console diagnostics use stderr. The API's `McpClientService` launches a configured absolute server assembly through `dotnet`, strips inherited environment variables, discovers the tool schemas, and allows only `calculate` and `get_current_datetime`. The chat registry exposes these as `mcp_calculate` and `mcp_get_current_datetime` to avoid local tool name collisions. Existing tool audit rows record name, status and duration; tool content is not logged. Each discovery/call uses a fresh client, timeout and disposal. An unavailable server produces a safe tool error and does not prevent ordinary chat.

Build with `dotnet build LearnHubAI.sln`. For local development set `Mcp:Enabled=true`, `Mcp:Command=dotnet`, `Mcp:ServerAssembly=<absolute path to src/LearnHubAI.McpServer/bin/Debug/net10.0/LearnHubAI.McpServer.dll>`, and optional `Mcp:TimeoutSeconds=10` in development settings or user secrets. The assembly path is administrator configuration, never request input. The API starts the process on tool discovery or invocation. `GET /api/mcp/status` returns `{enabled,connected,serverName,toolCount}` and `GET /api/mcp/tools` returns approved `{name,description,source}` entries; both require JWT. MCP defaults to disabled. A trusted Streamable HTTP transport could be added in a later phase; no public MCP endpoint is hosted here.

## Phase 10: controlled Study Plan workflow

`POST /api/workflows/study-plan` requires JWT, `Idempotency-Key` header (1–100 characters), and JSON `{ "topic": "ASP.NET Core", "days": 7, "documentIds": ["<owned indexed document UUID>"] }`. Valid ranges are topic 2–120 characters, days 1–30, documents 1–5. Success returns `{id,status:"completed",topic,days,plan:[{day,title,activities,sources:[{documentId,fileName,pageNumber}]}],steps:[{stepNumber,stepName,status,durationMs}]}`. Exactly the requested number of sequential days is required. `GET /api/workflows` returns up to 50 owner scoped summaries; `GET /api/workflows/{id}` returns an owner scoped detail or 404. A repeated idempotency key returns 409, including after a failed attempt; use a new key for a deliberate retry.

The deterministic runner validates ownership and index status, searches each selected document through the existing semantic service, bounds passages, asks the configured Groq provider for JSON, validates titles, activities, day numbers and every source triple, then persists the preview. Mock provider mode uses a deterministic test plan. The model cannot choose tools or permissions; retrieved passages are labeled as untrusted material. The runner makes one provider call, uses a 90 second deadline, and does not keep a transaction open across retrieval or Groq. Step rows and final result are saved in short EF operations. Cancelled/failed status uses a separate five second cleanup token. Startup marks `Running` workflows older than five minutes as `Failed`; this is recovery metadata, not a resumable checkpoint. The unique `(UserId,RequestKey)` index prevents duplicate starts, and unique `(WorkflowId,StepNumber)` orders steps. `Workflows` also has owner and optional conversation foreign keys; `WorkflowSteps` cascades on deletion. Result JSON is validated and capped at 64 KiB. No raw prompt or full document text is stored in workflow rows.

Review migration `Phase9McpPhase10Workflows` before applying it to a **confirmed development database**. No migration was applied automatically:

```powershell
dotnet tool run dotnet-ef migrations script Phase7MemoryPhase8ToolAudit Phase9McpPhase10Workflows --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api --output .tmp/phase10-review.sql
# After reviewing SQL and confirming the development connection:
dotnet tool run dotnet-ef database update Phase9McpPhase10Workflows --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api
dotnet run --project src/LearnHubAI.Api
```

Application owns workflow validation and ordering; Infrastructure owns EF, Groq transport and the MCP process; API owns JWT and HTTP; the separate MCP server owns the stateless tool host. `IStudyPlanGenerator` and `IStudyPlanStore` are focused interfaces; the runner is a fixed strategy rather than an open ended agent. Limits and source validation reduce exposure to prompt injection, but generated study advice still needs human review. Groq model support for JSON formatting varies, so malformed output fails safely without an automatic repair call. No live Supabase, PostgreSQL, or Groq round trip was used in automated tests.

## Phases 11–14: approval, checkpoints, reliability and evaluations

### Architecture and approval state machine

The Vue UI calls JWT protected API controllers. `ApprovalService` and `EvaluationService` perform focused owner scoped database operations through `AppDbContext`; `StudyPlanWorkflow` controls deterministic steps through `IStudyPlanStore`. Groq and semantic search remain Infrastructure services. This is a modular monolith with a separate local MCP tool process, not independent business microservices. Domain entities have no EF dependency. Dependency injection supplies the stores, provider and optional `ILlmJudge`. The workflow runner is a fixed strategy; the evaluation runner selects deterministic checks and an optional judge strategy. A dedicated application service boundary for approvals/evaluations remains a future refactor if those operations grow.

After a completed plan, `POST /api/workflows/{id}/approval-requests` with `{ "actionType": "create_study_tasks" }` returns HTTP 201 and `{id,workflowId,actionType,status:"Pending",expiresAt,proposedTasks,createdTaskIds:[]}`. Tasks are derived only from the validated saved plan. The immutable payload is stored with a SHA-256 hash. `GET /api/approvals` returns at most 100 owned summaries; `GET /api/approvals/{id}` returns exact tasks. `POST /api/approvals/{id}/approve` conditionally changes Pending to Approved, inserts tasks, and changes the approval to Executed in one short transaction. `POST /api/approvals/{id}/reject` changes Pending to Rejected. The approval expires after 24 hours; an approval attempt after expiry records Expired. Only Pending may transition to Approved or Rejected. Duplicate or competing decisions return 409, and `(WorkflowId,DayNumber)` uniquely prevents duplicate task inserts. No model call occurs in this transaction. `GET /api/study-tasks` lists up to 200 owned tasks; `PATCH /api/study-tasks/{id}` accepts `{ "status": "Completed" }` or `Pending`. Cross-user resources return 404. The model never grants approval.

### Checkpoints and recovery

The workflow saves version 1 checkpoints after RetrieveDocuments, GenerateStudyPlan and ValidateStudyPlan. Step 1 stores selected IDs and a hash of bounded retrieved passages; step 2 stores the bounded generated JSON so an interrupted run can reuse a complete response; step 3 stores the validated preview. Retrieval and ownership checks run again on resume; saved generation is reused only when the passage hash matches. Partially streamed or incomplete model responses are never checkpointed. Workflow rows track current step, attempts, version, update time, failure code and a database lease. `POST /api/workflows/{id}/resume` conditionally claims Failed or stale Running runs with a free lease, up to `Workflows:MaxAttempts`; Completed, Cancelled and AwaitingApproval are blocked. `POST /api/workflows/{id}/cancel` stops an eligible run. `GET /api/workflows/{id}/checkpoints` returns only owned `{workflowId,checkpoints:[{stepNumber,stepName,createdAt}]}`. `GET /api/workflows/{id}` adds `currentStep`, `recoverable`, `approvalId` and `failureReasonCode`. Startup marks stale Running runs Failed; a user then resumes explicitly. Recovery cannot execute approval actions. Conditional updates and version checks protect state changes. Database task inserts can be made effectively once through the unique constraint and transaction; external model calls do not have exactly once semantics.

### Guardrails, reliability and health

Existing conversation, document, tool and citation validation remains in force. Additional workflow limits default to `Workflows:MaxDays=30`, `MaxDocuments=5`, `MaxSteps=3`, `MaxDurationSeconds=90`, `MaxAttempts=3`, `MaxResultCharacters=65536`, `MaxConcurrentRuns=2`. Evaluation limits default to `Evaluations:MaxCasesPerRun=10`, `MaxRunSeconds=180`, `MaxAnswerCharacters=16000`, `PassingScore=3`, `MaxConcurrentRuns=2`. The server validates configured ranges at startup. Groq headers are retried at most `Groq:MaxRetries=2` times for connection errors, HTTP 429 and 5xx, with exponential backoff and jitter; a `Retry-After` longer than the retry budget returns the rate limit response (`Groq:MaxRetryDelaySeconds=3`). No retry occurs after a response stream starts. Task creation, approval execution and tool effects are never retried blindly. Overall deadlines and cancellation tokens bound workflow and evaluation work. Evaluation runs are rate limited by authenticated user to two per minute; approval and workflow endpoints remain JWT protected. `X-Correlation-ID` is returned on requests; logs record method, path, status and duration, without prompts or credentials. `/health` is liveness; `/health/ready` checks only database connectivity with a two second deadline and returns 503 without connection details. Optional MCP availability does not affect readiness or ordinary chat.

Untrusted document passages, memories, MCP/tool responses, model JSON and evaluation data cannot grant permissions. The API chooses tools and source IDs; workflow source references must match retrieved owner scoped passages. Frontend output uses Vue text interpolation and the existing sanitized chat Markdown. Prompt injection cannot be completely prevented by keyword filtering; the boundaries here rely on server side authorization, allowlists, bounded context and output validation.

### Golden cases, isolated runs and judge rubric

`POST /api/evaluations/cases` accepts `{ "name":"Scoped service test", "question":"What is a scoped service?", "expectedAnswer":"One instance per scope.", "type":"rag", "documentIds":["<owned UUID>"], "isEnabled":true }` and returns HTTP 201 with `{id,name,question,expectedAnswer,type,documentIds,isEnabled,createdAt,updatedAt}`. `type` is `chat` or `rag`; chat cases have no document IDs, while RAG cases require 1–5 owned documents. Name, question and answer are capped at 120, 1000 and 2000 characters. `GET`, `PATCH` and `DELETE /api/evaluations/cases/{id}`, and `GET /api/evaluations/cases`, are owner scoped; the list is capped at 100.

`POST /api/evaluations/runs` accepts `{ "caseIds":["<UUID>"], "useLlmJudge":false }` and returns a completed `{id,status,createdAt,completedAt,summary,results}` for up to ten enabled owned cases. `GET /api/evaluations/runs` returns up to 50 owned summaries; `GET /api/evaluations/runs/{id}` includes results. The runner calls the existing chat provider and owner scoped semantic search without creating conversations. Deterministic checks require a nonempty bounded answer, at least half the expected answer keywords, and in RAG mode at least one citation whose label belongs to retrieved passages. These are simple checks, not factual proof. If explicitly enabled, the LLM judge scores correctness and groundedness 1–5, plus citation accuracy 1–5 for RAG, with a short justification. The default passing threshold is 3. Invalid or failed judge output leaves scores null and the case failed; no score is invented. General chat citation accuracy is not applicable. Results retain a snapshot of the case when it is edited or deleted. Summaries show total, passed, failed, available average scores and average latency. The configuration records the model identifier, rubric version and selected cases. Judge calls use the configured provider quota; mock mode uses a deterministic mock judge.

### Database and local verification

Migration `20261226184756_Phase11ApprovalPhase12CheckpointsPhase14Evaluations` adds `ApprovalRequests`, `StudyTasks`, `WorkflowCheckpoints`, `EvaluationCases`, `EvaluationRuns`, `EvaluationResults`, and workflow lease/checkpoint columns. It backfills `UpdatedAt` for existing workflows, preserves conversation and document rows, and adds owner foreign keys, unique approval/task/checkpoint indexes and cascade/set-null relationships. The migration was generated but **not applied**. Review SQL before choosing your personal Supabase project and confirm a backup. Phase 9/10 migration must be applied first. Keep the connection string in .NET User Secrets or another local secret store; never put it in this README or source control.

```powershell
dotnet restore LearnHubAI.sln -p:NuGetAudit=false
dotnet build LearnHubAI.sln
dotnet test LearnHubAI.sln
dotnet tool run dotnet-ef migrations script Phase9McpPhase10Workflows Phase11ApprovalPhase12CheckpointsPhase14Evaluations --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api --output .tmp/phase11-14-review.sql
# Inspect the SQL and verify the exact development database and backup before explicitly applying:
dotnet tool run dotnet-ef database update Phase11ApprovalPhase12CheckpointsPhase14Evaluations --project src/LearnHubAI.Infrastructure --startup-project src/LearnHubAI.Api
dotnet run --project src/LearnHubAI.Api
```

In `Frontend`, run `npm install`, `npm run build`, `npm run test`, then `npm run dev`. Sign in; generate a plan from an indexed document; create a proposal; compare its task text; approve or reject; view tasks. For recovery, interrupt a run, wait for the lease to expire, inspect checkpoints, then resume if the API reports `recoverable`. Create chat and RAG golden cases, run deterministic evaluation, then optionally choose judge mode after reviewing model quota use. Verify `/health/ready` with a known development database. A disposable local PostgreSQL 17 database verified approval concurrency, task rollback and lease claims. Live Supabase migration and Groq behavior remain manual verification points. Existing JavaScript frontend conventions were retained rather than converting the project to TypeScript.

The optional `Phase11PostgresIntegrationTests` runs only when `LEARNHUB_TEST_POSTGRES` points to a localhost `postgres` database. It creates a uniquely named test schema and exercises the approval and lease tables without touching application tables. A disposable PostgreSQL container was used and removed after verification. That focused test does not validate the entire EF migration or pgvector; review and apply the migration only to your explicitly chosen development database.

# Task Lifecycle Section Templates

Append the first section when moving a task from `works/pending/` to `works/planned/`, and append the second section when moving it from `works/planned/` to `works/implemented/`.

---

## Template 1: Append When Moving to `works/planned/`

```markdown
---

## Implementation Plan

### 1. Affected Projects & Files
- **Create**: `<path/to/new/file>` — <purpose>
- **Modify**: `<path/to/existing/file>` — <change summary>

### 2. Data Model & Table Ownership Check
- **Write-Owned Tables Modified**: `<table_name>` (Owner: `<Service Name>`)
- **Read-Only Tables Queried**: `<table_name | None>`
- **Migrations / Indexes**: <details or N/A>

### 3. API & RabbitMQ Contracts
- **HTTP Endpoints**: `<METHOD /api/...>` (Auth: `<Public | User | Admin>`)
- **RabbitMQ Commands / Events**:
  - Publishes: `<exchange -> routing_key>` (Outbox: `<Yes/No>`)
  - Consumes: `<queue_name>` (Idempotent via `processed_messages`: `<Yes/No>`)

### 4. Execution Steps
1. <Step 1>
2. <Step 2>
3. <Step 3>

### 5. Verification Plan
- Build check: `<e.g., dotnet build / npm run build>`
- Automated tests: `<unit / integration tests to add & run>`
- Acceptance criteria check: <how each criterion is verified>
```

---

## Template 2: Append When Moving to `works/implemented/`

```markdown
---

## Implementation Summary

- **Completed On**: `<YYYY-MM-DD>`
- **Key Changes Delivered**:
  - <Summary of implemented components, endpoints, workers, or UI views>
- **Files Created / Modified**:
  - `<path/to/file>`
- **Verification Results**:
  - Build: `<command -> PASS>`
  - Tests: `<command -> X passed, 0 failed>`
  - Notes / Follow-Ups: `<None or brief context for downstream tasks>`
```

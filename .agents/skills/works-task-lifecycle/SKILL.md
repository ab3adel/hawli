---
name: works-task-lifecycle
description: >-
  Workflow and directory lifecycle rules for picking, planning, and implementing
  Hawli tasks across works/pending, works/planned, and works/implemented.
  Activate this skill whenever working on project tasks, picking the next task
  from the backlog, planning a task, implementing a planned task, or checking
  progress in the works/ directory.
---

# Hawli `works/` Task Lifecycle Skill

This skill defines how agents pick, plan, and implement tasks in the Hawli workspace using the three-stage `works/` directory workflow.

## 1. Directory Flow Overview

```text
works/
├── EPICS.md        # Master Epic map, dependency graph, and live task status table
├── pending/        # Stage 1: Shallow task definitions derived from PRD & HLD
├── planned/        # Stage 2: Tasks expanded with a concrete Implementation Plan
└── implemented/    # Stage 3: Completed, built, and verified tasks
```

### Core Invariants
1. **Single-Location Rule**: Every task file (`E<XX>-T<YY>-<slug>.md`) MUST exist in **only one** directory (`pending/`, `planned/`, or `implemented/`) at any time. Always **move** the file between stages—never leave duplicate copies in an earlier folder.
2. **No Skipping `planned/`**: Never implement code directly from a shallow file in `works/pending/`. Every task must first be planned and placed in `works/planned/` before implementation begins.
3. **Keep `EPICS.md` Synchronized**: Whenever a task moves to `planned/` or `implemented/`, update both the `- **Status**:` field inside the task file and its corresponding row in [works/EPICS.md](../../../works/EPICS.md).
4. **Architectural Guardrails**:
   - Always read the referenced sections of [docs/PRD.md](../../../docs/PRD.md) and [docs/HLD.md](../../../docs/HLD.md).
   - **Never silently invent new services, queues, or product rules.** If any requirement or boundary is ambiguous, **stop and ask the user** before locking the plan or writing code.
   - Respect **Single-Writer Table Ownership** on the shared PostgreSQL database (`hawli_db` — see HLD §6.2). Cross-service side effects must flow through RabbitMQ events using the transactional Outbox and `processed_messages` idempotency.

---

## 2. Step-by-Step Agent Procedure

### Phase A: Picking a Task
1. Read [works/EPICS.md](../../../works/EPICS.md) and inspect the contents of `works/planned/` and `works/pending/`.
2. **Selection Rules**:
   - If the user named a specific task (e.g., `E01-T01`), locate its file.
   - If the user asked to *"pick the next task"*:
     1. Check `works/planned/` first—if an already-planned task is waiting for implementation, resume it (or confirm with the user if multiple exist).
     2. Otherwise, choose the earliest `pending` task in `works/EPICS.md` whose **`Depends On`** prerequisites are all in `works/implemented/`.
   - **Blocked Dependency Check**: If a requested task has unimplemented prerequisites in `Depends On`, notify the user and confirm before proceeding.

---

### Phase B: Planning (`works/pending/` -> `works/planned/`)
1. **Context Gathering**:
   - Read `works/pending/<task-file>.md`.
   - Read the exact `PRD / HLD Refs` in `docs/PRD.md` and `docs/HLD.md`.
   - Inspect existing workspace code, shared contracts, and database migrations touched by upstream tasks.
2. **Clarify Ambiguities First**:
   - If anything is underspecified or requires an architectural trade-off not covered in the PRD/HLD, ask the user before finalizing the plan.
3. **Author the Detailed Plan**:
   - Update `- **Status**: \`pending\`` -> `- **Status**: \`planned\``.
   - Append a `## Implementation Plan` section following [task-sections-template.md](./resources/task-sections-template.md). Keep it concrete: exact projects/files to create or modify, PostgreSQL tables/indexes (verifying write-ownership), HTTP routes & DTOs, RabbitMQ commands/events, step-by-step subtasks, and verification commands.
4. **Move to `works/planned/`**:
   - Move the updated file from `works/pending/<task-file>.md` to `works/planned/<task-file>.md` (ensuring it no longer exists in `works/pending/`).
   - Update the task's `Status` column in `works/EPICS.md` to `` `planned` ``.
5. **Pause vs. Continue**:
   - If the user asked **only to plan** (e.g., *"plan E01-T01"*), stop here and share the link to `works/planned/<task-file>.md` for review.
   - If the user asked to **pick and implement** (e.g., *"take E01-T01 and build it"* or *"implement the next task"*), continue directly to Phase C.

---

### Phase C: Implementing (`works/planned/` -> `works/implemented/`)
1. **Execute the Plan**:
   - Read `works/planned/<task-file>.md` and implement all planned changes cleanly across the target `.NET` service(s), `Angular` module(s), or infrastructure configs.
2. **Verify Before Moving**:
   - Run relevant build and test suites (`dotnet build`, `dotnet test`, `npm run build` / `ng test`) and verify every item under `## High-Level Acceptance Criteria`.
   - Confirm via `Get-ChildItem` / `git status` that no unintended files or cross-service write violations were introduced.
3. **Record Summary & Move to `works/implemented/`**:
   - Update `- **Status**: \`planned\`` -> `- **Status**: \`implemented\``.
   - Append a `## Implementation Summary` section following [task-sections-template.md](./resources/task-sections-template.md) documenting key files changed, migrations/events added, and exact verification commands/results.
   - Move the file from `works/planned/<task-file>.md` to `works/implemented/<task-file>.md` (ensuring it no longer exists in `works/planned/`).
   - Update the task's `Status` column in `works/EPICS.md` to `` `implemented` ``.

---

## 3. Validation Checklist Before Finishing Any Turn
- [ ] Task file exists in **exactly one** folder (`pending/`, `planned/`, or `implemented/`).
- [ ] `- **Status**:` inside the task file matches its folder name.
- [ ] `works/EPICS.md` row matches the task's current folder/status.
- [ ] For `implemented/` tasks: build and test commands succeeded with zero unresolved errors.
